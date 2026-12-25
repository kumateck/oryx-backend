using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.Products.Production;

public enum RawMaterialReconciliationStatus
{
    /// <summary>Signed by the receiver; the supervisor has not signed yet.</summary>
    AwaitingSupervisor = 0,
    Confirmed = 1,
    /// <summary>The supervisor returned it. It is kept, and a new one is recorded.</summary>
    SentBack = 2
}

/// <summary>
/// The "Reconciliation of Material" section of the BMR, for one raw material of the batch: whoever receives it counts
/// and checks it, then a supervisor signs. A step is reconciled when every raw material of the batch is.
/// </summary>
public sealed class RawMaterialReconciliation
{
    public Guid Id { get; set; }
    public Guid ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }

    /// <summary>What was issued to the batch when it was recorded, so later corrections do not change the record.</summary>
    public decimal Quantity { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    public int NumberOfContainers { get; set; }

    /// <summary>Null when the batch record has no weight check, as for most liquids.</summary>
    public bool? WeightCheckOk { get; set; }
    public bool LabelCheckOk { get; set; }
    public bool DocumentationCheckOk { get; set; }

    /// <summary>The stage's name when it was recorded, so repairing the procedure later does not change the record.</summary>
    [StringLength(255)] public string TransferredTo { get; set; }
    [StringLength(1000)] public string Remarks { get; set; }
    public Guid ReceivedById { get; set; }
    public User ReceivedBy { get; set; }
    public DateTime ReceivedAt { get; set; }
    [ConcurrencyCheck] public RawMaterialReconciliationStatus Status { get; set; }
    public Guid? SupervisorId { get; set; }
    public User Supervisor { get; set; }
    public DateTime? SupervisedAt { get; set; }
    [StringLength(1000)] public string SentBackReason { get; set; }

    public bool ChecksPassed => WeightCheckOk != false && LabelCheckOk && DocumentationCheckOk;
}

/// <summary>The raw materials received together, signed once. Materials left out can be recorded later.</summary>
public sealed class RecordRawMaterialReconciliationRequest
{
    public List<RawMaterialReconciliationLine> Materials { get; set; } = [];
    /// <summary>The step of the same run that receives the materials: this one or a later one.</summary>
    public Guid TransferToStepId { get; set; }
    /// <summary>Only when the step check asked for a reason to sign.</summary>
    public string SigningReason { get; set; }
}

public sealed class RawMaterialReconciliationLine
{
    public Guid MaterialId { get; set; }
    public int NumberOfContainers { get; set; }
    /// <summary>Leave empty when the batch record has no weight check.</summary>
    public bool? WeightCheckOk { get; set; }
    // Nullable so a missing answer is refused instead of being read as "No".
    public bool? LabelCheckOk { get; set; }
    public bool? DocumentationCheckOk { get; set; }
    public string Remarks { get; set; }
}

public sealed class ConfirmRawMaterialReconciliationRequest
{
    public List<Guid> Ids { get; set; } = [];
    /// <summary>Only when the step check asked for a reason to sign.</summary>
    public string SigningReason { get; set; }
}

public sealed class SendBackRawMaterialReconciliationRequest
{
    public string Reason { get; set; }
}

/// <summary>A raw material of the batch that this step must reconcile.</summary>
public sealed class RawMaterialToReconcileDto
{
    public CollectionItemDto Material { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    /// <summary>False until the store has issued it; it cannot be reconciled before that.</summary>
    public bool Issued { get; set; }
}

public sealed class RawMaterialReconciliationDto
{
    public Guid Id { get; set; }
    public CollectionItemDto Material { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    public int NumberOfContainers { get; set; }
    public bool? WeightCheckOk { get; set; }
    public bool LabelCheckOk { get; set; }
    public bool DocumentationCheckOk { get; set; }
    public string TransferredTo { get; set; }
    public string Remarks { get; set; }
    public RawMaterialReconciliationStatus Status { get; set; }
    public CollectionItemDto ReceivedBy { get; set; }
    public DateTime ReceivedAt { get; set; }
    public CollectionItemDto Supervisor { get; set; }
    public DateTime? SupervisedAt { get; set; }
    public string SentBackReason { get; set; }
}
