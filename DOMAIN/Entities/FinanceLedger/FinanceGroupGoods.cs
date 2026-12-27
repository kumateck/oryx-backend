using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// Says that a batch the store received is a batch another company of the group sold. The books already hold those goods from
/// the dealing, so what happens to the received batch then happens to that one. A wrong link is undone with a reason and stays.
/// </summary>
public class FinanceGroupGoodsLink
{
    public Guid Id { get; set; }
    /// <summary>The buyer.</summary>
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The batch the dealing brought into the buyer's books.</summary>
    public Guid LotId { get; set; }
    public FinanceLot Lot { get; set; }
    /// <summary>The batch the store received.</summary>
    public Guid MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    /// <summary>How much was received, in the unit of the batch in the books.</summary>
    public decimal Quantity { get; set; }
    /// <summary>Why they are the same goods, when the number or the item differs.</summary>
    [StringLength(500)] public string Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    /// <summary>Daily work on this batch counts from this day at the earliest: the day the dealing brought the goods, or the day the last earlier entry of the batch was reversed.</summary>
    public DateOnly? FromDate { get; set; }
    public DateTime? UndoneAt { get; set; }
    /// <summary>The day the last entry of the link was reversed, if any.</summary>
    public DateOnly? UndoneFromDate { get; set; }
    public Guid? UndoneById { get; set; }
    public User UndoneBy { get; set; }
    [StringLength(500)] public string UndoReason { get; set; }
}

public class FinanceGroupGoodsDto
{
    /// <summary>The batch in the books of this company.</summary>
    public Guid LotId { get; set; }
    public string Number { get; set; }
    public string ItemName { get; set; }
    public string Unit { get; set; }
    public string Seller { get; set; }
    /// <summary>Bought by accepted dealings that were not cancelled.</summary>
    public decimal Bought { get; set; }
    /// <summary>In received batches that are linked now.</summary>
    public decimal Linked { get; set; }
    /// <summary>Still in quarantine in the books.</summary>
    public decimal InQuarantine { get; set; }
    public List<FinanceGroupGoodsLinkDto> Links { get; set; } = [];
}

public class FinanceGroupGoodsLinkDto
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public string BatchNumber { get; set; }
    public string Material { get; set; }
    public string GrnNumber { get; set; }
    /// <summary>In the unit of the batch in the books.</summary>
    public decimal Quantity { get; set; }
    public string Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; }
    public DateTime? UndoneAt { get; set; }
    public string UndoneBy { get; set; }
    public string UndoReason { get; set; }
}

/// <summary>A batch the store received that is not linked yet.</summary>
public class FinanceReceivedBatchDto
{
    public Guid BatchId { get; set; }
    public string BatchNumber { get; set; }
    public string Material { get; set; }
    public string GrnNumber { get; set; }
    public DateOnly ReceivedOn { get; set; }
    /// <summary>As the store received it.</summary>
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    /// <summary>In the unit of the batch in the books. Empty when it cannot be converted.</summary>
    public decimal? InLedgerUnit { get; set; }
    /// <summary>The number and the item are not surely the same, so linking them needs a note.</summary>
    public bool NeedsNote { get; set; }
    /// <summary>Why it cannot be linked. Empty when it can.</summary>
    public string Refusal { get; set; }
}

public class LinkFinanceGroupGoodsRequest
{
    public Guid BatchId { get; set; }
    public string Note { get; set; }
}

public class UndoFinanceGroupGoodsLinkRequest
{
    public string Reason { get; set; }
}
