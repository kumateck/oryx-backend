namespace DOMAIN.Entities.FinanceLedger;

/// <summary>The months and years of a company, as the close page lists them.</summary>
public class FinanceCloseOverviewDto
{
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceCloseYearDto> Years { get; set; } = [];
}

public class FinanceCloseYearDto
{
    /// <summary>The year the financial year starts in.</summary>
    public int Year { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public List<FinanceClosePeriodDto> Months { get; set; } = [];
    /// <summary>Income less cost of the year, from its posted entries.</summary>
    public decimal Profit { get; set; }
    /// <summary>What still has to move to retained earnings. Zero when nothing is left.</summary>
    public decimal ProfitToMove { get; set; }
    /// <summary>An account may still have to move although the profit is already zero.</summary>
    public bool Moved { get; set; }
    /// <summary>The newest entry that moves the profit, waiting or posted.</summary>
    public FinanceEntryLinkDto Transfer { get; set; }
}

public class FinanceClosePeriodDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinancePeriodStatus Status { get; set; }
    public string ClosedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    /// <summary>Months close in order, and the last closed one is the only one that can open again.</summary>
    public bool IsNextToClose { get; set; }
    public bool IsLastClosed { get; set; }
    public bool ReopeningWaits { get; set; }
}

public class FinanceCloseMonthDto
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public int Number { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinancePeriodStatus Status { get; set; }
    public bool IsLastClosed { get; set; }
    /// <summary>For an open month what is true now; for a closed one what was true when it closed.</summary>
    public List<FinanceCloseTaskDto> Tasks { get; set; } = [];
    public bool Ready { get; set; }
    /// <summary>The person signed a task of this month, so somebody else must close it.</summary>
    public bool SignedByMe { get; set; }
    /// <summary>Facts of a closed month that arrived too late to be posted in it.</summary>
    public int LateFacts { get; set; }
    public List<FinancePeriodClosingDto> Closings { get; set; } = [];
    public List<FinancePeriodReopeningDto> Reopenings { get; set; } = [];
}

public enum FinanceCloseState { Ready, ToSign, Blocked }

public class FinanceCloseTaskDto
{
    public string Key { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    /// <summary>Blocked must be put right; to sign needs a person; ready needs nothing more.</summary>
    public FinanceCloseState State { get; set; }
    /// <summary>The finance ledger page where it is put right, such as "waiting". Empty when there is none.</summary>
    public string Page { get; set; }
    public bool CanSign { get; set; }
    /// <summary>The only person who may sign it, or null for everyone with the right to sign.</summary>
    public Guid? SignerId { get; set; }
    /// <summary>Send it back with the signature, so nobody signs for figures they did not see.</summary>
    public string Seen { get; set; }
    /// <summary>It was signed, but the books changed since.</summary>
    public bool Outdated { get; set; }
    public FinanceCloseResult? Result { get; set; }
    public string Evidence { get; set; }
    public string SignedBy { get; set; }
    public DateTime? SignedAt { get; set; }
}

public class FinancePeriodClosingDto { public string ClosedBy { get; set; } public DateTime ClosedAt { get; set; } }

public class FinancePeriodReopeningDto
{
    /// <summary>The company lets the person who prepared it approve it too.</summary>
    public bool OwnMayApprove { get; set; }
    public Guid Id { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class SignFinanceCloseTaskRequest
{
    public string Task { get; set; }
    public FinanceCloseResult Result { get; set; }
    public string Evidence { get; set; }
    public string Seen { get; set; }
}

public class ReopenFinancePeriodRequest { public string Reason { get; set; } }

/// <summary>What open amounts in other currencies are worth at the rate of the last day of a month.</summary>
public class FinanceRevaluationDto
{
    public DateOnly AsOf { get; set; }
    /// <summary>The day the entry is taken back.</summary>
    public DateOnly TakenBackOn { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceRevaluationLineDto> Lines { get; set; } = [];
    /// <summary>The gain (above zero) or loss (below zero) of the month end, what is already posted, and what is still to post.</summary>
    public decimal Needed { get; set; }
    public decimal Posted { get; set; }
    public decimal ToPost { get; set; }
    /// <summary>False when nothing is left to post, also between two kinds of account that cancel out.</summary>
    public bool Outstanding { get; set; }
    /// <summary>Why it cannot be posted now, or empty.</summary>
    public string Refusal { get; set; }
}

public class FinanceRevaluationLineDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>What is open, in its own currency. Owed to the company above zero, owed by it below.</summary>
    public decimal CurrencyAmount { get; set; }
    public decimal Ledger { get; set; }
    /// <summary>The closing rate, as entered: one unit of the base currency in units of the quote currency. Empty when none is approved.</summary>
    public decimal? Rate { get; set; }
    public DateOnly? RateDate { get; set; }
    public FinanceOptionDto RateBase { get; set; }
    public FinanceOptionDto RateQuote { get; set; }
    public decimal? Value { get; set; }
    public decimal? Difference { get; set; }
}

public class PostFinanceRevaluationRequest
{
    public Guid RequestId { get; set; }
    /// <summary>What the person was shown as still to post.</summary>
    public decimal ToPost { get; set; }
}
