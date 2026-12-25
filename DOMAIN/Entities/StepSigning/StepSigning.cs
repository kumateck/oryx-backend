using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.StepSigning;

/// <summary>What happens when someone who is not on shift, or not trained, signs a batch step.</summary>
public enum StepSigningMode
{
    NotChecked = 0,
    /// <summary>They give a reason, which is kept with the batch, and carry on.</summary>
    Warn = 1,
    /// <summary>They need an exception approved by someone else first.</summary>
    Stop = 2
}

/// <summary>The check on who signs batch steps. There is one row; without it nothing is checked.</summary>
public class StepSigningRules : BaseEntity
{
    public StepSigningMode Mode { get; set; }

    /// <summary>With a warning, the first day it becomes a stop. This is how a trial period ends.</summary>
    public DateTime? StopFrom { get; set; }
    public bool CheckShift { get; set; } = true;
    public bool CheckTraining { get; set; } = true;

    /// <summary>How long before and after their shift someone may still sign, for the handover.</summary>
    public int GraceMinutes { get; set; } = 30;

    public StepSigningMode ModeOn(DateTime day) =>
        Mode == StepSigningMode.Warn && StopFrom is { } from && from.Date <= day.Date ? StepSigningMode.Stop : Mode;
}

public enum StepSigningAction
{
    Start = 0,
    Complete = 1,
    FinalPacking = 2,
    TransferNote = 3,
    Other = 4,
    RawMaterialReconciliation = 5
}

public enum StepExceptionStatus
{
    /// <summary>Signed with a reason while the check only warns.</summary>
    Recorded = 0,
    Waiting = 1,
    /// <summary>The person may sign this step once, within a day.</summary>
    Approved = 2,
    Rejected = 3,
    Used = 4
}

/// <summary>Someone signing a batch step although they were off shift or not trained: why, and who allowed it.</summary>
public class StepException : BaseEntity
{
    public Guid ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
    public StepSigningAction Action { get; set; }
    public bool OffShift { get; set; }
    public bool Untrained { get; set; }
    [StringLength(2000)] public string Problems { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public StepExceptionStatus Status { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(500)] public string Comment { get; set; }
    public DateTime? UsedAt { get; set; }
}

public class StepSigningRulesDto
{
    public StepSigningMode Mode { get; set; }
    public DateTime? StopFrom { get; set; }
    public bool CheckShift { get; set; }
    public bool CheckTraining { get; set; }
    public int GraceMinutes { get; set; }
}

/// <summary>Sent with a step that needs a reason to be signed.</summary>
public class SignStepRequest
{
    public string Reason { get; set; }
}

public class RequestStepExceptionRequest
{
    public Guid ProductionActivityStepId { get; set; }
    public StepSigningAction Action { get; set; }
    public string Reason { get; set; }
}

public class StepExceptionDecisionRequest
{
    public string Comment { get; set; }
}

public class StepExceptionDto
{
    public Guid Id { get; set; }
    public Guid ProductionActivityId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string StepName { get; set; }
    public StepSigningAction Action { get; set; }
    public string Person { get; set; }
    public string Problems { get; set; }
    public string Reason { get; set; }
    public StepExceptionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string Comment { get; set; }

    /// <summary>Whether the signed-in person asked for it, so someone else must decide.</summary>
    public bool IsOwn { get; set; }
}
