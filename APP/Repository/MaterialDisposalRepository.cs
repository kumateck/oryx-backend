using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using APP.Services.Authorization;
using APP.Services.Materials;
using APP.Utils;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public sealed class MaterialDisposalRepository(ApplicationDbContext context)
{
    private sealed record Scope(Guid DepartmentId, bool CanViewAcrossDepartments);
    private sealed record Stock(ShelfMaterialBatch Shelf, Warehouse Warehouse, Guid UnitId, string Unit, DateTime ExpiredAt);
    private static readonly Error Missing = Error.NotFound("MaterialDisposal.NotFound", "The disposal record was not found.");
    private static readonly Error InvalidReason = Error.Validation("MaterialDisposal.Reason", "Enter 3 to 1,000 characters of evidence.");
    private static readonly Error Stale = Error.Conflict("MaterialDisposal.StockChanged", "The shelf, quantity, unit or expiry changed. The disposal needs a new request.");

    public static string ViewPermission(MaterialKind kind) => kind == MaterialKind.Raw
        ? PermissionKeys.CanViewRawMaterialDisposal : PermissionKeys.CanViewPackagingMaterialDisposal;
    public static string RequestPermission(MaterialKind kind) => kind == MaterialKind.Raw
        ? PermissionKeys.CanRequestRawMaterialDisposal : PermissionKeys.CanRequestPackagingMaterialDisposal;
    public static string DecisionPermission(MaterialKind kind, MaterialDisposalStatus status) => (kind, status) switch
    {
        (MaterialKind.Raw, MaterialDisposalStatus.Approved) => PermissionKeys.CanApproveRawMaterialDisposal,
        (MaterialKind.Package, MaterialDisposalStatus.Approved) => PermissionKeys.CanApprovePackagingMaterialDisposal,
        (MaterialKind.Raw, MaterialDisposalStatus.Rejected) => PermissionKeys.CanRejectRawMaterialDisposal,
        (MaterialKind.Package, MaterialDisposalStatus.Rejected) => PermissionKeys.CanRejectPackagingMaterialDisposal,
        (MaterialKind.Raw, MaterialDisposalStatus.Disposed) => PermissionKeys.CanCompleteRawMaterialDisposal,
        (MaterialKind.Package, MaterialDisposalStatus.Disposed) => PermissionKeys.CanCompletePackagingMaterialDisposal,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private async Task<Result<Scope>> Access(Guid actor, string permission)
    {
        var grants = await CurrentPermissionSet.Load(context, actor);
        if (!grants.Contains(permission))
            return Error.Forbidden("MaterialDisposal.Permission", "Your current permissions do not allow this disposal action.");
        var department = await context.Users.AsNoTracking().Where(user => user.Id == actor && !user.IsDisabled && user.Department.DeletedAt == null)
            .Select(user => user.DepartmentId).SingleOrDefaultAsync();
        return department is { } id
            ? new Scope(id, grants.Contains(PermissionKeys.CanViewExpiryAcrossDepartments))
            : Error.Forbidden("MaterialDisposal.Department", "An active department is required.");
    }

    public async Task<Result<MaterialDisposalPage>> List(Guid actor, MaterialKind kind, MaterialDisposalStatus status, int page)
    {
        if (!Enum.IsDefined(status) || page is < 1 or > 1_000_000)
            return Error.Validation("MaterialDisposal.Filter", "Choose a valid status and page.");
        var access = await Access(actor, ViewPermission(kind));
        if (access.IsFailure) return access.Error;
        var scope = access.Value;
        List<Guid> assigned = status == MaterialDisposalStatus.Pending && !scope.CanViewAcrossDepartments
            ? (await DirectApprovals.Waiting(context, actor, null, only: DirectApprovalTypes.DisposalType(kind), sharedOnly: true))
                .Select(item => item.Document.Id).ToList() : [];
        var query = context.MaterialDisposals.AsNoTracking().Where(row => row.Kind == kind && row.Status == status
            && (row.DepartmentId == scope.DepartmentId || scope.CanViewAcrossDepartments || assigned.Contains(row.Id)));
        var count = await query.CountAsync();
        var rows = await query.OrderByDescending(row => row.DisposedAt ?? row.ReviewedAt ?? row.RequestedAt).ThenBy(row => row.Id)
            .Skip((page - 1) * 50).Take(50).ToListAsync();
        // Their own request offers no decision, unless the workflow's open stage is theirs.
        var named = await DirectApprovals.Named(context, DirectApprovalTypes.DisposalType(kind),
            rows.Where(row => row.Status == MaterialDisposalStatus.Pending && row.RequestedById == actor).Select(row => row.Id).ToList(), actor);
        var ids = rows.SelectMany(row => new Guid?[] { row.RequestedById, row.ReviewedById, row.DisposedById }).OfType<Guid>().Distinct().ToArray();
        var people = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FirstName + " " + user.LastName);
        string Person(Guid? id) => id.HasValue ? people.GetValueOrDefault(id.Value) : null;
        var current = await Access(actor, ViewPermission(kind));
        if (current.IsFailure || current.Value != scope)
            return Error.Forbidden("MaterialDisposal.Permission", "Your disposal access changed. Reload the register.");
        return new MaterialDisposalPage(rows.Select(row => new MaterialDisposalRow(row.Id, row.Status, row.MaterialName,
            row.MaterialCode, row.BatchNumber, row.ArNumber, row.WarehouseName, row.ShelfName, row.Quantity, row.Unit,
            row.ExpiredAt, row.RequestedAt, row.RequestReason, row.RequestedById == actor && !named.Contains(row.Id), Person(row.RequestedById),
            row.ReviewedAt, Person(row.ReviewedById), row.ReviewReason, row.DisposedAt, Person(row.DisposedById), row.DisposalReference)).ToArray(), count);
    }

    public Task<Result<Guid>> Request(Guid actor, MaterialKind kind, RequestMaterialDisposal request) =>
        ProductionMaterialTransaction.Run<Guid>(context, async () =>
        {
            if (!ValidReason(request.Reason)) return InvalidReason;
            var permission = RequestPermission(kind);
            var access = await Access(actor, permission);
            if (access.IsFailure) return access.Error;
            var stock = await EligibleStock(request.ShelfStockId, kind, request.ExpectedQuantity);
            if (stock.IsFailure) return stock.Error;
            var selected = stock.Value;
            if (selected.Warehouse.DepartmentId != access.Value.DepartmentId)
                return Error.Forbidden("MaterialDisposal.Department", "Request disposal from your own department's store.");
            var existing = await context.MaterialDisposals.SingleOrDefaultAsync(row => row.ShelfMaterialBatchId == selected.Shelf.Id
                && (row.Status == MaterialDisposalStatus.Pending || row.Status == MaterialDisposalStatus.Approved));
            if (existing is not null)
                return Error.Conflict("MaterialDisposal.Exists", "This shelf already has an open disposal request.");
            var lot = selected.Shelf.MaterialBatch;
            var ar = await MigrationBatchReferences.Current(context, lot.Id);
            var current = await Access(actor, permission);
            if (current.IsFailure || current.Value.DepartmentId != selected.Warehouse.DepartmentId)
                return Error.Forbidden("MaterialDisposal.Permission", "Your disposal access changed.");
            var row = new MaterialDisposal
            {
                Id = Guid.CreateVersion7(), ShelfMaterialBatchId = selected.Shelf.Id, MaterialBatchId = lot.Id,
                Kind = kind, DepartmentId = current.Value.DepartmentId, WarehouseId = selected.Warehouse.Id,
                WarehouseName = selected.Warehouse.Name, ShelfName = selected.Shelf.WarehouseLocationShelf.Name ?? selected.Shelf.WarehouseLocationShelf.Code,
                MaterialName = lot.Material.Name, MaterialCode = lot.Material.Code, BatchNumber = lot.BatchNumber, ArNumber = ar,
                UnitId = selected.UnitId, Unit = selected.Unit, Quantity = selected.Shelf.Quantity, ExpiredAt = selected.ExpiredAt,
                RequestedById = actor, RequestedAt = DateTime.UtcNow, RequestReason = request.Reason.Trim(),
            };
            context.MaterialDisposals.Add(row);
            if (await DirectApprovals.Automatic(context, DirectApprovalTypes.DisposalType(kind), row.Id, actor))
                (row.Status, row.ReviewedAt, row.ReviewReason) = (MaterialDisposalStatus.Approved, row.RequestedAt, DirectApprovals.SystemReason);
            await context.SaveChangesAsync();
            return row.Id;
        });

    public Task<Result> Decide(Guid actor, MaterialKind kind, Guid id, MaterialDisposalStatus next, string reason) =>
        ProductionMaterialTransaction.Run(context, async () =>
        {
            if (!ValidReason(reason)) return InvalidReason;
            var permission = DecisionPermission(kind, next);
            var access = await Access(actor, permission);
            if (access.IsFailure) return access.Error;
            var completing = next == MaterialDisposalStatus.Disposed;
            var row = await context.MaterialDisposals.SingleOrDefaultAsync(item => item.Id == id && item.Kind == kind);
            if (row is null || !await CanActIn(access.Value, row, completing, actor)) return Missing;
            if (!completing && row.RequestedById == actor && !await DirectApprovals.Named(context, DirectApprovalTypes.DisposalType(kind), id, actor))
                return Error.Forbidden("MaterialDisposal.SelfReview", "Someone else must review this disposal request.");
            var expected = completing ? MaterialDisposalStatus.Approved : MaterialDisposalStatus.Pending;
            if (row.Status != expected)
                return Error.Conflict("MaterialDisposal.Status", completing ? "Only an approved disposal can be completed." : "This request has already been reviewed.");
            Stock selected = null;
            decimal reduction = 0m;
            if (next != MaterialDisposalStatus.Rejected)
            {
                var eligible = await EligibleStock(row.ShelfMaterialBatchId, row.Kind, row.Quantity);
                if (eligible.IsFailure) return eligible.Error;
                selected = eligible.Value;
                if (selected.Warehouse.Id != row.WarehouseId || selected.Warehouse.DepartmentId != row.DepartmentId
                    || selected.UnitId != row.UnitId || selected.ExpiredAt != row.ExpiredAt || selected.Shelf.MaterialBatchId != row.MaterialBatchId)
                    return Stale;
                if (completing)
                {
                    var lot = selected.Shelf.MaterialBatch;
                    var converted = row.UnitId == lot.UoMId ? row.Quantity : MaterialDensity.Convert(row.Quantity, selected.Unit,
                        lot.UoM?.Symbol, lot.Material.DensityGramsPerMilliliter);
                    if (converted is null or <= 0 || converted > lot.TotalQuantity)
                        return Error.Conflict("MaterialDisposal.Balance", "Reconcile the batch unit and quantity before completing disposal.");
                    reduction = converted.Value;
                }
            }
            var current = await Access(actor, permission);
            if (current.IsFailure || !await CanActIn(current.Value, row, completing, actor))
                return Error.Forbidden("MaterialDisposal.Permission", "Your disposal access changed.");
            if (!completing)
            {
                var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.DisposalType(kind), id, actor,
                    next == MaterialDisposalStatus.Approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected, reason);
                if (decided.IsFailure) return decided.Error;
                if (!decided.Value)
                {
                    await context.SaveChangesAsync();
                    return Result.Success();
                }
            }
            var now = DateTime.UtcNow;
            row.Status = next;
            if (completing)
            {
                row.DisposedById = actor; row.DisposedAt = now; row.DisposalReference = reason.Trim();
                PostDisposal(row, selected.Shelf, reduction);
            }
            else
            {
                row.ReviewedById = actor; row.ReviewedAt = now; row.ReviewReason = reason.Trim();
            }
            await context.SaveChangesAsync();
            return Result.Success();
        });

    private async Task<bool> CanActIn(Scope scope, MaterialDisposal row, bool completing, Guid actor) =>
        row.DepartmentId == scope.DepartmentId || !completing && (scope.CanViewAcrossDepartments
            || await DirectApprovals.SharedStage(context, DirectApprovalTypes.DisposalType(row.Kind), row.Id, actor));

    private async Task<Result<Stock>> EligibleStock(Guid id, MaterialKind kind, decimal quantity)
    {
        var shelf = await context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes()
            .Include(item => item.MaterialBatch).ThenInclude(lot => lot.Material)
            .Include(item => item.MaterialBatch).ThenInclude(lot => lot.UoM)
            .Include(item => item.UoM)
            .Include(item => item.WarehouseLocationShelf).ThenInclude(location => location.WarehouseLocationRack)
                .ThenInclude(rack => rack.WarehouseLocation).ThenInclude(location => location.Warehouse)
            .SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt == null && item.MaterialBatch.DeletedAt == null
                && item.MaterialBatch.Material.DeletedAt == null && item.MaterialBatch.Material.Kind == kind
                && item.WarehouseLocationShelf.DeletedAt == null && item.WarehouseLocationShelf.WarehouseLocationRack.DeletedAt == null
                && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.DeletedAt == null
                && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DeletedAt == null
                && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department.DeletedAt == null);
        if (shelf is null) return Missing;
        var warehouse = shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse;
        if (warehouse.DepartmentId is null || warehouse.Type != MaterialStoreLedger.StoreType(kind))
            return Error.Validation("MaterialDisposal.Warehouse", "Choose shelf stock in the material's raw or packaging store.");
        if (shelf.Quantity <= 0 || shelf.Quantity != quantity) return Stale;
        var now = DateTime.UtcNow;
        var expiry = MaterialValidity.EffectiveDate(shelf.MaterialBatch, now);
        if (!MaterialValidity.IsExpiredDate(expiry, now))
            return Error.Conflict("MaterialDisposal.NotExpired", "The batch is still within its effective expiry or retest date.");
        if (await ProductionMaterialAllocator.UnissuedReservations(context).AnyAsync(hold => hold.MaterialBatchId == shelf.MaterialBatchId
            && hold.Quantity > 0 && (hold.WarehouseLocationShelfId == shelf.WarehouseLocationShelfId || hold.WarehouseLocationShelfId == null)))
            return Error.Conflict("MaterialDisposal.Reserved", "Resolve the production reservation before disposing of the shelf stock.");
        var unit = shelf.UoM ?? shelf.MaterialBatch.UoM;
        if (unit is null || unit.DeletedAt.HasValue || string.IsNullOrWhiteSpace(unit.Symbol))
            return Error.Conflict("MaterialDisposal.Unit", "Reconcile the shelf stock unit before disposal.");
        return new Stock(shelf, warehouse, unit.Id, unit.Symbol, expiry.Value);
    }

    private void PostDisposal(MaterialDisposal row, ShelfMaterialBatch shelf, decimal reduction)
    {
        shelf.Quantity = 0;
        shelf.DeletedAt = row.DisposedAt;
        shelf.LastDeletedById = row.DisposedById;
        shelf.MaterialBatch.TotalQuantity -= reduction;
        shelf.MaterialBatch.QuantityAssigned = Math.Max(0, shelf.MaterialBatch.QuantityAssigned - reduction);
        context.BinCardInformation.Add(new BinCardInformation
        {
            MaterialBatchId = row.MaterialBatchId, WarehouseId = row.WarehouseId, UoMId = row.UnitId,
            QuantityIssued = row.Quantity, BalanceQuantity = 0, ArNumber = row.ArNumber?.Length <= 500 ? row.ArNumber : null,
            Description = $"Expired material disposal {row.Id:D}",
        });
        context.InventoryLedgers.Add(new InventoryLedger
        {
            TransactionType = "MaterialExpiryDisposal", ReferenceId = row.Id.ToString("D"), ShelfMaterialBatchId = shelf.Id,
            ChangeAmount = -row.Quantity, PostTransactionBalance = 0, Notes = row.DisposalReference,
        });
    }

    private static bool ValidReason(string reason) => reason?.Trim().Length is >= 3 and <= 1000;
}
