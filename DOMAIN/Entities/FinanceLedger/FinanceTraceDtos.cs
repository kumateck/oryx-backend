namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a trace begins with.</summary>
public enum FinanceTraceKind { Sale, Batch, Document }

/// <summary>Something a person can start a trace from.</summary>
public class FinanceTraceStartDto
{
    public Guid Id { get; set; }
    public FinanceTraceKind Kind { get; set; }
    public string Number { get; set; }
    /// <summary>The customer of an invoice, or the item of a batch.</summary>
    public string Name { get; set; }
    public DateOnly? Date { get; set; }
    /// <summary>What the customer was charged. Empty for a batch.</summary>
    public decimal? Amount { get; set; }
}

/// <summary>One page from an invoice back to the batch, the material and the supplier's bill, or from a batch on to its customers.</summary>
public class FinanceTraceDto
{
    public Guid Id { get; set; }
    public FinanceTraceKind Kind { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceTraceSaleDto> Sales { get; set; } = [];
    /// <summary>The production batches.</summary>
    public List<FinanceTraceBatchDto> Batches { get; set; } = [];
    /// <summary>The batches that were bought: materials, and goods for resale.</summary>
    public List<FinanceTraceBatchDto> Materials { get; set; } = [];
    /// <summary>Receipts, supplier bills and other costs of the batches that were bought.</summary>
    public List<FinanceTraceBillDto> Bills { get; set; } = [];
    public List<FinanceTraceEntryDto> Entries { get; set; } = [];
}

/// <summary>A document of a customer or supplier as it stands in the ledger, in the ledger currency.</summary>
public class FinanceTraceDocumentDto
{
    public FinanceEntryLinkDto Entry { get; set; }
    public DateOnly Date { get; set; }
    public FinanceEventType? Source { get; set; }
    public string Document { get; set; }
    public Guid? PartyId { get; set; }
    public string Party { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>The whole document.</summary>
    public decimal Amount { get; set; }
    /// <summary>What is still open of the whole document. Empty when it owes nobody anything, such as a goods receipt.</summary>
    public decimal? Owed { get; set; }
    public List<FinanceTraceSettlementDto> Settled { get; set; } = [];
}

/// <summary>A payment or credit that was matched with a document.</summary>
public class FinanceTraceSettlementDto
{
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public List<FinanceEntryLinkDto> Entries { get; set; } = [];
}

public class FinanceTraceSaleDto : FinanceTraceDocumentDto
{
    /// <summary>Only the batches this page is about. The invoice may hold others.</summary>
    public List<FinanceTraceGoodsDto> Goods { get; set; } = [];
    public decimal Sales { get; set; }
    public decimal Cost { get; set; }
    /// <summary>The invoice has several batches and does not say what each was sold for, so ORYX shared the amount.</summary>
    public bool Shared { get; set; }
}

public class FinanceTraceGoodsDto
{
    public Guid BatchId { get; set; }
    public string Batch { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal Sales { get; set; }
    /// <summary>Actual cost, with the share of bills that came after the sale.</summary>
    public decimal Cost { get; set; }
}

public class FinanceTraceBatchDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    /// <summary>What was made or received.</summary>
    public decimal Quantity { get; set; }
    /// <summary>Everything it cost, late bills included.</summary>
    public decimal Cost { get; set; }
    public bool InProgress { get; set; }
    /// <summary>The batches on this page it was used in.</summary>
    public List<FinanceBatchLinkDto> UsedIn { get; set; } = [];
}

public class FinanceTraceBillDto : FinanceTraceDocumentDto
{
    /// <summary>The part for the batches on this page. Empty when the bill covers others too and does not say how much each was.</summary>
    public decimal? ForTheseGoods { get; set; }
    public List<string> Batches { get; set; } = [];
}

public class FinanceTraceEntryDto
{
    public FinanceEntryLinkDto Entry { get; set; }
    public DateOnly Date { get; set; }
    public FinanceEventType? Source { get; set; }
    public string Reference { get; set; }
    public string Description { get; set; }
    public decimal Total { get; set; }
}

/// <summary>What a recall of one batch reaches: the batch, every batch made from it, and the customers who have them.</summary>
public class FinanceRecallDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Item { get; set; }
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>In the books, by the cost method of the company.</summary>
    public decimal InStock { get; set; }
    public decimal InProduction { get; set; }
    public decimal Sold { get; set; }
    /// <summary>What is still open of the invoices that hold these goods, other goods on them included.</summary>
    public decimal Owed { get; set; }
    public List<FinanceRecallBatchDto> Batches { get; set; } = [];
    public List<FinanceRecallCustomerDto> Customers { get; set; } = [];
}

public class FinanceRecallBatchDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public bool Produced { get; set; }
    public List<FinanceRecallPlaceDto> Places { get; set; } = [];
}

public class FinanceRecallPlaceDto
{
    public FinanceAccountRole Place { get; set; }
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
    public decimal ActualCost { get; set; }
}

public class FinanceRecallCustomerDto
{
    public Guid? PartyId { get; set; }
    public string Name { get; set; }
    public decimal Sales { get; set; }
    public decimal Owed { get; set; }
    public List<FinanceTraceSaleDto> Invoices { get; set; } = [];
}

public enum FinanceProfitBy { Batch, Product }

/// <summary>What batches earned between two days, beside the ledger accounts the figures must equal.</summary>
public class FinanceProfitDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceProfitAmountsDto Total { get; set; }
    public List<FinanceProfitCheckDto> Checks { get; set; } = [];
    public bool Agrees { get; set; }
}

public class FinanceProfitAmountsDto
{
    public decimal Sales { get; set; }
    /// <summary>What the sold goods really cost.</summary>
    public decimal Cost { get; set; }
    /// <summary>What the books took as the cost of the sold goods, by the cost method of the company.</summary>
    public decimal CostInBooks { get; set; }
    public decimal Profit { get; set; }
    /// <summary>Profit as a part of sales, in percent. Empty without sales.</summary>
    public decimal? Margin { get; set; }
    /// <summary>The actual cost of goods that were refused or lost. It is not taken off the profit.</summary>
    public decimal Lost { get; set; }
}

public class FinanceProfitRowDto : FinanceProfitAmountsDto
{
    /// <summary>The batch. Empty for a product.</summary>
    public Guid? BatchId { get; set; }
    public string Batch { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public decimal Quantity { get; set; }
}

public class FinanceProfitCheckDto
{
    public FinanceAccountRole Role { get; set; }
    public decimal Batches { get; set; }
    /// <summary>Entered by hand, or posted by a fact that names no batch.</summary>
    public decimal WithoutBatch { get; set; }
    public decimal Ledger { get; set; }
}
