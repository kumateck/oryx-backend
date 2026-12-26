using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Materials.Batch;

public class CreateMaterialBatchRequest
{
    public Guid MaterialId { get; set; }         // ID of the material being added
    public decimal TotalQuantity { get; set; }             // Quantity of the material batch
    public string BatchNumber { get; set; }      // Batch number of the material
    public DateTime? ManufacturingDate { get; set; }
    public int NumberOfContainers { get; set; }
    public Guid? ContainerPackageStyleId { get; set; }
    public decimal QuantityPerContainer { get; set; }
    public Guid? ChecklistId { get; set; }
    public Guid? UoMId { get; set; }               // ID of the unit of measure for the quantity
    public DateTime DateReceived { get; set; }   // Date when the material batch was received
    public DateTime ExpiryDate { get; set; }
    public List<CreateSrRequest> SampleWeights { get; set; }
}

public class CreateSrRequest
{
    [StringLength(10000)] public string SrNumber { get; set; }
    public decimal GrossWeight { get; set; }
    public Guid? UoMId { get; set; }
}


public class CreateFinishedGoodsTransferNoteQuantityRequest
{
    public Guid BatchManufacturingRecordId { get; set; }
    public decimal Quantity { get; set; }
}

public class CreateFinishedGoodsTransferNoteRequest
{
    public string TransferNoteNumber { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public Guid? ProductionActivityStepId { get; set; }

    /// <summary>Why the person signs although they are off shift or not trained. Only asked for while the step check warns.</summary>
    public string SigningReason { get; set; }
    public decimal QuantityPerPack { get; set; }
    public Guid? ProductPackingId { get; set; }
    public decimal TotalQuantity { get; set; }
    public Guid? UoMId { get; set; }
    public string QarNumber { get; set; }
    public bool IsPartial { get; set; } = false;
    /// <summary>Set to send repackaged shippers again: the transfer carries only the packs of this record.</summary>
    public Guid? RepackagingId { get; set; }

    /// <summary>The customer the goods were made for. The desktop starts from the batch's market.</summary>
    public Guid? CustomerId { get; set; }

    /// <summary>
    /// The goods are surplus for general stock, not for a customer. A transfer that names no customer is general
    /// stock too; one cannot name a customer and be general stock.
    /// </summary>
    public bool ForGeneralStock { get; set; }
}