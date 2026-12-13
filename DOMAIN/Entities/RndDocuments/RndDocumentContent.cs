using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.RndTestRequests;

namespace DOMAIN.Entities.RndDocuments;

/// <summary>The content of a document. Exactly one part is filled: the one named after the document's kind.</summary>
public class RndDocumentContent
{
    public RndProductDesignContent ProductDesign { get; set; }
    public RndProcedureContent Procedure { get; set; }
    public RndStabilityProtocolContent StabilityProtocol { get; set; }
    public RndTransferProtocolContent TransferProtocol { get; set; }
    public RndTransferReportContent TransferReport { get; set; }
    public RndDevelopmentReportContent DevelopmentReport { get; set; }
}

// ---- Product design: ICH Q8(R2) annex 2.1 to 2.5 ----

public class RndProductDesignContent
{
    public List<RndProfileItem> Profile { get; set; } = [];
    public List<RndQualityAttribute> Attributes { get; set; } = [];
    public List<RndRisk> Risks { get; set; } = [];
    public List<RndControl> Controls { get; set; } = [];
}

/// <summary>One line of the quality target product profile.</summary>
public class RndProfileItem
{
    public RndProfileElement Element { get; set; }
    [StringLength(2000)] public string Target { get; set; }
    [StringLength(2000)] public string Justification { get; set; }
}

public enum RndProfileElement
{
    IntendedUse = 0, RouteOfAdministration = 1, DosageForm = 2, Strength = 3, ContainerClosure = 4, DrugRelease = 5, QualityCriteria = 6, ShelfLifeAndStorage = 7, Other = 8,
}

public class RndQualityAttribute
{
    /// <summary>Short name other parts of the document use to point here, such as <c>CQA1</c>.</summary>
    [StringLength(50)] public string Key { get; set; }
    [StringLength(255)] public string Name { get; set; }
    [StringLength(1000)] public string Target { get; set; }
    public bool IsCritical { get; set; }
    [StringLength(2000)] public string Justification { get; set; }
}

public class RndRisk
{
    [StringLength(50)] public string Key { get; set; }
    public RndRiskSource Source { get; set; }
    public Guid? MaterialId { get; set; }
    /// <summary>The material attribute, process parameter or other cause.</summary>
    [StringLength(500)] public string Cause { get; set; }
    [StringLength(255)] public string ProcessStep { get; set; }
    /// <summary>The quality attributes it can harm.</summary>
    public List<string> AttributeKeys { get; set; } = [];
    [StringLength(2000)] public string Effect { get; set; }
    /// <summary>1 (lowest) to 5 (highest).</summary>
    public int Severity { get; set; }
    public int Probability { get; set; }
    /// <summary>1 when the fault is certain to be found, 5 when it would be missed.</summary>
    public int Detectability { get; set; }
    [StringLength(2000)] public string Mitigation { get; set; }
    /// <summary>Scores after the mitigation. Empty until it is in place.</summary>
    public int? ResidualProbability { get; set; }
    public int? ResidualDetectability { get; set; }
}

public enum RndRiskSource { Material = 0, ProcessParameter = 1, Equipment = 2, Environment = 3, Packaging = 4, Method = 5 }

public class RndControl
{
    public RndControlType Type { get; set; }
    [StringLength(500)] public string Name { get; set; }
    [StringLength(1000)] public string Limit { get; set; }
    [StringLength(1000)] public string Method { get; set; }
    public List<string> AttributeKeys { get; set; } = [];
    [StringLength(2000)] public string Justification { get; set; }
}

public enum RndControlType { MaterialAttribute = 0, InProcessControl = 1, CriticalProcessParameter = 2, FinishedProduct = 3, Packaging = 4, Stability = 5, Other = 6 }

// ---- Procedure ----

public class RndProcedureContent
{
    [StringLength(4000)] public string Scope { get; set; }
    [StringLength(4000)] public string Safety { get; set; }
    /// <summary>The batch size the instructions were written for.</summary>
    public decimal? BatchSize { get; set; }
    [StringLength(50)] public string BatchSizeUnit { get; set; }
    public List<RndProcedureStage> Stages { get; set; } = [];
}

public enum RndStageScope { Manufacturing = 0, Packaging = 1, Development = 2 }

/// <summary>One stage of a procedure. A copy is fixed on each trial stage made from it.</summary>
public class RndProcedureStage
{
    [StringLength(255)] public string Name { get; set; }
    public RndStageScope Scope { get; set; }
    [StringLength(255)] public string Area { get; set; }
    [StringLength(4000)] public string Instructions { get; set; }
    public bool NeedsLineClearance { get; set; }
    /// <summary>A second person checks the stage record and signs before it can be completed.</summary>
    public bool NeedsSecondCheck { get; set; }
    /// <summary>QC must release a sample before the stage can be completed.</summary>
    public bool NeedsRelease { get; set; }
    /// <summary>The longest wait allowed since the stage before it finished.</summary>
    public decimal? MaxWaitHours { get; set; }
    [StringLength(2000)] public string SamplingInstructions { get; set; }
    public List<RndStageEquipment> Equipment { get; set; } = [];
    public List<RndStageParameter> Parameters { get; set; } = [];
    public List<RndStageCalculation> Calculations { get; set; } = [];
    public RndStageYield Yield { get; set; }
    /// <summary>Filled into the test request when a sample is sent from this stage.</summary>
    public List<CreateRndTestRequestTest> Tests { get; set; } = [];
}

public class RndStageEquipment
{
    [StringLength(50)] public string Key { get; set; }
    [StringLength(255)] public string Name { get; set; }
    /// <summary>It measures something, so its calibration must be in date.</summary>
    public bool NeedsCalibration { get; set; }
}

public class RndStageParameter
{
    /// <summary>Letters, digits and underscores. Used in calculations.</summary>
    [StringLength(50)] public string Key { get; set; }
    [StringLength(255)] public string Name { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    public decimal? Lower { get; set; }
    public decimal? Target { get; set; }
    public decimal? Upper { get; set; }
    public bool IsCritical { get; set; }
    /// <summary>Recorded in words, not as a number.</summary>
    public bool IsText { get; set; }
}

/// <summary>Worked out by the server from the stage's parameters and yield when the stage is completed.</summary>
public class RndStageCalculation
{
    [StringLength(50)] public string Key { get; set; }
    [StringLength(255)] public string Name { get; set; }
    /// <summary>Plain arithmetic, such as <c>(gross - tare) / target * 100</c>.</summary>
    [StringLength(1000)] public string Expression { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    public decimal? Lower { get; set; }
    public decimal? Upper { get; set; }
}

/// <summary>Expected output. The limits are percentages of <see cref="Theoretical"/>.</summary>
public class RndStageYield
{
    public decimal Theoretical { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    public decimal LowerPercent { get; set; }
    public decimal UpperPercent { get; set; }
}

// ---- Stability protocol: ICH Q1, WHO TRS 1044 annex 6 ----

public class RndStabilityProtocolContent
{
    public RndStabilityPurpose Purpose { get; set; }
    [StringLength(4000)] public string Objective { get; set; }
    [StringLength(2000)] public string ContainerClosure { get; set; }
    /// <summary>The batch size planned for production, to judge whether a trial is large enough.</summary>
    public decimal? ProductionBatchSize { get; set; }
    public decimal? ProposedShelfLifeMonths { get; set; }
    [StringLength(1000)] public string StorageStatement { get; set; }
    public List<RndStabilityConditionPlan> Conditions { get; set; } = [];
    public List<RndStabilityTestPlan> Tests { get; set; } = [];
    [StringLength(4000)] public string Justification { get; set; }
}

public enum RndStabilityPurpose { Development = 0, Registration = 1, Commitment = 2 }
public enum RndStabilityConditionType { LongTerm = 0, Intermediate = 1, Accelerated = 2, Stress = 3, InUse = 4, Photostability = 5 }

public class RndStabilityConditionPlan
{
    [StringLength(50)] public string Key { get; set; }
    public RndStabilityConditionType Type { get; set; }
    public decimal Temperature { get; set; }
    /// <summary>Relative humidity in percent. Empty where it is not controlled.</summary>
    public decimal? Humidity { get; set; }
    /// <summary>Months from the start. 0 is the first result everything is compared with.</summary>
    public List<int> Months { get; set; } = [];
    /// <summary>Days either side of the due date that still count as on time.</summary>
    public int WindowDays { get; set; } = 7;
}

public class RndStabilityTestPlan
{
    [StringLength(50)] public string Key { get; set; }
    public CreateRndTestRequestTest Test { get; set; }
    /// <summary>A change from the first result of this many percent is significant. 5 for an assay.</summary>
    public decimal? SignificantChangePercent { get; set; }
}

// ---- Technology transfer: WHO TRS 1044 annex 4 ----

public class RndTransferProtocolContent
{
    [StringLength(4000)] public string Objective { get; set; }
    [StringLength(4000)] public string Scope { get; set; }
    [StringLength(255)] public string SendingUnit { get; set; }
    [StringLength(255)] public string ReceivingUnit { get; set; }
    public List<RndTransferGap> Gaps { get; set; } = [];
    public List<RndTransferComparison> Comparisons { get; set; } = [];
    public List<RndTransferResponsibility> Responsibilities { get; set; } = [];
    public List<RndTransferCriterion> Criteria { get; set; } = [];
    /// <summary>How many trials must show that the receiving unit can make the product.</summary>
    public int BatchesRequired { get; set; } = 1;
    [StringLength(4000)] public string AnalyticalTransfer { get; set; }
    [StringLength(4000)] public string Training { get; set; }
}

public enum RndTransferArea { Organisation = 0, Premises = 1, Equipment = 2, Process = 3, Analytical = 4, Materials = 5, Cleaning = 6, Documentation = 7, Training = 8, Safety = 9 }
public enum RndUnitRole { ResearchAndDevelopment = 0, Production = 1, QualityAssurance = 2, QualityControl = 3, Engineering = 4, Stores = 5 }
public enum RndRiskLevel { Low = 0, Medium = 1, High = 2 }

public class RndTransferGap
{
    public RndTransferArea Area { get; set; }
    [StringLength(2000)] public string Finding { get; set; }
    public RndRiskLevel Risk { get; set; }
    [StringLength(2000)] public string Action { get; set; }
    public RndUnitRole Owner { get; set; }
    /// <summary>The evidence that the action is done. Every high risk needs it before approval.</summary>
    [StringLength(2000)] public string Evidence { get; set; }
}

public class RndTransferComparison
{
    [StringLength(500)] public string Item { get; set; }
    [StringLength(1000)] public string Sending { get; set; }
    [StringLength(1000)] public string Receiving { get; set; }
    public bool IsEquivalent { get; set; }
    [StringLength(2000)] public string Justification { get; set; }
}

public class RndTransferResponsibility
{
    public RndUnitRole Unit { get; set; }
    [StringLength(2000)] public string Responsibility { get; set; }
}

public class RndTransferCriterion
{
    [StringLength(50)] public string Key { get; set; }
    [StringLength(500)] public string Name { get; set; }
    [StringLength(2000)] public string Requirement { get; set; }
}

public class RndTransferReportContent
{
    [StringLength(8000)] public string Summary { get; set; }
    /// <summary>One answer for every criterion in the approved protocol.</summary>
    public List<RndTransferCriterionResult> Results { get; set; } = [];
    [StringLength(4000)] public string DeviationSummary { get; set; }
    public bool IsComplete { get; set; }
    [StringLength(4000)] public string Conclusion { get; set; }
}

public class RndTransferCriterionResult
{
    [StringLength(50)] public string Key { get; set; }
    [StringLength(2000)] public string Result { get; set; }
    public bool Met { get; set; }
    [StringLength(2000)] public string Evidence { get; set; }
}

// ---- Development report: CTD 3.2.P.2 ----

public class RndDevelopmentReportContent
{
    [StringLength(20000)] public string ActiveIngredient { get; set; }
    [StringLength(20000)] public string Excipients { get; set; }
    [StringLength(20000)] public string FormulationDevelopment { get; set; }
    [StringLength(20000)] public string Overages { get; set; }
    [StringLength(20000)] public string PhysicochemicalAndBiological { get; set; }
    [StringLength(20000)] public string ProcessDevelopment { get; set; }
    [StringLength(20000)] public string ContainerClosure { get; set; }
    [StringLength(20000)] public string Microbiological { get; set; }
    [StringLength(20000)] public string Compatibility { get; set; }
    /// <summary>The compiled development record as it stood at submission. Written by the server.</summary>
    public string RecordJson { get; set; }
}
