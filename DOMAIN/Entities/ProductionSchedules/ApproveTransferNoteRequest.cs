namespace DOMAIN.Entities.ProductionSchedules;

public class ApproveTransferNoteRequest
{
    /// <summary>The saleable quantity: the physical count less what is quarantined, damaged or rejected.</summary>
    public decimal QuantityReceived { get; set; }
    public string Notes { get; set; }
    /// <summary>What the store counted. Leave it out to receive QuantityReceived with nothing set aside.</summary>
    public decimal? PhysicalCount { get; set; }
    public decimal Quarantined { get; set; }
    public decimal Damaged { get; set; }
    public decimal Rejected { get; set; }
    //public decimal Loose { get; set; }
}
/// <summary>"Adjust" on a received transfer, the receipt dialog again: the corrected count, dispositions and receipt / discrepancy notes.</summary>
public class AdjustTransferNoteReceiptRequest
{
    public decimal PhysicalCount { get; set; }
    public decimal Quarantined { get; set; }
    public decimal Damaged { get; set; }
    public decimal Rejected { get; set; }
    /// <summary>The corrected saleable quantity: the count less the dispositions.</summary>
    public decimal QuantityReceived { get; set; }
    /// <summary>Receipt / discrepancy notes: why the receipt is adjusted.</summary>
    public string Notes { get; set; }
    /// <summary>The saleable and quarantined quantities the user saw; a change since refuses the adjustment.</summary>
    public decimal SeenQuantityReceived { get; set; }
    public decimal SeenQuarantined { get; set; }
}
