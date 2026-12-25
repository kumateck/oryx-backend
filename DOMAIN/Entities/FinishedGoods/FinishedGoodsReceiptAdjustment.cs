namespace DOMAIN.Entities.FinishedGoods;

/// <summary>One correction of a finished goods receipt: the figures before and after, who made it and why.</summary>
public class FinishedGoodsReceiptAdjustment
{
    public Guid Id { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public decimal PreviousPhysicalCount { get; set; }
    public decimal PreviousReceived { get; set; }
    public decimal PreviousQuarantined { get; set; }
    public decimal PreviousDamaged { get; set; }
    public decimal PreviousNoLabel { get; set; }
    public decimal PreviousRejected { get; set; }
    public decimal PhysicalCount { get; set; }
    public decimal Received { get; set; }
    public decimal Quarantined { get; set; }
    public decimal Damaged { get; set; }
    public decimal NoLabel { get; set; }
    public decimal Rejected { get; set; }
    public string Reason { get; set; }
    public Guid AdjustedById { get; set; }
    public DateTime AdjustedAt { get; set; }
}

public class FinishedGoodsReceiptAdjustmentDto
{
    public Guid Id { get; set; }
    public decimal PreviousPhysicalCount { get; set; }
    public decimal PreviousReceived { get; set; }
    public decimal PreviousQuarantined { get; set; }
    public decimal PreviousDamaged { get; set; }
    public decimal PreviousNoLabel { get; set; }
    public decimal PreviousRejected { get; set; }
    public decimal PhysicalCount { get; set; }
    public decimal Received { get; set; }
    public decimal Quarantined { get; set; }
    public decimal Damaged { get; set; }
    public decimal NoLabel { get; set; }
    public decimal Rejected { get; set; }
    public string Reason { get; set; }
    public string AdjustedBy { get; set; }
    public DateTime AdjustedAt { get; set; }
}
