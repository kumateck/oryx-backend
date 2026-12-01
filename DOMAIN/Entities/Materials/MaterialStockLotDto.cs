namespace DOMAIN.Entities.Materials;

/// <summary>A physical material lot and its recorded QC reference.</summary>
public sealed record MaterialStockLotDto(Guid MaterialBatchId, string BatchNumber, string ArNumber,
    decimal Quantity, string Unit);
