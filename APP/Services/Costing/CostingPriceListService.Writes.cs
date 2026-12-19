using APP.Repository;
using APP.Services.Approvals;
using System.Data;
using APP.Services.Authorization;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Reviews;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace APP.Services.Costing;

public sealed partial class CostingPriceListService
{
    private static Error Conflict => Error.Conflict("CostingPriceList.Stale", "The revision changed. Reload it before continuing.");
    private async Task<Error> Require(Guid actor, string key) => (await CurrentPermissionSet.Load(context, actor)).Contains(key)
        ? null : Error.Forbidden("CostingPriceList.Permission", $"You need {key} for this action.");

    private async Task<Result<Guid>> Write(Func<Task<Result<Guid>>> action)
    {
        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        try
        {
            var result = await action();
            if (result.IsSuccess && transaction is not null) await transaction.CommitAsync();
            return result;
        }
        catch (DbUpdateConcurrencyException) { return Conflict; }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" or "40001" }) { return Conflict; }
        catch (PostgresException exception) when (exception.SqlState is "23505" or "40001") { return Conflict; }
    }

    private Error Header(PrepareCostingPriceListRequest request, bool isCorrection = false)
    {
        if (!Enum.IsDefined(request.Division) || string.IsNullOrWhiteSpace(request.DocumentNumber) || string.IsNullOrWhiteSpace(request.RevisionReason))
            return Error.Validation("CostingPriceList.Header", "Choose a division and enter the document number and revision reason.");
        if (request.RevisionNumber < 0 || request.EffectiveFrom == default || (!isCorrection && request.EffectiveFrom.Date < Now.Date))
            return Error.Validation("CostingPriceList.EffectiveDate", "Enter a revision number and an effective date of today or later.");
        return null;
    }

    public Task<Result<Guid>> Prepare(PrepareCostingPriceListRequest request, Guid actor, bool revise) => Write(async () =>
    {
        var key = revise ? PermissionKeys.CanReviseCostingPriceList : PermissionKeys.CanCreateCostingPriceList;
        var denied = await Require(actor, key); if (denied is not null) return denied;
        var problem = Header(request); if (problem is not null) return problem;
        if (await OpenRevisions(request.Division).AnyAsync())
            return Error.Conflict("CostingPriceList.Open", "A revision for this division is already being prepared.");
        var previous = await ActiveRevisions.Where(list => list.Division == request.Division && list.CorrectionOfId == null
                && list.Status == CostingPriceListStatus.Approved)
            .OrderByDescending(list => list.RevisionNumber).FirstOrDefaultAsync();
        if (revise != (previous is not null) || request.PreviousRevisionId != previous?.Id)
            return Error.Conflict("CostingPriceList.Previous", "Prepare a new revision from the latest approved price list.");
        if (previous is not null && (request.RevisionNumber <= previous.RevisionNumber || request.EffectiveFrom.Date <= previous.EffectiveFrom.Date))
            return Error.Validation("CostingPriceList.Revision", "The revision number and effective date must be later than the preceding approved revision.");
        var list = new CostingPriceList
        {
            Id = Guid.NewGuid(), Division = request.Division, DocumentNumber = request.DocumentNumber.Trim(), RevisionNumber = request.RevisionNumber,
            PreviousRevisionId = previous?.Id, RevisionReason = request.RevisionReason.Trim(),
            EffectiveFrom = DateTime.SpecifyKind(request.EffectiveFrom.Date, DateTimeKind.Utc), Status = CostingPriceListStatus.Draft,
            Version = 1, CreatedAt = Now, CreatedById = actor,
        };
        if (previous is not null)
        {
            list.Lines = await CopyLines(await PublishedSnapshotId(context, previous.Id, Now), actor);
        }
        else
        {
            // Pack styles are separate prices. Legacy product-level prices are unambiguous only for a single style.
            var packs = await context.ProductPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
                .Where(pack => pack.DeletedAt == null && pack.Product.DeletedAt == null && pack.Product.Division == request.Division)
                .Select(pack => new { pack.Id, pack.Name, pack.ProductId, ProductName = pack.Product.Name, pack.Product.Code, pack.Product.DepartmentId,
                    Count = pack.Product.Packings.Count(style => style.DeletedAt == null),
                    Price = pack.Product.Prices.OrderByDescending(price => price.Date).Select(price => (decimal?)price.Price).FirstOrDefault(),
                    CurrencyId = pack.Product.Prices.OrderByDescending(price => price.Date).Select(price => price.CurrencyId).FirstOrDefault() }).ToListAsync();
            var baseId = await APP.Repository.CustomerPricingResolver.BaseCurrencyIdAsync(context);
            var labels = await APP.Repository.CustomerPricingResolver.CurrencyLabelsAsync(context);
            list.Lines = packs.Select(pack =>
            {
                var priced = pack.Count == 1 && pack.Price > 0 && (pack.CurrencyId ?? baseId).HasValue;
                var currency = priced ? APP.Repository.CustomerPricingResolver.Label(labels, pack.CurrencyId ?? baseId) : null;
                return new CostingPriceListLine { Id = Guid.NewGuid(), ProductId = pack.ProductId, ProductPackingId = pack.Id, PackingStyle = pack.Name,
                    ProductCode = pack.Code, ProductName = pack.ProductName, DepartmentId = pack.DepartmentId,
                    Price = priced ? pack.Price : null, PriceUoM = "pack", CurrencyId = currency?.Id, CurrencyName = currency?.Name,
                    CurrencySymbol = currency?.Symbol, CreatedAt = Now, CreatedById = actor };
            }).ToList();
        }
        denied = await Require(actor, key); if (denied is not null) return denied;
        context.CostingPriceLists.Add(list);
        await context.SaveChangesAsync();
        return list.Id;
    });

    private async Task<Result<CostingPriceList>> Editable(Guid id, int version)
    {
        var list = await context.CostingPriceLists.FirstOrDefaultAsync(item => item.Id == id);
        if (list is null) return Missing;
        if (list.Version != version) return Conflict;
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
        if (list.Status != CostingPriceListStatus.Draft && !(list.Status == CostingPriceListStatus.Pending
            && review is { Status: DocumentReviewStatus.AwaitingReview or DocumentReviewStatus.Returned }))
            return Error.Conflict("CostingPriceList.Locked", "Approved, rejected and approval-stage revisions cannot be edited. Prepare a new revision.");
        return list;
    }

    private void Changed(CostingPriceList list, Guid actor)
    { list.Version++; list.UpdatedAt = Now; list.LastUpdatedById = actor; }

    private Task<List<CostingPriceListLine>> CopyLines(Guid sourceId, Guid actor)
    {
        var now = Now;
        return context.CostingPriceListLines.AsNoTracking().Where(line => line.CostingPriceListId == sourceId)
            .Select(line => new CostingPriceListLine
            {
                Id = Guid.NewGuid(), ProductId = line.ProductId, ProductPackingId = line.ProductPackingId, PackingStyle = line.PackingStyle,
                ProductCode = line.ProductCode, ProductName = line.ProductName, DepartmentId = line.DepartmentId,
                Price = line.Price, PriceUoM = line.PriceUoM, CurrencyId = line.CurrencyId, CurrencyName = line.CurrencyName,
                CurrencySymbol = line.CurrencySymbol, CreatedAt = now, CreatedById = actor,
            }).ToListAsync();
    }

    public Task<Result<Guid>> Correct(Guid id, int version, Guid actor) => Write(async () =>
    {
        var denied = await Require(actor, PermissionKeys.CanCorrectCostingPriceList);
        if (denied is not null) return denied;
        var revision = await context.CostingPriceLists.SingleOrDefaultAsync(list => list.Id == id);
        if (revision is null) return Missing;
        if (revision.Version != version) return Conflict;
        if (revision.Status != CostingPriceListStatus.Approved || revision.CorrectionOfId.HasValue)
            return Error.Conflict("CostingPriceList.Correction", "Open an approved price-list revision to start a correction.");
        if (await OpenRevisions(revision.Division).AnyAsync())
            return Error.Conflict("CostingPriceList.Open", "Finish or delete the revision or correction already in progress for this division.");

        var snapshotId = await PublishedSnapshotId(context, id, Now);
        var source = await ActiveRevisions.SingleAsync(list => list.Id == snapshotId);
        var correction = new CostingPriceList
        {
            Id = Guid.NewGuid(), CorrectionOfId = id, Division = revision.Division,
            RevisionNumber = revision.RevisionNumber, PreviousRevisionId = revision.PreviousRevisionId,
            EffectiveFrom = revision.EffectiveFrom, Status = CostingPriceListStatus.Draft, Version = 1,
            DocumentNumber = source.DocumentNumber, RevisionReason = source.RevisionReason,
            CreatedAt = Now, CreatedById = actor,
            Lines = await CopyLines(snapshotId, actor),
        };

        denied = await Require(actor, PermissionKeys.CanCorrectCostingPriceList);
        if (denied is not null) return denied;
        Changed(revision, actor);
        context.CostingPriceLists.Add(correction);
        await context.SaveChangesAsync();
        return correction.Id;
    });

    public Task<Result<Guid>> Delete(Guid id, int version, Guid actor) => Write(async () =>
    {
        var denied = await Require(actor, PermissionKeys.CanDeleteCostingPriceList);
        if (denied is not null) return denied;
        var list = await context.CostingPriceLists.SingleOrDefaultAsync(item => item.Id == id);
        if (list is null) return Missing;
        if (list.Version != version) return Conflict;
        if (list.CorrectionOfId.HasValue && list.Status == CostingPriceListStatus.Approved)
            return Error.Conflict("CostingPriceList.Correction", "An approved correction is part of its revision. Delete the revision to remove it from use.");
        var openCorrection = await OpenRevisions(list.Division).AsTracking().SingleOrDefaultAsync(item => item.CorrectionOfId == id);

        denied = await Require(actor, PermissionKeys.CanDeleteCostingPriceList);
        if (denied is not null) return denied;
        MarkDeleted(list, actor);
        if (openCorrection is not null) MarkDeleted(openCorrection, actor);
        await context.SaveChangesAsync();
        return id;
    });

    private void MarkDeleted(CostingPriceList list, Guid actor)
    {
        list.DeletedAt = Now;
        list.LastDeletedById = actor;
        Changed(list, actor);
    }

    public Task<Result<Guid>> Update(Guid id, UpdateCostingPriceListRequest request, Guid actor) => Write(async () =>
    {
        var denied = await Require(actor, PermissionKeys.CanEditCostingPriceList); if (denied is not null) return denied;
        var loaded = await Editable(id, request.Version); if (loaded.IsFailure) return loaded.Error;
        var list = loaded.Value;
        var isCorrection = list.CorrectionOfId.HasValue;
        var problem = Header(request, isCorrection); if (problem is not null) return problem;
        if (request.Division != list.Division || request.PreviousRevisionId != list.PreviousRevisionId)
            return Error.Validation("CostingPriceList.Scope", "The revision's division and predecessor cannot change.");
        if (isCorrection && (request.RevisionNumber != list.RevisionNumber || request.EffectiveFrom.Date != list.EffectiveFrom.Date))
            return Error.Validation("CostingPriceList.Correction", "A correction keeps the same revision number and effective date.");
        if (!isCorrection && list.PreviousRevisionId.HasValue)
        {
            var previous = await context.CostingPriceLists.IgnoreQueryFilters().AsNoTracking().SingleAsync(item => item.Id == list.PreviousRevisionId);
            if (request.RevisionNumber <= previous.RevisionNumber || request.EffectiveFrom.Date <= previous.EffectiveFrom.Date)
                return Error.Validation("CostingPriceList.Revision", "Use a later revision number and effective date than the preceding revision.");
        }
        list.DocumentNumber = request.DocumentNumber.Trim(); list.RevisionNumber = request.RevisionNumber;
        list.EffectiveFrom = DateTime.SpecifyKind(request.EffectiveFrom.Date, DateTimeKind.Utc); list.RevisionReason = request.RevisionReason.Trim();
        Changed(list, actor);
        denied = await Require(actor, PermissionKeys.CanEditCostingPriceList); if (denied is not null) return denied;
        await context.SaveChangesAsync();
        denied = await Require(actor, PermissionKeys.CanEditCostingPriceList); if (denied is not null) return denied;
        await DocumentReviewGate.NoteEditAsync(context, ModelType, id, actor);
        return id;
    });

    public Task<Result<Guid>> SaveLine(Guid id, SaveCostingPriceListLineRequest request, Guid actor) => Write(async () =>
    {
        var denied = await Require(actor, PermissionKeys.CanEditCostingPriceList); if (denied is not null) return denied;
        var loaded = await Editable(id, request.Version); if (loaded.IsFailure) return loaded.Error;
        var list = loaded.Value;
        var pack = await context.ProductPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.Id == request.ProductPackingId && item.ProductId == request.ProductId && item.DeletedAt == null
                && item.Product.DeletedAt == null && item.Product.Division == list.Division)
            .Select(item => new { PackingStyle = item.Name, ProductName = item.Product.Name, item.Product.Code, item.Product.DepartmentId }).FirstOrDefaultAsync();
        if (pack is null) return Error.Validation("CostingPriceList.Packing", "Choose an active product and its own packing style from this division.");
        if (request.Price.HasValue && (request.Price <= 0 || !request.CurrencyId.HasValue))
            return Error.Validation("CostingPriceList.Price", "Enter a positive price per complete pack and choose its currency, or leave it unpriced.");
        var currency = request.Price.HasValue ? await context.Currencies.AsNoTracking().Where(item => item.Id == request.CurrencyId)
            .Select(item => new { item.Id, item.Name, item.Symbol }).FirstOrDefaultAsync() : null;
        if (request.Price.HasValue && currency is null) return Error.Validation("CostingPriceList.Currency", "Choose an active currency.");
        var line = await context.CostingPriceListLines.FirstOrDefaultAsync(item => item.CostingPriceListId == id
            && item.ProductId == request.ProductId && item.ProductPackingId == request.ProductPackingId);
        if (line is null) { line = new() { Id = Guid.NewGuid(), CostingPriceListId = id, ProductId = request.ProductId,
            ProductPackingId = request.ProductPackingId, CreatedAt = Now, CreatedById = actor }; context.CostingPriceListLines.Add(line); }
        line.ProductCode = pack.Code; line.ProductName = pack.ProductName; line.PackingStyle = pack.PackingStyle;
        line.DepartmentId = pack.DepartmentId; line.Price = request.Price; line.PriceUoM = "pack";
        line.CurrencyId = currency?.Id; line.CurrencyName = currency?.Name; line.CurrencySymbol = currency?.Symbol;
        line.UpdatedAt = Now; line.LastUpdatedById = actor; Changed(list, actor);
        denied = await Require(actor, PermissionKeys.CanEditCostingPriceList); if (denied is not null) return denied;
        await context.SaveChangesAsync();
        denied = await Require(actor, PermissionKeys.CanEditCostingPriceList); if (denied is not null) return denied;
        await DocumentReviewGate.NoteEditAsync(context, ModelType, id, actor);
        return id;
    });

    public Task<Result<Guid>> Submit(Guid id, SubmitCostingPriceListRequest request, Guid actor) => Write(async () =>
    {
        var denied = await Require(actor, PermissionKeys.CanSubmitCostingPriceList); if (denied is not null) return denied;
        var list = await context.CostingPriceLists.FirstOrDefaultAsync(item => item.Id == id);
        if (list is null) return Missing;
        if (list.Version != request.Version) return Conflict;
        if (list.Status != CostingPriceListStatus.Draft) return Error.Conflict("CostingPriceList.Status", "Only a draft can be submitted.");
        if (await RequiredApprovals.Missing(context, ModelType, "CostingPriceList.Workflow") is { } missing) return missing;
        if (!list.CorrectionOfId.HasValue && list.EffectiveFrom.Date < Now.Date)
            return Error.Validation("CostingPriceList.EffectiveDate", "Update the effective date before submitting.");
        if (!await context.CostingPriceListLines.AnyAsync(line => line.CostingPriceListId == id && line.Price > 0))
            return Error.Validation("CostingPriceList.Lines", "Set at least one product packing-style price before submitting.");
        list.Status = CostingPriceListStatus.Pending; Changed(list, actor);
        denied = await Require(actor, PermissionKeys.CanSubmitCostingPriceList); if (denied is not null) return denied;
        await context.SaveChangesAsync();
        denied = await Require(actor, PermissionKeys.CanSubmitCostingPriceList); if (denied is not null) return denied;
        await approvals.CreateInitialApprovalsAsync(ModelType, id, actor);
        return id;
    });

    private static bool AtApproval(CostingPriceListStatus status, DocumentReview review) =>
        status == CostingPriceListStatus.Pending && review?.Status == DocumentReviewStatus.Confirmed;

    /// <summary>Whether the revision waits for this person, or for somebody who delegated their approvals to them.</summary>
    private async Task<(bool Assigned, ActingIdentity Delegator)> ApproverFor(Guid id, Guid actor)
    {
        var roles = await context.UserRoles.Where(link => link.UserId == actor).Select(link => link.RoleId).ToListAsync();
        if (await (await PendingApprovalQueries.For(context, actor, roles)).CostingPriceLists.AnyAsync(list => list.Id == id)) return (true, null);
        foreach (var delegator in await new ApprovalDelegationService(context).ActiveDelegators(actor, Now))
            if (await (await PendingApprovalQueries.For(context, delegator.UserId, delegator.RoleIds, actor)).CostingPriceLists.AnyAsync(list => list.Id == id))
                return (true, delegator);
        return (false, null);
    }

    /// <summary>
    /// The approver sends the revision back to whoever prepared it, with its prices kept. It is checked again and every
    /// approver decides again, because what they signed may change. The review history keeps the check and this return.
    /// </summary>
    public Task<Result<Guid>> ReturnFromApproval(Guid id, ReturnCostingPriceListRequest request, Guid actor) => Write(async () =>
    {
        const string key = PermissionKeys.CanReturnCostingPriceListApproval;
        var denied = await Require(actor, key); if (denied is not null) return denied;
        var comments = request.Comments?.Trim();
        if (string.IsNullOrEmpty(comments)) return Error.Validation("CostingPriceList.Comments", "Say what needs correcting.");
        if (comments.Length > 1000) return Error.Validation("CostingPriceList.Comments", "Keep the comment to 1,000 characters or fewer.");
        var list = await context.CostingPriceLists.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id);
        if (list is null) return Missing;
        if (list.Version != request.Version) return Conflict;
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
        if (!AtApproval(list.Status, review))
            return Error.Conflict("CostingPriceList.Status", "Only a revision waiting for approval can be returned here.");
        var (assigned, delegator) = await ApproverFor(id, actor);
        if (!assigned) return Error.Forbidden("Approval.Unauthorized", "This revision is not waiting for your approval.");
        if (delegator is not null)
        {
            var name = await new ApprovalDelegationService(context).NameOf(actor);
            comments = ApprovalDelegationService.OnBehalfComment(name, delegator, comments);
            if (comments.Length > 1000) comments = comments[..1000];
        }

        // Without stages the next confirmed check opens a new round from the workflow.
        context.CostingPriceListApprovals.RemoveRange(list.Approvals);
        (review.Status, review.ReviewedById, review.ReviewedAt, review.Comments, review.ApprovalsStartedAt) =
            (DocumentReviewStatus.Returned, actor, Now, comments, null);
        DocumentReviewGate.Record(context, review, DocumentReviewAction.Returned, actor, comments);
        ReviewAlerts.TellReturned(context, await ReviewDocumentTypes.LoadAsync(context, ModelType, id), review.PreparedById, actor, comments);
        Changed(list, actor);
        denied = await Require(actor, key); if (denied is not null) return denied;
        await context.SaveChangesAsync();
        return id;
    });
}
