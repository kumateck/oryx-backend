using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Warehouses;

namespace DOMAIN.Entities.Materials.Batch;

public enum MaterialDisposalStatus { Pending, Approved, Rejected, Disposed }

public sealed class MaterialDisposal
{
    public Guid Id { get; set; }
    public Guid ShelfMaterialBatchId { get; set; }
    public ShelfMaterialBatch ShelfMaterialBatch { get; set; }
    public Guid MaterialBatchId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid DepartmentId { get; set; }
    public MaterialKind Kind { get; set; }
    public MaterialDisposalStatus Status { get; set; }
    [MaxLength(255)] public string MaterialName { get; set; }
    [MaxLength(255)] public string MaterialCode { get; set; }
    public string BatchNumber { get; set; }
    public string ArNumber { get; set; }
    [MaxLength(255)] public string WarehouseName { get; set; }
    [MaxLength(255)] public string ShelfName { get; set; }
    public Guid UnitId { get; set; }
    [MaxLength(100)] public string Unit { get; set; }
    public decimal Quantity { get; set; }
    public DateTime ExpiredAt { get; set; }
    public Guid RequestedById { get; set; }
    public DateTime RequestedAt { get; set; }
    [MaxLength(1000)] public string RequestReason { get; set; }
    public Guid? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(1000)] public string ReviewReason { get; set; }
    public Guid? DisposedById { get; set; }
    public DateTime? DisposedAt { get; set; }
    [MaxLength(1000)] public string DisposalReference { get; set; }
}

public sealed record RequestMaterialDisposal(Guid ShelfStockId, decimal ExpectedQuantity, string Reason);
public sealed record MaterialDisposalEvidence(string Reason);
public sealed record MaterialDisposalRow(Guid Id, MaterialDisposalStatus Status, string MaterialName,
    string MaterialCode, string BatchNumber, string ArNumber, string WarehouseName, string ShelfName,
    decimal Quantity, string Unit, DateTime ExpiredAt, DateTime RequestedAt, string RequestReason, bool OwnRequest,
    string RequestedBy, DateTime? ReviewedAt, string ReviewedBy, string ReviewReason,
    DateTime? DisposedAt, string DisposedBy, string DisposalReference);
public sealed record MaterialDisposalPage(IReadOnlyList<MaterialDisposalRow> Data, int TotalRecordCount);
