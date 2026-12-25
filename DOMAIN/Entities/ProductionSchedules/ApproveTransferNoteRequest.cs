namespace DOMAIN.Entities.ProductionSchedules;

public class ApproveTransferNoteRequest
{
    /// <summary>The saleable quantity: the physical count less the damaged and unlabelled packs.</summary>
    public decimal QuantityReceived { get; set; }
    public string Notes { get; set; }
    /// <summary>What the store counted. Leave it out to receive QuantityReceived with nothing set aside.</summary>
    public decimal? PhysicalCount { get; set; }
    /// <summary>Damaged shippers and shippers without a label, as yield. Both go back to the sending department for repackaging.</summary>
    public decimal Damaged { get; set; }
    public decimal NoLabel { get; set; }
    //public decimal Loose { get; set; }
}
/// <summary>"Adjust" on a received transfer, the receipt dialog again: the corrected count, dispositions and receipt / discrepancy notes.</summary>
public class AdjustTransferNoteReceiptRequest
{
    public decimal PhysicalCount { get; set; }
    public decimal Damaged { get; set; }
    public decimal NoLabel { get; set; }
    /// <summary>Only for a transfer received while the store still set packs aside this way: they can be lowered, never raised.</summary>
    public decimal Quarantined { get; set; }
    public decimal Rejected { get; set; }
    /// <summary>The corrected saleable quantity: the count less the dispositions.</summary>
    public decimal QuantityReceived { get; set; }
    /// <summary>Receipt / discrepancy notes: why the receipt is adjusted.</summary>
    public string Notes { get; set; }
    /// <summary>The saleable and quarantined quantities the user saw; a change since refuses the adjustment.</summary>
    public decimal SeenQuantityReceived { get; set; }
    public decimal SeenQuarantined { get; set; }
}
