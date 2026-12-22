using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.QualityRoutines;

namespace DOMAIN.Entities.Routes;

/// <summary>What the receiving product has for one ATR of a procedure being copied to it.</summary>
public enum ProcedureAtrMatchStatus
{
    /// <summary>The receiving product has exactly one ATR document for the same stage and kind of test.</summary>
    Ready = 0,
    /// <summary>The receiving product has none.</summary>
    Missing = 1,
    /// <summary>The receiving product has more than one, so QC must first decide which is current.</summary>
    Duplicate = 2,
    /// <summary>The ATR document in the procedure being copied no longer exists.</summary>
    SourceUnavailable = 3,
}

public class ProcedureAtrMatchDto
{
    /// <summary>The analytical raw data selected in the procedure being copied.</summary>
    public Guid SourceArdId { get; set; }
    public ProcedureAtrMatchStatus Status { get; set; }
    public TestStage? Stage { get; set; }
    public AnalysisType? AnalysisType { get; set; }
    /// <summary>The receiving product's own analytical raw data; only when the status is Ready.</summary>
    public Guid? ArdId { get; set; }
    public string StpNumber { get; set; }
}

public class RequestProcedureAtrRequest
{
    /// <summary>The analytical raw data selected in the procedure being copied, for which the receiving product has no match.</summary>
    public List<Guid> SourceArdIds { get; set; } = [];
}
