using APP.IRepository;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed class RndDossierService(ApplicationDbContext context) : IRndDossierService
{
    public async Task<Result<RndDossierDto>> Compile(Guid projectId)
    {
        var project = await context.RndProjects.AsNoTracking().IgnoreQueryFilters().Include(item => item.Product).SingleOrDefaultAsync(item => item.Id == projectId && item.DeletedAt == null);
        if (project is null) return RndErrors.NotFound;
        var documents = await RndDocumentService.Summaries(context).Where(item => item.RndProjectId == projectId && item.Status != RndDocumentStatus.Withdrawn).ToListAsync();
        var design = Latest(documents, RndDocumentKind.ProductDesign);
        var report = Latest(documents, RndDocumentKind.DevelopmentReport);
        var dto = new RndDossierDto
        {
            RndProjectId = projectId, ProjectCode = project.Code, ProjectTitle = project.Title, Objective = project.Objective, ProductName = project.Product?.Name, ProductCode = project.Product?.Code,
            Purpose = project.Purpose, Status = project.Status, CompiledAt = DateTime.UtcNow, Baseline = RndJson.Read<RndProjectBaseline>(project.BaselineJson),
            DesignDocument = design is null ? null : RndDocumentService.Summary(design), Design = RndJson.Read<RndDocumentContent>(design?.ContentJson)?.ProductDesign,
            ReportDocument = report is null ? null : RndDocumentService.Summary(report), Report = RndJson.Read<RndDocumentContent>(report?.ContentJson)?.DevelopmentReport,
            Procedures = documents.Where(item => item.Kind == RndDocumentKind.Procedure).OrderBy(item => item.Code).ThenBy(item => item.Version).Select(RndDocumentService.Summary).ToList(),
            Formulas = await Formulas(projectId), Methods = await Methods(projectId), Studies = await Studies(projectId),
            Transfers = (await RndTransferService.Rows(context).Where(item => item.RndProjectId == projectId).OrderBy(item => item.CreatedAt).ToListAsync())
                .Select(item => RndTransferService.Fill(new RndTechnologyTransferSummaryDto(), item)).ToList(),
            Deviations = (await RndDeviationService.Rows(context).Where(item => item.RndProjectId == projectId).OrderBy(item => item.RaisedAt).ToListAsync()).Select(RndDeviationService.Read).ToList(),
        };
        // The stored copy of an earlier record must not be nested inside this one.
        if (dto.Report is not null) dto.Report.RecordJson = null;
        await AddTrials(dto);
        dto.Missing = Missing(dto);
        return dto;
    }

    /// <summary>The approved version, or the newest one while nothing is approved.</summary>
    private static RndDocument Latest(List<RndDocument> documents, RndDocumentKind kind) => documents.Where(item => item.Kind == kind)
        .OrderByDescending(item => item.Status == RndDocumentStatus.Approved).ThenByDescending(item => item.Version).FirstOrDefault();

    private async Task<List<RndDossierFormulaDto>> Formulas(Guid projectId) => await context.RndFormulations.AsNoTracking().IgnoreQueryFilters().Where(item => item.RndProjectId == projectId && item.DeletedAt == null)
        .OrderBy(item => item.Version).Select(item => new RndDossierFormulaDto
        {
            Id = item.Id, Version = item.Version, Status = item.Status, ChangeReason = item.ChangeReason,
            Lines = item.Items.Where(line => line.DeletedAt == null).OrderBy(line => line.Order).Select(line => new RndTrialFormulaLineDto
            {
                Id = line.Id, Order = line.Order, MaterialId = line.MaterialId, MaterialCode = line.Material.Code, MaterialName = line.Material.Name, MaterialType = line.MaterialType.Name,
                Grade = line.Grade, BaseQuantity = line.BaseQuantity, Unit = line.BaseUoM.Symbol, Percentage = line.Percentage,
                Function = line.Function, OveragePercent = line.OveragePercent, OverageReason = line.OverageReason,
            }).ToList(),
        }).ToListAsync();

    private async Task<List<RndDossierMethodDto>> Methods(Guid projectId) => (await context.RndAnalyticalMethods.AsNoTracking().IgnoreQueryFilters().Include(item => item.ValidatedBy)
        .Where(item => item.RndProjectId == projectId && item.DeletedAt == null).OrderBy(item => item.MethodName).ToListAsync()).Select(item => new RndDossierMethodDto
        {
            Name = item.MethodName, Purpose = item.Purpose, Technique = item.Technique, Status = item.Status, ValidatedAt = item.ValidatedAt, ValidatedBy = item.ValidatedBy is { } person ? RndPeople.Name(person) : null,
        }).ToList();

    private async Task<List<RndDossierStudyDto>> Studies(Guid projectId) => (await RndStabilityService.Studies(context).Where(item => item.RndProjectId == projectId).OrderBy(item => item.StartDate).ToListAsync())
        .Select(item =>
        {
            var protocol = RndStabilityService.Protocol(item);
            var dto = RndStabilityService.Fill(new RndDossierStudyDto(), item, protocol);
            (dto.Conclusion, dto.ConcludedShelfLifeMonths, dto.Series) = (item.Conclusion, item.ConcludedShelfLifeMonths, RndStabilityMath.Series(protocol, item.PullPoints));
            return dto;
        }).ToList();

    private async Task AddTrials(RndDossierDto dto)
    {
        var trials = await context.RndTrialBatches.AsNoTracking().IgnoreQueryFilters().AsSplitQuery().Include(item => item.Procedure).Include(item => item.RndFormulation).Include(item => item.BatchSizeUoM)
            .Include(item => item.Stages).ThenInclude(item => item.Entries)
            .Where(item => item.RndProjectId == dto.RndProjectId && item.StartedAt != null).OrderBy(item => item.StartedAt).ToListAsync();
        var tests = (await context.RndTestRequests.AsNoTracking().IgnoreQueryFilters().AsSplitQuery().Include(item => item.RndTrialStage).Include(item => item.Tests).ThenInclude(item => item.Results)
            .Where(item => item.RndTrialBatch.RndProjectId == dto.RndProjectId && item.RndStabilityStudyId == null && item.Status >= RndTestRequestStatus.Released && item.Status != RndTestRequestStatus.Cancelled)
            .OrderBy(item => item.Code).ToListAsync()).ToLookup(item => item.RndTrialBatchId);

        dto.Trials = trials.Select(item => new RndDossierTrialDto
        {
            Id = item.Id, BatchCode = item.BatchCode, ScaleType = item.ScaleType, Purpose = item.Purpose, Status = item.Status, Outcome = item.Outcome, DevelopmentUseOnly = item.DevelopmentUseOnly,
            RecordReviewedAt = item.RecordReviewedAt, FormulaVersion = item.FormulaVersion ?? item.RndFormulation.Version, Procedure = item.Procedure is { } procedure ? $"{procedure.Code} version {procedure.Version}" : null,
            BatchSize = item.BatchSize, BatchSizeUnit = item.BatchSizeUoM?.Symbol, YieldPercent = item.ActualYield.HasValue && item.BatchSize > 0 ? item.ActualYield / item.BatchSize * 100 : null,
            Conclusion = item.Conclusion ?? item.AbortReason, StartedAt = item.StartedAt, EndedAt = item.EndedAt,
            Results = tests[item.Id].SelectMany(request => request.Tests.OrderBy(test => test.Number).Select(test => Result(request, test))).ToList(),
        }).ToList();

        dto.ParameterRanges = trials.SelectMany(trial => trial.Stages.Where(stage => stage.DeletedAt == null).SelectMany(stage => RndStageRules.Current(stage.Entries)
                .Where(entry => entry.Kind is RndStageEntryKind.Parameter or RndStageEntryKind.Calculation && entry.Value.HasValue)
                .Select(entry => (Trial: trial.Id, Stage: stage.Name, entry.Name, entry.Unit, Value: entry.Value.Value))))
            .GroupBy(item => (item.Stage, item.Name, item.Unit)).Select(group => new RndDossierRangeDto
            {
                Stage = group.Key.Stage, Parameter = group.Key.Name, Unit = group.Key.Unit, Lowest = group.Min(item => item.Value), Highest = group.Max(item => item.Value),
                Batches = group.Select(item => item.Trial).Distinct().Count(),
            }).OrderBy(item => item.Stage).ThenBy(item => item.Parameter).ToList();
    }

    private static RndDossierResultDto Result(RndTestRequest request, RndTestRequestTest test)
    {
        var result = RndTestRequestService.Current(test);
        return new RndDossierResultDto
        {
            TestRequestCode = request.Code, ArNumber = request.ArNumber, Stage = request.RndTrialStage?.Name, Decision = request.Status, Test = test.Name, Passed = result?.Passed,
            Requirement = test.LimitType switch
            {
                RndTestLimitType.ReportOnly => "For information",
                RndTestLimitType.Description => test.Requirement,
                _ => RndStageRules.Limits(test.LowerLimit, test.UpperLimit, test.Unit),
            },
            Result = result?.Value is { } value ? $"{RndStageRules.Number(value)} {test.Unit}".Trim() : result?.Observation,
        };
    }

    private static List<string> Missing(RndDossierDto dto)
    {
        var missing = new List<string>();
        void Need(bool present, string what) { if (!present) missing.Add(what); }
        Need(dto.DesignDocument?.Status == RndDocumentStatus.Approved, "An approved product design");
        Need(dto.Formulas.Any(item => item.Status == RndFormulationStatus.Approved), "An approved formula");
        Need(dto.Procedures.Any(item => item.Status == RndDocumentStatus.Approved), "An approved procedure");
        Need(dto.Trials.Any(item => item is { Outcome: RndTrialOutcome.MetObjective, DevelopmentUseOnly: false, RecordReviewedAt: not null }), "A reviewed trial that met its objective");
        Need(dto.Trials.Any(item => item.ScaleType != RndTrialBatchScaleType.LabScale && item.RecordReviewedAt is not null), "A reviewed batch at pilot scale or larger");
        Need(dto.Methods.Any(item => item.ValidatedAt is not null), "A validated analytical method");
        Need(dto.Studies.Count > 0, "A stability study");
        Need(dto.Transfers.Any(item => item.Status == RndTechnologyTransferStatus.Completed), "A completed technology transfer");
        Need(dto.ReportDocument?.Status == RndDocumentStatus.Approved, "An approved development report");
        missing.AddRange(dto.Trials.Where(item => item is { EndedAt: not null, RecordReviewedAt: null }).Select(item => $"The record review of trial {item.BatchCode}"));
        missing.AddRange(dto.Deviations.Where(item => item.Status != RndDeviationStatus.Closed).Select(item => $"The closure of deviation {item.Code}"));
        return missing;
    }
}
