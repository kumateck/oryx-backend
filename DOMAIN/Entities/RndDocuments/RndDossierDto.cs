using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;

namespace DOMAIN.Entities.RndDocuments;

/// <summary>
/// The development record of one project, gathered from what was recorded and laid out for CTD section 3.2.P.2. Nothing in
/// it is typed in here: the written sections come from the development report.
/// </summary>
public class RndDossierDto
{
    public Guid RndProjectId { get; set; }
    public string ProjectCode { get; set; }
    public string ProjectTitle { get; set; }
    public string Objective { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public RndProjectPurpose Purpose { get; set; }
    public RndProjectStatus Status { get; set; }
    public DateTime CompiledAt { get; set; }
    /// <summary>What the record still lacks.</summary>
    public List<string> Missing { get; set; } = [];
    /// <summary>The product before a redevelopment.</summary>
    public RndProjectBaseline Baseline { get; set; }
    public RndDocumentSummaryDto DesignDocument { get; set; }
    public RndProductDesignContent Design { get; set; }
    public RndDocumentSummaryDto ReportDocument { get; set; }
    public RndDevelopmentReportContent Report { get; set; }
    public List<RndDossierFormulaDto> Formulas { get; set; } = [];
    public List<RndDocumentSummaryDto> Procedures { get; set; } = [];
    public List<RndDossierTrialDto> Trials { get; set; } = [];
    /// <summary>The lowest and highest value of each process parameter across every trial.</summary>
    public List<RndDossierRangeDto> ParameterRanges { get; set; } = [];
    public List<RndDossierMethodDto> Methods { get; set; } = [];
    public List<RndDossierStudyDto> Studies { get; set; } = [];
    public List<RndTechnologyTransferSummaryDto> Transfers { get; set; } = [];
    public List<RndDeviationDto> Deviations { get; set; } = [];
}

public class RndDossierFormulaDto
{
    public Guid Id { get; set; }
    public int Version { get; set; }
    public RndFormulationStatus Status { get; set; }
    public string ChangeReason { get; set; }
    public List<RndTrialFormulaLineDto> Lines { get; set; } = [];
}

public class RndDossierTrialDto : RndTrialSummaryDto
{
    public int FormulaVersion { get; set; }
    public string Procedure { get; set; }
    public decimal BatchSize { get; set; }
    public string BatchSizeUnit { get; set; }
    public decimal? YieldPercent { get; set; }
    public string Conclusion { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public List<RndDossierResultDto> Results { get; set; } = [];
}

public class RndDossierResultDto
{
    public string TestRequestCode { get; set; }
    public string ArNumber { get; set; }
    public string Stage { get; set; }
    public RndTestRequestStatus Decision { get; set; }
    public string Test { get; set; }
    public string Requirement { get; set; }
    public string Result { get; set; }
    public bool? Passed { get; set; }
}

public class RndDossierRangeDto
{
    public string Stage { get; set; }
    public string Parameter { get; set; }
    public string Unit { get; set; }
    public decimal Lowest { get; set; }
    public decimal Highest { get; set; }
    public int Batches { get; set; }
}

public class RndDossierMethodDto
{
    public string Name { get; set; }
    public string Purpose { get; set; }
    public string Technique { get; set; }
    public RndAnalyticalMethodStatus Status { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public string ValidatedBy { get; set; }
}

public class RndDossierStudyDto : RndStabilityStudySummaryDto
{
    public string Conclusion { get; set; }
    public decimal? ConcludedShelfLifeMonths { get; set; }
    public List<RndStabilitySeriesDto> Series { get; set; } = [];
}
