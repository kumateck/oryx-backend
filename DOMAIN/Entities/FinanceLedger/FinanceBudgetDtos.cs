namespace DOMAIN.Entities.FinanceLedger;

public class FinanceBudgetSummaryDto
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public int Number { get; set; }
    public FinanceBudgetKind Kind { get; set; }
    public string Name { get; set; }
    public string Reason { get; set; }
    public FinanceBudgetStatus Status { get; set; }
    /// <summary>The approved version that counts now: the budget of the year, or its newest forecast.</summary>
    public bool IsCurrent { get; set; }
    public int ActualMonths { get; set; }
    public decimal Income { get; set; }
    public decimal Costs { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string SubmittedBy { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public int Version { get; set; }
}

public class FinanceBudgetDto : FinanceBudgetSummaryDto
{
    /// <summary>The first day of the financial year.</summary>
    public DateOnly StartDate { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>This person prepared, changed or submitted it, so somebody else must approve it.</summary>
    public bool OwnWork { get; set; }
    /// <summary>The version it changes, whose totals stand beside the lines.</summary>
    public FinanceBudgetLinkDto BasedOn { get; set; }
    public List<FinanceBudgetLineDto> Lines { get; set; } = [];
    /// <summary>Lines of the version it changes that this one no longer has.</summary>
    public List<FinanceBudgetLineDto> Removed { get; set; } = [];
    public List<FinanceBudgetMoveDto> Moves { get; set; } = [];
}

public class FinanceBudgetLinkDto { public Guid Id { get; set; } public int Number { get; set; } public string Name { get; set; } }

public class FinanceBudgetLineDto
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string AccountNumber { get; set; }
    public string AccountName { get; set; }
    public FinanceAccountType AccountType { get; set; }
    public Guid? CostCentreId { get; set; }
    public string CostCentreCode { get; set; }
    public string CostCentreName { get; set; }
    public List<decimal> Months { get; set; } = [];
    public decimal Total { get; set; }
    /// <summary>The total in the version it changes. Empty when there is none.</summary>
    public decimal? Before { get; set; }
}

public class FinanceBudgetMoveDto
{
    public string From { get; set; }
    public string To { get; set; }
    public List<decimal> Months { get; set; } = [];
    public decimal Total { get; set; }
}

public class FinanceBudgetExportDto
{
    public string Notice { get; set; }
    public string Company { get; set; }
    public string ExportedBy { get; set; }
    public DateTime ExportedAt { get; set; }
    public FinanceBudgetDto Budget { get; set; }
}

public enum FinanceBudgetStart { Empty, LastYear, Version }

public class CreateFinanceBudgetRequest
{
    public Guid RequestId { get; set; }
    public int Year { get; set; }
    public string Name { get; set; }
    /// <summary>Needed for a revision.</summary>
    public string Reason { get; set; }
    /// <summary>Where the lines come from. A revision always starts from the current budget, unless a version is named.</summary>
    public FinanceBudgetStart Start { get; set; }
    public Guid? StartVersionId { get; set; }
    /// <summary>With last year: how many of its months to take from the ledger. The others come from its budget.</summary>
    public int ActualMonths { get; set; } = 12;
    /// <summary>Added to every amount taken over. Minus five makes everything five percent less.</summary>
    public decimal ChangePercent { get; set; }
}

public class CreateFinanceForecastRequest
{
    public Guid RequestId { get; set; }
    public int Year { get; set; }
    public string Name { get; set; }
    public string Reason { get; set; }
    /// <summary>The months taken from the ledger. The others come from the current budget.</summary>
    public int ActualMonths { get; set; }
}

public class CreateFinanceBudgetTransferRequest
{
    public Guid RequestId { get; set; }
    public int Year { get; set; }
    public string Reason { get; set; }
    public Guid FromAccountId { get; set; }
    public Guid? FromCostCentreId { get; set; }
    public Guid ToAccountId { get; set; }
    public Guid? ToCostCentreId { get; set; }
    public List<decimal> Months { get; set; } = [];
}

public enum FinanceBudgetSpread { Even, LastYear }

public class SetFinanceBudgetLineRequest
{
    public Guid AccountId { get; set; }
    public Guid? CostCentreId { get; set; }
    /// <summary>Twelve amounts, or leave them out and give the total of the year with how to spread it.</summary>
    public List<decimal> Months { get; set; }
    public decimal? Total { get; set; }
    public FinanceBudgetSpread Spread { get; set; }
    public int Version { get; set; }
}

public class FinanceBudgetVersionRequest { public int Version { get; set; } }

public class ImportFinanceBudgetRequest { public int Version { get; set; } public List<FinanceBudgetImportRow> Rows { get; set; } = []; }

/// <summary>One row as it stands in the file. The server reads it, so every bad row can be named.</summary>
public class FinanceBudgetImportRow
{
    public int Row { get; set; }
    public string Account { get; set; }
    public string CostCentre { get; set; }
    public List<string> Months { get; set; } = [];
}

/// <summary>Either every row was loaded, or nothing was and each problem is named.</summary>
public class FinanceBudgetImportDto { public int Loaded { get; set; } public List<FinanceBudgetProblemDto> Problems { get; set; } = []; }

public class FinanceBudgetProblemDto { public int Row { get; set; } public string Reason { get; set; } }

public class FinanceBudgetComparisonDto
{
    public int Year { get; set; }
    /// <summary>The first day of the financial year.</summary>
    public DateOnly StartDate { get; set; }
    public int FromMonth { get; set; }
    public int ToMonth { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>The first approved budget, the one that counts now and the newest approved forecast. Each may be missing.</summary>
    public FinanceBudgetLinkDto Original { get; set; }
    public FinanceBudgetLinkDto Current { get; set; }
    public FinanceBudgetLinkDto Forecast { get; set; }
    /// <summary>The cost centres the figures are for. Empty means the whole company.</summary>
    public List<string> CostCentres { get; set; } = [];
    public List<FinanceBudgetRowDto> Rows { get; set; } = [];
}

public class FinanceBudgetFiguresDto
{
    public decimal Original { get; set; }
    public decimal Budget { get; set; }
    /// <summary>Posted in the ledger.</summary>
    public decimal Actual { get; set; }
    /// <summary>Held for requests and orders that are not in the ledger yet.</summary>
    public decimal Committed { get; set; }
    /// <summary>Above zero is better than planned: more income, or less cost.</summary>
    public decimal Difference { get; set; }
    public decimal YearBudget { get; set; }
    public decimal? YearForecast { get; set; }
}

public class FinanceBudgetRowDto : FinanceBudgetFiguresDto
{
    public FinanceStatementRowKind Kind { get; set; }
    public string Label { get; set; }
    public Guid? AccountId { get; set; }
    public string Number { get; set; }
    /// <summary>The account has figures but no line in the budget.</summary>
    public bool NotBudgeted { get; set; }
    /// <summary>The account by cost centre. Only when there is more than the whole company.</summary>
    public List<FinanceBudgetCentreRowDto> Centres { get; set; } = [];
}

public class FinanceBudgetCentreRowDto : FinanceBudgetFiguresDto { public Guid? CostCentreId { get; set; } public string Label { get; set; } }

/// <summary>One account month by month.</summary>
public class FinanceBudgetMonthsDto
{
    public FinanceAccountDto Account { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceBudgetMonthDto> Months { get; set; } = [];
    public FinanceBudgetMonthDto Total { get; set; }
}

public class FinanceBudgetMonthDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public decimal Original { get; set; }
    public decimal Budget { get; set; }
    public decimal Actual { get; set; }
    public decimal Committed { get; set; }
    public decimal Difference { get; set; }
    public decimal? Forecast { get; set; }
}

public class FinanceBudgetRuleDto
{
    public Guid Id { get; set; }
    public Guid? AccountId { get; set; }
    public string Account { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceBudgetAction Action { get; set; }
    public FinanceBudgetBasis Basis { get; set; }
    public decimal TolerancePercent { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>The company switched the second person off for these rules.</summary>
    public bool OwnMayApprove { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class SetFinanceBudgetRuleRequest
{
    public Guid? AccountId { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceBudgetAction Action { get; set; }
    public FinanceBudgetBasis Basis { get; set; }
    public decimal TolerancePercent { get; set; }
    /// <summary>Why the rule changes. Always needed.</summary>
    public string Reason { get; set; }
}

public class FinanceCommitmentDto
{
    public string SourceKey { get; set; }
    public string Reference { get; set; }
    public string Description { get; set; }
    public FinanceCommitmentStage Stage { get; set; }
    public string Account { get; set; }
    public string CostCentre { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>What is still held, in the ledger currency.</summary>
    public decimal Open { get; set; }
    public FinanceBudgetOutcome Outcome { get; set; }
    public string Message { get; set; }
    public string Reason { get; set; }
}
