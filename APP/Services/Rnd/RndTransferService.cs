using APP.IRepository;
using APP.Repository;
using APP.Services.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.BillOfMaterials.Request;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed partial class RndTransferService(ApplicationDbContext context, IQcSignatureService signatures, IBoMRepository billsOfMaterials) : IRndTransferService
{
    internal static IQueryable<RndTechnologyTransfer> Rows(ApplicationDbContext context) => context.RndTechnologyTransfers.AsNoTracking().IgnoreQueryFilters()
        .Include(item => item.RndFormulation).Include(item => item.Procedure).Include(item => item.ExecutionStartedBy).Include(item => item.CompletedBy);

    internal static T Fill<T>(T dto, RndTechnologyTransfer item) where T : RndTechnologyTransferSummaryDto
    {
        (dto.Id, dto.RndProjectId, dto.Code, dto.Status) = (item.Id, item.RndProjectId, item.Code, item.Status);
        (dto.RndFormulationId, dto.FormulaVersion) = (item.RndFormulationId, item.RndFormulation?.Version ?? 0);
        (dto.ProcedureId, dto.ProcedureTitle, dto.ProcedureVersion) = (item.ProcedureId, item.Procedure?.Title, item.Procedure?.Version ?? 0);
        (dto.CreatedAt, dto.ExecutionStartedAt, dto.ExecutionStartedBy) = (item.CreatedAt, item.ExecutionStartedAt, RndPeople.Person(item.ExecutionStartedBy));
        (dto.CompletedAt, dto.CompletedBy, dto.CancelReason) = (item.CompletedAt, RndPeople.Person(item.CompletedBy), item.CancelReason);
        return dto;
    }

    private async Task<Result> Change(Guid id, Guid userId, string permission, Func<RndWork, RndTechnologyTransfer, Task<Error>> change)
    {
        var project = await context.RndTechnologyTransfers.Where(item => item.Id == id).Select(item => (Guid?)item.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run(context, project, userId, permission, async work => await change(work, await context.RndTechnologyTransfers.SingleAsync(item => item.Id == id)));
    }

    public async Task<Result<Guid>> Create(CreateRndTechnologyTransferRequest request, Guid userId)
    {
        var project = await context.RndFormulations.Where(item => item.Id == request.RndFormulationId).Select(item => (Guid?)item.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run<Guid>(context, project, userId, PermissionKeys.CanCreateRndTechnologyTransfer, async work =>
        {
            if (work.Project.Status != RndProjectStatus.TechnologyTransfer) return RndErrors.State("Project", "Move the project to technology transfer first.");
            if (await context.RndTechnologyTransfers.AnyAsync(item => item.RndProjectId == work.Project.Id && (item.Status == RndTechnologyTransferStatus.Preparing || item.Status == RndTechnologyTransferStatus.InProgress)))
                return RndErrors.State("TransferOpen", "This project already has a transfer that is not finished.");
            var formula = await context.RndFormulations.SingleAsync(item => item.Id == request.RndFormulationId);
            if (formula.Status != RndFormulationStatus.Approved) return RndErrors.State("Formula", "Only an approved formula can be transferred.");
            var procedure = await context.RndDocuments.SingleOrDefaultAsync(item => item.Id == request.ProcedureId && item.RndProjectId == work.Project.Id && item.Kind == RndDocumentKind.Procedure);
            if (procedure?.Status != RndDocumentStatus.Approved) return RndErrors.State("Procedure", "Only an approved procedure can be transferred.");
            if (procedure.RndFormulationId != formula.Id) return RndErrors.State("ProcedureFormula", "This procedure was written for another formula version.");
            var transfer = new RndTechnologyTransfer
            {
                Id = Guid.NewGuid(), RndProjectId = work.Project.Id, RndFormulationId = formula.Id, ProcedureId = procedure.Id,
                Code = await RndCodes.Next(context, "RTT", context.RndTechnologyTransfers.IgnoreQueryFilters().Select(item => item.Code)),
            };
            context.RndTechnologyTransfers.Add(transfer);
            work.Log(RndAction.TransferCreated, RndSubject.Transfer, transfer.Id, $"Opened {transfer.Code} for formula version {formula.Version} and {procedure.Code} version {procedure.Version}.");
            return transfer.Id;
        });
    }

    public Task<Result> Start(Guid id, Guid userId) =>
        Change(id, userId, PermissionKeys.CanStartRndTechnologyTransfer, async (work, transfer) =>
        {
            if (transfer.Status != RndTechnologyTransferStatus.Preparing) return RndErrors.State("TransferStatus", "This transfer has already been started or cancelled.");
            if (work.Project.Status != RndProjectStatus.TechnologyTransfer) return RndErrors.State("Project", "The project is not in technology transfer.");
            if (await Outstanding(transfer) is { Count: > 0 } missing) return RndErrors.State("Outstanding", string.Join(" ", missing));
            (transfer.Status, transfer.ExecutionStartedAt, transfer.ExecutionStartedById) = (RndTechnologyTransferStatus.InProgress, work.Now, userId);
            work.Log(RndAction.TransferStarted, RndSubject.Transfer, id, $"Started {transfer.Code}.");
            return null;
        });

    private async Task<RndDocument> Approved(RndTechnologyTransfer transfer, RndDocumentKind kind) => await context.RndDocuments.AsNoTracking()
        .Where(item => item.RndTechnologyTransferId == transfer.Id && item.Kind == kind && item.Status == RndDocumentStatus.Approved).OrderByDescending(item => item.Version).FirstOrDefaultAsync();

    /// <summary>What stands between the transfer and its next step, in full sentences.</summary>
    private async Task<List<string>> Outstanding(RndTechnologyTransfer transfer)
    {
        var missing = new List<string>();
        if (transfer.Status is RndTechnologyTransferStatus.Completed or RndTechnologyTransferStatus.Cancelled) return missing;
        var protocol = await Approved(transfer, RndDocumentKind.TransferProtocol);
        if (protocol is null) missing.Add("The transfer protocol must be approved.");
        if (!await context.RndFormulations.AnyAsync(item => item.Id == transfer.RndFormulationId && item.Status == RndFormulationStatus.Approved)) missing.Add("The formula was replaced by a newer version. Cancel this transfer and open another.");
        if (!await context.RndDocuments.AnyAsync(item => item.Id == transfer.ProcedureId && item.Status == RndDocumentStatus.Approved)) missing.Add("The procedure was replaced by a newer version. Cancel this transfer and open another.");
        if (await context.RndFormulationItems.IgnoreQueryFilters().Where(item => item.RndFormulationId == transfer.RndFormulationId && item.DeletedAt == null && item.Material.DeletedAt != null).Select(item => item.Material.Name).ToListAsync() is { Count: > 0 } removed)
            missing.Add($"The formula uses materials that were removed from the material list: {string.Join(", ", removed)}.");
        if (transfer.Status == RndTechnologyTransferStatus.Preparing) return missing;

        var project = await context.RndProjects.AsNoTracking().SingleAsync(item => item.Id == transfer.RndProjectId);
        if (project.ProductId is null) missing.Add("Link the project to a product, so the bill of materials has somewhere to go.");
        else if (await UnitsPerFullBatch(project.ProductId.Value) is null) missing.Add("Give the product its composition unit and full batch size, so the quantities of a full batch can be worked out.");
        var trials = await context.RndTrialBatches.AsNoTracking().Where(item => item.RndTechnologyTransferId == transfer.Id).ToListAsync();
        var needed = RndJson.Read<RndDocumentContent>(protocol?.ContentJson)?.TransferProtocol?.BatchesRequired ?? 1;
        var good = trials.Count(item => item is { Outcome: RndTrialOutcome.MetObjective, DevelopmentUseOnly: false, RecordReviewedAt: not null });
        if (good < needed) missing.Add($"{good} of {needed} transfer batches met their objective and were reviewed.");
        if (trials.Where(item => item.StartedAt is not null && item.RecordReviewedAt is null).Select(item => item.BatchCode).ToList() is { Count: > 0 } open) missing.Add($"Finish and review {string.Join(", ", open)}.");
        var trialIds = trials.Select(item => item.Id).ToList();
        var deviations = await context.RndDeviations.Where(item => item.Status != RndDeviationStatus.Closed
            && (item.RndTechnologyTransferId == transfer.Id || item.RndTrialBatchId.HasValue && trialIds.Contains(item.RndTrialBatchId.Value))).Select(item => item.Code).ToListAsync();
        if (deviations.Count > 0) missing.Add($"Close these deviations: {string.Join(", ", deviations)}.");
        var report = await Approved(transfer, RndDocumentKind.TransferReport);
        if (report is null) missing.Add("The transfer report must be approved.");
        else if (!RndJson.Read<RndDocumentContent>(report.ContentJson).TransferReport.IsComplete) missing.Add("The approved transfer report says the transfer is not complete.");
        return missing;
    }

    public async Task<Result> Complete(Guid id, SignRndRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(id, userId, PermissionKeys.CanCompleteRndTechnologyTransfer, async (work, transfer) =>
        {
            if (transfer.Status != RndTechnologyTransferStatus.InProgress) return RndErrors.State("TransferStatus", "Only a transfer in progress can be completed.");
            if (await Outstanding(transfer) is { Count: > 0 } missing) return RndErrors.State("Outstanding", string.Join(" ", missing));
            var productId = work.Project.ProductId.Value;
            if (await DeletedProductGuard.Refuse(context, productId) is { } deleted) return deleted;

            (transfer.Status, transfer.CompletedAt, transfer.CompletedById) = (RndTechnologyTransferStatus.Completed, work.Now, userId);
            var drafts = await Drafts(work, transfer, productId);
            context.RndProductionDrafts.AddRange(drafts);
            await RndAlerts.Ask(context, NotificationType.RndDraftWaiting, PermissionKeys.CanApproveRndProductionDraft, userId, $"{transfer.Code} sent a bill of materials and a procedure for Production to approve.");
            work.Log(RndAction.TransferCompleted, RndSubject.Transfer, id, $"Completed {transfer.Code}. A bill of materials and a procedure went to Production for approval.", request.Comment?.Trim());
            work.Sign(RndSignatureMeaning.TransferCompleted, RndSubject.Transfer, id, transfer.Code, new
            {
                Comment = request.Comment?.Trim(), transfer.RndFormulationId, transfer.ProcedureId, Protocol = (await Approved(transfer, RndDocumentKind.TransferProtocol)).ContentHash,
                Report = (await Approved(transfer, RndDocumentKind.TransferReport)).ContentHash, Drafts = drafts.Select(item => new { item.Kind, item.ContentHash }),
            });
            return null;
        });
    }

    /// <summary>The same factor the product page uses for a bill of materials. Null until the product has both figures.</summary>
    private async Task<decimal?> UnitsPerFullBatch(Guid productId)
    {
        var product = await context.Products.IgnoreQueryFilters().Where(item => item.Id == productId).Select(item => new { item.BaseQuantity, item.FullBatchSize }).SingleAsync();
        return product.BaseQuantity > 0 && product.FullBatchSize > 0 ? product.FullBatchSize / product.BaseQuantity : null;
    }

    private async Task<List<RndProductionDraft>> Drafts(RndWork work, RndTechnologyTransfer transfer, Guid productId)
    {
        var formula = await context.RndFormulations.AsNoTracking().IgnoreQueryFilters().AsSplitQuery().Include(item => item.Items.Where(line => line.DeletedAt == null)).ThenInclude(item => item.Material).Include(item => item.Items).ThenInclude(item => item.BaseUoM)
            .Include(item => item.Items).ThenInclude(item => item.Substitutes).SingleAsync(item => item.Id == transfer.RndFormulationId);
        var items = formula.Items.Where(item => item.DeletedAt == null).OrderBy(item => item.Order).ToList();
        var units = (await UnitsPerFullBatch(productId)).Value;
        // Production weighs what the bill of materials says, so it carries the overage in both figures.
        static decimal PerUnit(RndFormulationItem item) => RndBatchQuantities.WithOverage(item.BaseQuantity, item.OveragePercent);
        var bom = RndJson.Write(new RndDraftBomContent
        {
            FormulaVersion = formula.Version, MasterFormulaNumber = $"MF-{work.Project.Code}-V{formula.Version}",
            Lines = items.Select(item => new RndDraftBomLineDto
            {
                Order = item.Order, MaterialId = item.MaterialId, MaterialCode = item.Material?.Code, MaterialName = item.Material?.Name, Grade = item.Grade,
                BaseQuantity = PerUnit(item), PrescribedQuantity = PerUnit(item) * units, Unit = item.BaseUoM?.Symbol, IsPackaging = item.Material?.Kind == MaterialKind.Package,
            }).ToList(),
            Request = new CreateBillOfMaterialRequest
            {
                ProductId = productId, Items = items.Where(item => item.Material?.Kind != MaterialKind.Package).Select(item => new CreateBoMItemsRequest
                {
                    MaterialId = item.MaterialId, IsSubstitutable = item.IsSubstitutable, Grade = item.Grade, CasNumber = item.CasNumber, BaseQuantity = PerUnit(item), BaseUoMId = item.BaseUoMId,
                    Order = item.Order, PrescribedQuantity = PerUnit(item) * units, SubstituteMaterialIds = item.Substitutes.Where(other => other.DeletedAt == null).Select(other => other.SubstituteMaterialId).ToList(),
                }).ToList(),
            },
        });
        var procedure = await context.RndDocuments.AsNoTracking().SingleAsync(item => item.Id == transfer.ProcedureId);
        RndProductionDraft New(RndProductionDraftKind kind, string json) => new()
            { Id = Guid.NewGuid(), RndTechnologyTransferId = transfer.Id, ProductId = productId, Kind = kind, ContentJson = json, ContentHash = RndJson.Hash(json) };
        return [New(RndProductionDraftKind.BillOfMaterials, bom), New(RndProductionDraftKind.Procedure, procedure.ContentJson)];
    }

    public Task<Result> Cancel(Guid id, RndTrialReasonRequest request, Guid userId) =>
        Change(id, userId, PermissionKeys.CanCancelRndTechnologyTransfer, async (work, transfer) =>
        {
            if (transfer.Status is not (RndTechnologyTransferStatus.Preparing or RndTechnologyTransferStatus.InProgress)) return RndErrors.State("TransferStatus", "This transfer is already closed.");
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndErrors.Invalid("Reason", "Say why the transfer is being cancelled.");
            var open = await context.RndTrialBatches.Where(item => item.RndTechnologyTransferId == id && item.StartedAt != null && item.EndedAt == null).Select(item => item.BatchCode).ToListAsync();
            if (open.Count > 0) return RndErrors.State("TrialsOpen", $"End or abort these batches first: {string.Join(", ", open)}.");
            (transfer.Status, transfer.CancelReason) = (RndTechnologyTransferStatus.Cancelled, request.Reason.Trim());
            foreach (var document in await context.RndDocuments.Where(item => item.RndTechnologyTransferId == id && (item.Status == RndDocumentStatus.Draft || item.Status == RndDocumentStatus.InReview || item.Status == RndDocumentStatus.Reviewed)).ToListAsync())
            {
                document.Status = RndDocumentStatus.Withdrawn;
                work.Log(RndAction.DocumentWithdrawn, RndSubject.Document, document.Id, $"Withdrew {document.Code} version {document.Version} because {transfer.Code} was cancelled.", transfer.CancelReason);
            }
            work.Log(RndAction.TransferCancelled, RndSubject.Transfer, id, $"Cancelled {transfer.Code}.", transfer.CancelReason);
            return null;
        });

    public async Task<Result<Paginateable<IEnumerable<RndTechnologyTransferSummaryDto>>>> GetTransfers(int page, int pageSize, Guid? projectId, RndTechnologyTransferStatus? status)
    {
        var query = Rows(context);
        if (projectId is { } project) query = query.Where(item => item.RndProjectId == project);
        if (status is { } state) query = query.Where(item => item.Status == state);
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(item => item.CreatedAt), page, pageSize, item => Fill(new RndTechnologyTransferSummaryDto(), item));
    }

    public async Task<Result<RndTechnologyTransferDto>> GetTransfer(Guid id)
    {
        var transfer = await Rows(context).SingleOrDefaultAsync(item => item.Id == id);
        if (transfer is null) return RndErrors.NotFound;
        var dto = Fill(new RndTechnologyTransferDto(), transfer);
        dto.Documents = (await RndDocumentService.Summaries(context).Where(item => item.RndTechnologyTransferId == id).OrderBy(item => item.Kind).ThenByDescending(item => item.Version).ToListAsync()).Select(RndDocumentService.Summary).ToList();
        dto.Trials = await context.RndTrialBatches.AsNoTracking().Where(item => item.RndTechnologyTransferId == id).OrderBy(item => item.CreatedAt).Select(item => new RndTrialSummaryDto
        {
            Id = item.Id, BatchCode = item.BatchCode, ScaleType = item.ScaleType, Purpose = item.Purpose, Status = item.Status, Outcome = item.Outcome, DevelopmentUseOnly = item.DevelopmentUseOnly, RecordReviewedAt = item.RecordReviewedAt,
        }).ToListAsync();
        dto.Drafts = (await DraftRows().Where(item => item.RndTechnologyTransferId == id).OrderBy(item => item.Kind).ToListAsync()).Select(item => Fill(new RndProductionDraftSummaryDto(), item)).ToList();
        dto.Outstanding = await Outstanding(transfer);
        (dto.Signatures, dto.Events) = await RndLedger.For(context, RndSubject.Transfer, id);
        return dto;
    }
}
