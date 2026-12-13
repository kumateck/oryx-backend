using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;

namespace DOMAIN.Entities.RndMaterials;

/// <summary>One stock lot set aside for, issued to, weighed for and accounted for on one trial.</summary>
public class RndMaterialLot : BaseEntity
{
    public Guid RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    /// <summary>The stock requisition the store answers. A requisition has one lot for each shelf it draws on.</summary>
    public Guid RequisitionId { get; set; }
    public Requisition Requisition { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    /// <summary>Which store answers for it. Kept here so the record does not depend on the material list later.</summary>
    public MaterialKind Kind { get; set; }
    public Guid MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    public Guid SourceShelfId { get; set; }
    public ShelfMaterialBatch SourceShelf { get; set; }
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; }
    public Guid UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
    [StringLength(1000)] public string MaterialName { get; set; }
    [StringLength(100)] public string MaterialCode { get; set; }
    [StringLength(10000)] public string LotNumber { get; set; }
    [StringLength(100)] public string Unit { get; set; }
    /// <summary>The lot's expiry or retest date when it was issued.</summary>
    public DateTime? UsableUntil { get; set; }
    public decimal Quantity { get; set; }
    public RndMaterialLotStatus Status { get; set; }
    public Guid RequestedById { get; set; }
    public User RequestedBy { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public Guid? IssuedById { get; set; }
    public User IssuedBy { get; set; }
    [StringLength(2000)] public string RefusalReason { get; set; }
    public decimal? ReturnedQuantity { get; set; }
    public decimal? DestroyedQuantity { get; set; }
    /// <summary>Issued, less weighed, returned and destroyed. Zero when everything is accounted for.</summary>
    public decimal? Variance { get; set; }
    [StringLength(2000)] public string ReconciliationNote { get; set; }
    public DateTime? ReconciledAt { get; set; }
    public Guid? ReconciledById { get; set; }
    public User ReconciledBy { get; set; }
    public List<RndWeighing> Weighings { get; set; } = [];
}

public enum RndMaterialLotStatus { Requested = 0, Issued = 1, Refused = 2, Cancelled = 3, Reconciled = 4 }

/// <summary>One weighing. Rows are only ever added; a wrong weight is corrected by a new row that names it.</summary>
public class RndWeighing
{
    public Guid Id { get; set; }
    public Guid RndMaterialLotId { get; set; }
    public RndMaterialLot RndMaterialLot { get; set; }
    public decimal Gross { get; set; }
    public decimal Tare { get; set; }
    public decimal Net { get; set; }
    [StringLength(255)] public string Balance { get; set; }
    public DateTime? CalibrationValidUntil { get; set; }
    public Guid? CorrectsId { get; set; }
    public RndWeighing Corrects { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
    public Guid WeighedById { get; set; }
    public User WeighedBy { get; set; }
    [StringLength(500)] public string WeighedByName { get; set; }
    public DateTime WeighedAt { get; set; }
    public RndWeighingCheck Check { get; set; }
}

/// <summary>The second person's signed check of one weighing.</summary>
public class RndWeighingCheck
{
    public Guid Id { get; set; }
    public Guid RndWeighingId { get; set; }
    public RndWeighing RndWeighing { get; set; }
    public Guid CheckedById { get; set; }
    public User CheckedBy { get; set; }
    [StringLength(500)] public string CheckedByName { get; set; }
    public DateTime CheckedAt { get; set; }
}

/// <summary>What a trial needs of one material and what its department's store has free, in the store's unit.</summary>
public class RndTrialStockDto
{
    public Guid MaterialId { get; set; }
    public string MaterialCode { get; set; }
    public string MaterialName { get; set; }
    public MaterialKind Kind { get; set; }
    /// <summary>Empty when the store has none of it.</summary>
    public Guid? UoMId { get; set; }
    public string Unit { get; set; }
    public bool InFormula { get; set; }
    /// <summary>For the whole batch. Empty when it cannot be worked out in the store's unit.</summary>
    public decimal? Needed { get; set; }
    /// <summary>Already asked for or issued on this trial.</summary>
    public decimal Asked { get; set; }
    public decimal Available { get; set; }
}

public class RndMaterialLotDto
{
    public Guid Id { get; set; }
    public Guid RndTrialBatchId { get; set; }
    public string BatchCode { get; set; }
    public Guid RequisitionId { get; set; }
    public string RequisitionCode { get; set; }
    /// <summary>The store can issue it.</summary>
    public bool RequisitionApproved { get; set; }
    public Guid MaterialId { get; set; }
    public MaterialKind Kind { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public string LotNumber { get; set; }
    public string WarehouseName { get; set; }
    public string Unit { get; set; }
    public DateTime? UsableUntil { get; set; }
    public decimal Quantity { get; set; }
    public RndMaterialLotStatus Status { get; set; }
    public RndPersonDto RequestedBy { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public RndPersonDto IssuedBy { get; set; }
    public string RefusalReason { get; set; }
    /// <summary>The total of the weights in force.</summary>
    public decimal Weighed { get; set; }
    public decimal? ReturnedQuantity { get; set; }
    public decimal? DestroyedQuantity { get; set; }
    public decimal? Variance { get; set; }
    public string ReconciliationNote { get; set; }
    public DateTime? ReconciledAt { get; set; }
    public RndPersonDto ReconciledBy { get; set; }
    public List<RndWeighingDto> Weighings { get; set; } = [];
}

public class RndWeighingDto
{
    public Guid Id { get; set; }
    public decimal Gross { get; set; }
    public decimal Tare { get; set; }
    public decimal Net { get; set; }
    public string Balance { get; set; }
    public DateTime? CalibrationValidUntil { get; set; }
    public Guid? CorrectsId { get; set; }
    public string CorrectionReason { get; set; }
    /// <summary>A later entry replaced this one.</summary>
    public bool IsCorrected { get; set; }
    public string WeighedByName { get; set; }
    public DateTime WeighedAt { get; set; }
    public string CheckedByName { get; set; }
    public DateTime? CheckedAt { get; set; }
}

public class RequestRndMaterial
{
    public Guid MaterialId { get; set; }
    public Guid UoMId { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>Raw and packaging materials may be asked for together. Each kind becomes its own stock requisition.</summary>
public class RequestRndMaterialsRequest
{
    [Required] public List<RequestRndMaterial> Items { get; set; } = [];
}

public class WeighRndMaterialRequest
{
    public decimal Gross { get; set; }
    public decimal Tare { get; set; }
    /// <summary>Needed for a raw material. Packaging is counted, so it has no balance, calibration or tare.</summary>
    [StringLength(255)] public string Balance { get; set; }
    public DateTime? CalibrationValidUntil { get; set; }
    public Guid? CorrectsId { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
}

public class ReconcileRndMaterialRequest
{
    public decimal ReturnedQuantity { get; set; }
    public decimal DestroyedQuantity { get; set; }
    [StringLength(2000)] public string Note { get; set; }
}
