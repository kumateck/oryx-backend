using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Warehouses;
using SHARED;

namespace DOMAIN.Entities.Materials;

public class MaterialReturnNote : BaseEntity
{
    public DateTime ReturnDate { get; set; }
    public Guid ProductionScheduleProductId { get; set; }
    public ProductionScheduleProduct ProductionScheduleProduct { get; set; }
    [StringLength(100)] public string BatchNumber { get; set; }
    public MaterialReturnStatus Status { get; set; }
    public List<MaterialReturnNoteFullReturn> FullReturns { get; set; } = [];
    public List<MaterialReturnNotePartialReturn> PartialReturns { get; set; } = [];
    public bool IsFullReturn => FullReturns.Count > 0;
}

public class MaterialReturnNoteFullReturn : BaseEntity
{
    public Guid MaterialReturnNoteId { get; set; }
    public MaterialReturnNote MaterialReturnNote { get; set; }
    public Guid MaterialBatchReservedQuantityId { get; set; }
    public MaterialBatchReservedQuantity MaterialBatchReservedQuantity { get; set; }
    public Guid DestinationWarehouseId { get; set; }
    public Warehouse DestinationWarehouse { get; set; }
    public Guid? SourceWarehouseLocationShelfId { get; set; }
    public WarehouseLocationShelf SourceWarehouseLocationShelf { get; set; }
    public bool Returned { get; set; }
}

public class MaterialReturnNotePartialReturn : BaseEntity
{
    public Guid MaterialReturnNoteId { get; set; }
    public MaterialReturnNote MaterialReturnNote { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    public Guid? MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    public decimal Quantity { get; set; }
    public Guid? UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
    public Guid DestinationWarehouseId { get; set; }
    public Warehouse DestinationWarehouse { get; set; }
    public Guid? SourceWarehouseLocationShelfId { get; set; }
    public WarehouseLocationShelf SourceWarehouseLocationShelf { get; set; }
    public bool Returned { get; set; }
}

public class MaterialReturnNoteDto : BaseDto
{
    /// <summary>Who signed the printed document so far; filled on the detail only.</summary>
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> Signers { get; set; } = [];
    public DateTime ReturnDate { get; set; }
    public string BatchNumber { get; set; }
    public ProductionScheduleProductDto ProductionScheduleProduct { get; set; }
    public MaterialReturnStatus Status { get; set; }
    public List<MaterialReturnNoteFullReturnDto> FullReturns { get; set; } = [];
    public List<MaterialReturnNotePartialReturnDto> PartialReturns { get; set; } = [];
    public bool IsFullReturn { get; set; }
}

public class MaterialReturnNoteFullReturnDto
{
    public MaterialBatchReservedQuantityDto MaterialBatchReservedQuantity { get; set; }
    public CollectionItemDto DestinationWarehouse { get; set; }
    public WarehouseLocationShelfDto SourceWarehouseLocationShelf { get; set; }
    public bool Returned { get; set; }
}

public class MaterialReturnNotePartialReturnDto
{
    public MaterialDto Material { get; set; }
    public MaterialBatchListDto MaterialBatch { get; set; }
    public decimal Quantity { get; set; }
    public UnitOfMeasureDto UoM { get; set; }
    public CollectionItemDto DestinationWarehouse { get; set; }
    public WarehouseLocationShelfDto SourceWarehouseLocationShelf { get; set; }
    public bool Returned { get; set; }
}

public class PartialMaterialToReturn
{
    public Guid MaterialId { get; set; }
    public Guid? UoMId { get; set; }
    public decimal Quantity { get; set; }
    public Guid? SourceWarehouseLocationShelfId { get; set; }
    public bool Returned { get; set; }
}

public enum MaterialReturnStatus
{
    Pending = 0,
    Completed = 1
}