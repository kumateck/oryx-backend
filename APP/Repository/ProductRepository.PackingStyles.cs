using System.Data;
using System.Text.Json;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Base;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace APP.Repository;

public partial class ProductRepository
{
    private static readonly JsonSerializerOptions PackingHistoryJson = new(JsonSerializerDefaults.Web);

    public async Task<Result<Guid>> CreateProductPacking(
        List<CreateProductPacking> request, Guid productId, Guid userId, ProductContext? productContext = ProductContext.Production)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        try
        {
            var deletedProduct = await DeletedProductGuard.Refuse(context, productId);
            if (deletedProduct is not null) return deletedProduct;
            if (!await context.Products.AnyAsync(product => product.Id == productId))
                return ProductErrors.NotFound(productId);

            var existing = await context.ProductPackings.IgnoreQueryFilters()
                .Include(style => style.PackingLists)
                .Where(style => style.ProductId == productId && style.DeletedAt == null)
                .ToListAsync();

            var needs = productContext is { } section
                ? ProductSectionChanges.PackingStyleVerbs(existing, request)
                    .Select(verb => ProductPermissions.Key(section, ProductSection.PackingStyles, verb)).ToArray()
                : [PermissionKeys.CanEditApprovedProductPackingStyle];
            var grants = await CurrentPermissionSet.Load(context, userId);
            if (needs.Any(key => key is null || !grants.Contains(key)))
                return Error.Forbidden("ProductPacking.Permission", "You do not have permission for every packing style change in this save.");

            var kept = new HashSet<Guid>();
            var changes = new List<(CreateProductPacking Request, ProductPacking Existing, string Reason)>();
            foreach (var incoming in request)
            {
                var style = ProductSectionChanges.MatchPackingStyle(existing, incoming);
                if (incoming.Id is { } id && id != Guid.Empty && style is null)
                    return Error.Conflict("ProductPacking.Stale", "A packing style is no longer available on this product. Reload packing styles and try again.");
                if (style is not null && !kept.Add(style.Id))
                    return Error.Validation("ProductPacking.Duplicate", $"Packing style '{incoming.Name}' was submitted more than once.");
                if (style is not null && incoming.ExpectedRevisionNumber is { } revision && revision != style.CurrentRevisionNumber)
                    return Error.Conflict("ProductPacking.Stale", "Packing styles have changed. Reload packing styles and try again.");
                if (style is not null && !ProductSectionChanges.PackingStyleChanged(style, incoming))
                    continue;

                var quantities = (incoming.PackingLists ?? []).OrderBy(unit => unit.Order).Select(unit => unit.Quantity).ToList();
                if (quantities.Count > 0 && PackingLayout.BaseUnitsPerPack(quantities, incoming.PackPerShipper) is null)
                    return Error.Validation("ProductPacking.Units",
                        $"Packing style '{incoming.Name}': the units do not add up to {incoming.PackPerShipper} packs per shipper at any level. "
                        + "Packs per shipper must equal the quantities multiplied from the first unit down to the pack.");

                var reason = incoming.ChangeReason?.Trim();
                if (style is not null && string.IsNullOrEmpty(reason))
                    return Error.Validation("ProductPacking.ChangeReason", $"Enter a reason for changing packing style '{incoming.Name}'.");
                if (reason?.Length > 1000)
                    return Error.Validation("ProductPacking.ChangeReason", "A packing style change reason must be at most 1,000 characters.");
                changes.Add((incoming, style, string.IsNullOrEmpty(reason) ? "Created" : reason));
            }

            var removed = existing.Where(style => !kept.Contains(style.Id)).ToList();
            var removalError = await CheckPackingStyleRemoval(removed);
            if (removalError is not null) return removalError;

            if (changes.Count == 0 && removed.Count == 0) return productId;
            var unitIds = changes.SelectMany(change => (change.Request.PackingLists ?? []).Select(unit => unit.UomId)
                .Concat(change.Request.BasePackingUomId is { } id ? [id] : [])).Distinct().ToList();
            var units = await context.UnitOfMeasures.IgnoreQueryFilters().AsNoTracking()
                .Where(unit => unitIds.Contains(unit.Id)).ToDictionaryAsync(unit => unit.Id);
            if (units.Count != unitIds.Count)
                return Error.Validation("ProductPacking.UnitNotFound", "A packing style references a unit of measure that does not exist.");

            var actor = await context.Users.Where(user => user.Id == userId)
                .Select(user => new { user.FirstName, user.LastName, user.UserName }).SingleAsync();
            var actorName = $"{actor.FirstName} {actor.LastName}".Trim();
            var changedAt = DateTime.UtcNow;

            foreach (var (incoming, existingStyle, reason) in changes)
            {
                var style = existingStyle ?? new ProductPacking { Id = Guid.NewGuid(), ProductId = productId };
                mapper.Map(incoming, style);
                style.PackingLists = (incoming.PackingLists ?? []).Select(mapper.Map<ProductPackingList>).ToList();
                if (existingStyle is null)
                {
                    style.CreatedById = userId;
                    context.ProductPackings.Add(style);
                }
                else
                {
                    style.CurrentRevisionNumber++;
                    style.LastUpdatedById = userId;
                }

                context.ProductPackingRevisions.Add(PackingRevision(style, units, userId,
                    string.IsNullOrEmpty(actorName) ? actor.UserName : actorName, changedAt, reason));
            }
            context.ProductPackings.RemoveRange(removed);

            grants = await CurrentPermissionSet.Load(context, userId);
            if (needs.Any(key => key is null || !grants.Contains(key)))
                return Error.Forbidden("ProductPacking.Permission", "Your permission for this packing style change has changed.");

            await context.SaveChangesAsync();
            if (transaction is not null) await transaction.CommitAsync();
            return productId;
        }
        catch (Exception error) when (error is DbUpdateConcurrencyException
            || (error as DbUpdateException)?.InnerException is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure }
            || error is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure }
            || (error as DbUpdateException)?.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "IX_ProductPackingRevisions_ProductPackingId_RevisionNumber",
            })
        {
            return Error.Conflict("ProductPacking.Stale", "Packing styles changed while saving. Reload packing styles and try again.");
        }
    }

    private async Task<Error> CheckPackingStyleRemoval(List<ProductPacking> removed)
    {
        if (removed.Count == 0) return null;
        var ids = removed.Select(style => style.Id).ToList();
        var used = await context.BatchPackagingRecords
            .Where(record => record.ProductPackingId.HasValue && ids.Contains(record.ProductPackingId.Value))
            .Select(record => record.ProductPackingId.Value).Distinct().ToListAsync();
        if (used.Count != 0)
        {
            var names = removed.Where(style => used.Contains(style.Id)).Select(style => style.Name);
            return Error.Failure("ProductPacking.Delete",
                $"Cannot delete the following packing styles as they are already used in batch packaging records: {string.Join(", ", names)}");
        }

        var scheduled = await context.ProductionScheduleProducts.IgnoreQueryFilters()
            .Where(batch => batch.ProductPackingId.HasValue && ids.Contains(batch.ProductPackingId.Value))
            .Select(batch => batch.BatchNumber ?? "Unnumbered batch").Distinct().OrderBy(number => number).ToListAsync();
        if (scheduled.Count == 0) return null;
        return Error.Failure("ProductPacking.Delete",
            $"Cannot remove packing styles {string.Join(", ", removed.Select(style => style.Name).Distinct())} while they are assigned to scheduled batches: {string.Join(", ", scheduled)}.");
    }

    private static ProductPackingRevision PackingRevision(ProductPacking style, IReadOnlyDictionary<Guid, UnitOfMeasure> units,
        Guid actorId, string actorName, DateTime changedAt, string reason)
    {
        var baseUnit = style.BasePackingUomId is { } id ? units[id] : null;
        var rows = style.PackingLists.OrderBy(row => row.Order).ThenBy(row => row.UomId)
            .Select(row => new ProductPackingRevisionUnit(row.UomId, units[row.UomId].Name,
                units[row.UomId].Symbol, row.Quantity, row.Order)).ToList();
        var unitsPerPack = PackConversion.UnitsPerPack(new ProductPacking
        {
            BasePackingUomId = style.BasePackingUomId,
            PackPerShipper = style.PackPerShipper,
            PackingLists = rows.Select(row => new ProductPackingList
            {
                UomId = row.UomId, Uom = units[row.UomId], Quantity = row.Quantity, Order = row.Order,
            }).ToList(),
        });

        return new ProductPackingRevision
        {
            ProductId = style.ProductId, ProductPackingId = style.Id, RevisionNumber = style.CurrentRevisionNumber,
            Name = style.Name, Description = style.Description, PackPerShipper = style.PackPerShipper,
            BasePackingUomId = style.BasePackingUomId, BasePackingUomName = baseUnit?.Name, BasePackingUomSymbol = baseUnit?.Symbol,
            BasePackingQuantity = style.BasePackingQuantity, ExpectedYield = style.ExpectedYield, IsDefault = style.IsDefault,
            UnitRows = JsonSerializer.Serialize(rows, PackingHistoryJson), UnitsPerPack = unitsPerPack,
            ChangedById = actorId, ChangedByName = actorName, ChangedAt = changedAt, Reason = reason,
        };
    }

    public async Task<Result<IEnumerable<ProductPackingRevisionDto>>> GetProductPackingHistory(Guid productId)
    {
        if (!await context.Products.AnyAsync(product => product.Id == productId))
            return ProductErrors.NotFound(productId);

        var revisions = await context.ProductPackingRevisions.AsNoTracking()
            .Where(revision => revision.ProductId == productId)
            .OrderByDescending(revision => revision.ChangedAt).ThenByDescending(revision => revision.RevisionNumber)
            .ThenBy(revision => revision.ProductPackingId)
            .ToListAsync();

        return revisions.Select(revision => new ProductPackingRevisionDto(
            revision.ProductPackingId, revision.RevisionNumber, revision.Name, revision.Description, revision.PackPerShipper,
            revision.BasePackingUomId, revision.BasePackingUomName, revision.BasePackingUomSymbol, revision.BasePackingQuantity,
            revision.ExpectedYield, revision.IsDefault,
            JsonSerializer.Deserialize<List<ProductPackingRevisionUnit>>(revision.UnitRows, PackingHistoryJson),
            revision.UnitsPerPack, revision.ChangedById, revision.ChangedByName, revision.ChangedAt, revision.Reason)).ToList();
    }
}
