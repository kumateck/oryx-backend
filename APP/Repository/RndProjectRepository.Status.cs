using APP.Services.Rnd;
using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Moving a project forward. Each step needs the evidence the step before it should have produced; stepping back, holding,
/// cancelling and finishing early need a reason.
/// </summary>
public partial class RndProjectRepository
{
    public Task<Result> UpdateStatus(Guid id, UpdateRndProjectStatusRequest request, Guid userId) =>
        RndWork.Run(context, id, userId, PermissionKeys.CanUpdateRndProjectStatus, async work =>
        {
            var project = work.Project;
            var (from, to, reason) = (project.Status, request.Status, request.Comments?.Trim());
            if (!Enum.IsDefined(to)) return Error.Validation("RndProject.Status", "Choose the new status.");
            if (from is RndProjectStatus.Completed or RndProjectStatus.Cancelled)
                return Error.Conflict("RndProject.InvalidStatus", $"This project is already {RndDocumentRules.Words(from.ToString())}.");
            if (from == to) return Error.Conflict("RndProject.InvalidStatus", "The project already has this status.");
            if (Refused(project, to) is { } refused) return refused;

            var needsReason = to is RndProjectStatus.OnHold or RndProjectStatus.Cancelled || from != RndProjectStatus.OnHold && to < from
                || to == RndProjectStatus.Completed && !await context.RndTechnologyTransfers.AnyAsync(item => item.RndProjectId == id && item.Status == RndTechnologyTransferStatus.Completed);
            if (needsReason && string.IsNullOrEmpty(reason))
                return Error.Validation("RndProject.Reason", to == RndProjectStatus.Completed
                    ? "No transfer was completed. Say why the project is being closed without one." : "Give a reason.");
            if (to == RndProjectStatus.TechnologyTransfer && from == RndProjectStatus.InDevelopment && await NotReadyForTransfer(id) is { } missing) return missing;
            if (to is RndProjectStatus.Completed or RndProjectStatus.Cancelled && await OpenWork(id) is { } open) return open;

            project.StatusBeforeHold = to == RndProjectStatus.OnHold ? from : null;
            (project.Status, project.StatusReason, project.LastUpdatedById) = (to, reason, userId);
            work.Log(RndAction.ProjectStatusChanged, RndSubject.Project, id, $"Moved the project from {RndDocumentRules.Words(from.ToString())} to {RndDocumentRules.Words(to.ToString())}.", reason);
            return null;
        });

    private static Error Refused(RndProject project, RndProjectStatus to)
    {
        if (to is RndProjectStatus.OnHold or RndProjectStatus.Cancelled) return null;
        if (project.Status == RndProjectStatus.OnHold)
            return to == project.StatusBeforeHold ? null
                : Error.Conflict("RndProject.Resume", $"Resume the project to {RndDocumentRules.Words((project.StatusBeforeHold ?? RndProjectStatus.Intake).ToString())} first.");
        if (to == RndProjectStatus.InDevelopment && !project.Approved)
            return Error.Conflict("RndProject.Approval", "Development starts when the project is approved.");
        return (project.Status, to) switch
        {
            (RndProjectStatus.Intake, RndProjectStatus.FeasibilityReview) or (RndProjectStatus.FeasibilityReview, RndProjectStatus.Intake)
                or (RndProjectStatus.InDevelopment, RndProjectStatus.TechnologyTransfer) or (RndProjectStatus.TechnologyTransfer, RndProjectStatus.InDevelopment)
                or (RndProjectStatus.InDevelopment or RndProjectStatus.TechnologyTransfer, RndProjectStatus.Completed) => null,
            _ => Error.Conflict("RndProject.InvalidStatus",
                $"A project cannot go from {RndDocumentRules.Words(project.Status.ToString())} to {RndDocumentRules.Words(to.ToString())}."),
        };
    }

    private async Task<Error> NotReadyForTransfer(Guid id)
    {
        var missing = new List<string>();
        Task<bool> Approved(RndDocumentKind kind) => context.RndDocuments.AnyAsync(item => item.RndProjectId == id && item.Kind == kind && item.Status == RndDocumentStatus.Approved);
        if (!await Approved(RndDocumentKind.ProductDesign)) missing.Add("an approved product design");
        if (!await context.RndFormulations.AnyAsync(item => item.RndProjectId == id && item.Status == RndFormulationStatus.Approved)) missing.Add("an approved formula");
        if (!await Approved(RndDocumentKind.Procedure)) missing.Add("an approved procedure");
        if (!await HasSuccessfulTrial(id)) missing.Add("a reviewed trial that met its objective");
        return missing.Count == 0 ? null : Error.Conflict("RndProject.NotReady", $"Before transfer the project needs {string.Join(", ", missing)}.");
    }

    private Task<bool> HasSuccessfulTrial(Guid id) => context.RndTrialBatches.AnyAsync(item => item.RndProjectId == id && item.Status == RndTrialBatchStatus.Ended
        && item.RecordReviewedAt != null && item.Outcome == RndTrialOutcome.MetObjective && !item.DevelopmentUseOnly);

    private async Task<Error> OpenWork(Guid id)
    {
        var trials = await context.RndTrialBatches.Where(item => item.RndProjectId == id && item.StartedAt != null && item.EndedAt == null).Select(item => item.BatchCode).ToListAsync();
        if (trials.Count > 0) return Error.Conflict("RndProject.TrialsOpen", $"End or abort these trials first: {string.Join(", ", trials)}.");
        var transfers = await context.RndTechnologyTransfers.Where(item => item.RndProjectId == id && item.Status == RndTechnologyTransferStatus.InProgress).Select(item => item.Code).ToListAsync();
        if (transfers.Count > 0) return Error.Conflict("RndProject.TransferOpen", $"Complete or cancel these transfers first: {string.Join(", ", transfers)}.");
        var deviations = await context.RndDeviations.Where(item => item.RndProjectId == id && item.Status != RndDeviationStatus.Closed).Select(item => item.Code).ToListAsync();
        return deviations.Count > 0 ? Error.Conflict("RndProject.DeviationsOpen", $"Close these deviations first: {string.Join(", ", deviations)}.") : null;
    }

    public Task<Result> LinkProduct(Guid id, LinkRndProjectProductRequest request, Guid userId) =>
        RndWork.Run(context, id, userId, PermissionKeys.CanLinkRndProjectProduct, async work =>
        {
            var project = work.Project;
            if (project.Status is RndProjectStatus.Completed or RndProjectStatus.Cancelled) return Error.Conflict("RndProject.Closed", "The project is closed.");
            if (project.Purpose == RndProjectPurpose.Redevelopment && project.BaselineAt is not null)
                return Error.Conflict("RndProject.Baseline", "This project redevelops the product fixed when development began. Open a new project for another product.");
            if (project.Purpose == RndProjectPurpose.NewProduct && !await HasSuccessfulTrial(id))
                return Error.Conflict("RndProject.NotProven", "The results decide whether this becomes a product. Link it after a trial has met its objective and its record has been reviewed.");
            if (await context.RndTechnologyTransfers.AnyAsync(item => item.RndProjectId == id && item.Status == RndTechnologyTransferStatus.Completed))
                return Error.Conflict("RndProject.Transferred", "A completed transfer already points to the present product.");
            var product = await context.Products.IgnoreQueryFilters().Where(item => item.Id == request.ProductId).Select(item => new { item.Name, item.Code }).SingleOrDefaultAsync();
            if (product is null) return Error.NotFound("RndProject.ProductNotFound", "Product not found.");
            if (await DeletedProductGuard.Refuse(context, request.ProductId) is { } deleted) return deleted;
            (project.ProductId, project.LastUpdatedById) = (request.ProductId, userId);
            work.Log(RndAction.ProjectChanged, RndSubject.Project, id, $"Linked the project to {product.Name} ({product.Code}).");
            return null;
        });
}
