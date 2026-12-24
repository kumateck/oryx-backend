using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// One version of the budget of a financial year, or a forecast. An approved version never changes: a revision or a
/// transfer makes the next one. A forecast stands beside the budget and never allows spending.
/// </summary>
public class FinanceBudget
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Set by the client, so sending the same form twice makes one version.</summary>
    public Guid RequestId { get; set; }
    /// <summary>The year the financial year starts in.</summary>
    public int Year { get; set; }
    /// <summary>Counts the versions of one year, in the order they were started.</summary>
    public int Number { get; set; }
    public FinanceBudgetKind Kind { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    /// <summary>The version it changes. A transfer gets it when it is approved.</summary>
    public Guid? BasedOnId { get; set; }
    public FinanceBudget BasedOn { get; set; }
    /// <summary>For a forecast: how many months from the start of the year hold what was really posted.</summary>
    public int ActualMonths { get; set; }
    /// <summary>For a transfer: what it moves. Its lines are worked out from the budget at the moment of approval.</summary>
    public List<FinanceBudgetMove> Moves { get; set; } = [];
    public FinanceBudgetStatus Status { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public Guid? SubmittedById { get; set; }
    public User SubmittedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    public List<FinanceBudgetLine> Lines { get; set; } = [];
}

public enum FinanceBudgetKind { Original, Revision, Transfer, Forecast }

public enum FinanceBudgetStatus { Draft, AwaitingApproval, Approved, Rejected, Discarded }

/// <summary>What is planned for one income or cost account, for one cost centre or for the whole company.</summary>
public class FinanceBudgetLine
{
    public Guid Id { get; set; }
    public Guid BudgetId { get; set; }
    public FinanceBudget Budget { get; set; }
    public Guid AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public Guid? CostCentreId { get; set; }
    public FinanceCostCentre CostCentre { get; set; }
    /// <summary>Twelve amounts in the ledger currency, from the first month of the financial year. Income and costs are both above zero.</summary>
    public List<decimal> Months { get; set; } = [];
    /// <summary>The person who last set it, who cannot approve it.</summary>
    public Guid ChangedById { get; set; }
}

public class FinanceBudgetMove
{
    public Guid FromAccountId { get; set; }
    public Guid? FromCostCentreId { get; set; }
    public Guid ToAccountId { get; set; }
    public Guid? ToCostCentreId { get; set; }
    /// <summary>How much moves in each month of the financial year.</summary>
    public List<decimal> Months { get; set; } = [];
}

/// <summary>What happens when a request or an order is over budget, from a date. The newest rule of the account counts, or else the one of the company.</summary>
public class FinanceBudgetRule
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Empty means every account without a rule of its own.</summary>
    public Guid? AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceBudgetAction Action { get; set; }
    public FinanceBudgetBasis Basis { get; set; }
    /// <summary>How far over the budget is still accepted.</summary>
    public decimal TolerancePercent { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    /// <summary>Only an approved rule counts.</summary>
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceBudgetAction { Nothing, Warn, Stop }

/// <summary>The months whose budget and spending are compared, up to the month of the request.</summary>
public enum FinanceBudgetBasis { YearToDate, Month, Quarter, FullYear }

/// <summary>
/// Money held for a request or an order before the ledger knows about it. Rows are only added: a release is a row below
/// zero, so the open amount of one source is the sum of its rows. It is a management record, not a ledger entry.
/// </summary>
public class FinanceCommitment
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Names the source line, such as "order:{id}:line:{id}".</summary>
    [Required, StringLength(200)] public string SourceKey { get; set; }
    /// <summary>Names the action that wrote the row, so the same action never counts twice.</summary>
    [Required, StringLength(200)] public string StepKey { get; set; }
    public int Order { get; set; }
    public FinanceCommitmentStage Stage { get; set; }
    public bool IsRelease { get; set; }
    public Guid? AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public Guid? CostCentreId { get; set; }
    public FinanceCostCentre CostCentre { get; set; }
    /// <summary>When the money is expected to be spent. It decides which months it counts in.</summary>
    public DateOnly Date { get; set; }
    /// <summary>In the ledger currency, at the rate of the day it was held.</summary>
    public decimal Amount { get; set; }
    public Guid? CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal CurrencyAmount { get; set; }
    [StringLength(100)] public string Reference { get; set; }
    [StringLength(500)] public string Description { get; set; }
    public FinanceBudgetOutcome Outcome { get; set; }
    /// <summary>What the check said, and the reason the person gave for going over.</summary>
    [StringLength(500)] public string Message { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public Guid? ApprovedOverById { get; set; }
    public User ApprovedOverBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

public enum FinanceCommitmentStage { Requested, Ordered }

/// <summary>From the best to the worst answer.</summary>
public enum FinanceBudgetOutcome { NotChecked, Within, CannotCheck, Warning, Stopped }
