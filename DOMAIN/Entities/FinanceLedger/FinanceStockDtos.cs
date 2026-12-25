namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What stock is worth on a day, place by place, beside the ledger accounts it must equal.</summary>
public class FinanceStockValueDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceStockCostMethod Method { get; set; }
    public List<FinanceStockPlaceDto> Places { get; set; } = [];
    public FinanceStockPlaceDto Total { get; set; }
    /// <summary>The batches and what is on no batch add up to the accounts.</summary>
    public bool Agrees { get; set; }
}

public class FinanceStockPlaceDto
{
    public FinanceAccountRole? Place { get; set; }
    public int Batches { get; set; }
    /// <summary>Value in the books of the batches there.</summary>
    public decimal Value { get; set; }
    public decimal ActualCost { get; set; }
    /// <summary>Entered by hand, or posted before ORYX kept stock by batch.</summary>
    public decimal WithoutBatch { get; set; }
    /// <summary>The balance of the accounts for this place.</summary>
    public decimal Ledger { get; set; }
}

public class FinanceStockBatchDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public FinanceAccountRole Place { get; set; }
    /// <summary>Zero while a production batch is in progress.</summary>
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
    public decimal ActualCost { get; set; }
}

/// <summary>One batch: what it cost, what it was made from, and where it went.</summary>
public class FinanceBatchCostDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>A production batch, not goods that were bought.</summary>
    public bool Produced { get; set; }
    /// <summary>A production batch that still takes cost.</summary>
    public bool InProgress { get; set; }
    /// <summary>What was received or made.</summary>
    public decimal Quantity { get; set; }
    /// <summary>Everything it cost, late bills included.</summary>
    public decimal Cost { get; set; }
    public List<FinanceCostPartDto> Parts { get; set; } = [];
    public List<FinanceBatchPlaceDto> Places { get; set; } = [];
    public List<FinanceBatchLinkDto> MadeFrom { get; set; } = [];
    public List<FinanceBatchLinkDto> UsedIn { get; set; } = [];
}

public class FinanceCostPartDto { public FinanceCostPart Part { get; set; } public decimal Cost { get; set; } }

public class FinanceBatchPlaceDto { public FinanceAccountRole Place { get; set; } public decimal Quantity { get; set; } public decimal Cost { get; set; } }

public class FinanceBatchLinkDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Item { get; set; }
    /// <summary>How much of the material was used, in the unit of the material.</summary>
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    public decimal Cost { get; set; }
}

/// <summary>One step in the life of a batch, with the entry that recorded it.</summary>
public class FinanceStockMoveDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public FinanceEventType? Source { get; set; }
    public string Reference { get; set; }
    public Guid BatchId { get; set; }
    public string Batch { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public FinanceAccountRole Place { get; set; }
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
    public decimal ActualCost { get; set; }
    public FinanceCostPart? Part { get; set; }
    public string From { get; set; }
}

public class FinanceProductionRateDto
{
    /// <summary>The company lets the person who prepared it approve it too.</summary>
    public bool OwnMayApprove { get; set; }
    public Guid Id { get; set; }
    public FinanceProductionCost Kind { get; set; }
    public string WorkCentre { get; set; }
    public decimal MonthlyCost { get; set; }
    public decimal NormalHours { get; set; }
    /// <summary>For showing only. Batches are charged from the monthly cost and the normal hours.</summary>
    public decimal HourlyRate { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceProductionRateRequest
{
    public FinanceProductionCost Kind { get; set; }
    public string WorkCentre { get; set; }
    public decimal MonthlyCost { get; set; }
    public decimal NormalHours { get; set; }
    public DateOnly FromDate { get; set; }
}
