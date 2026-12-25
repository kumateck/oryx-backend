using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a document of staff expenses, petty cash, service bills or projects is about. Each has its own permissions.</summary>
public enum FinanceExpenseKind
{
    /// <summary>What a person paid for the company and gets back, or paid from an advance.</summary>
    Claim,
    /// <summary>Money given to a person before it is spent.</summary>
    Advance,
    AdvanceReturn, PettyCashVoucher, PettyCashTopUp,
    /// <summary>Cash taken from a petty cash box to the bank.</summary>
    PettyCashBanking,
    PettyCashCount,
    /// <summary>A bill for a service that had no purchase order.</summary>
    ServiceBill,
    /// <summary>Makes all that is left of a prepaid cost an expense now.</summary>
    PrepaidEnd,
    /// <summary>From a day, the costs of a project are an asset and no longer an expense.</summary>
    ProjectCapitalise,
    /// <summary>Moves the asset a project built to its final account, or to an expense when it is given up.</summary>
    ProjectFinish,
}

/// <summary>Reversed means that the entry it made was reversed. Rejected, cancelled and reversed documents count nowhere.</summary>
public enum FinanceExpenseStatus { Draft, Submitted, Approved, Rejected, Cancelled, Reversed }

/// <summary>
/// One document that one person prepares and another approves. Only a claim can be a draft. After approval the database refuses
/// changes, except that an advance is marked as paid once. The approved document saves a fact, and the entry follows from that.
/// </summary>
public class FinanceExpenseDocument
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Set by the client, so sending the same form twice makes one document.</summary>
    public Guid RequestId { get; set; }
    public FinanceExpenseKind Kind { get; set; }
    /// <summary>Counts within the kind and the company.</summary>
    public int Number { get; set; }
    public FinanceExpenseStatus Status { get; set; }
    /// <summary>The day it counts in the books. For a claim it is chosen at approval.</summary>
    public DateOnly Date { get; set; }
    [Required, StringLength(300)] public string Title { get; set; }
    /// <summary>Whose claim or advance it is.</summary>
    public Guid? EmployeeId { get; set; }
    public Employee Employee { get; set; }
    /// <summary>Who sent the bill, named as in <see cref="FinanceParty.Key"/>.</summary>
    [StringLength(200)] public string PartyKey { get; set; }
    [StringLength(200)] public string PartyName { get; set; }
    /// <summary>The number on the bill of the supplier.</summary>
    [StringLength(100)] public string Document { get; set; }
    /// <summary>When a bill must be paid, or when the person accounts for an advance.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>The memo that ordered the service, when there is one.</summary>
    public Guid? ServiceMemoId { get; set; }
    public ServiceMemo ServiceMemo { get; set; }
    /// <summary>The petty cash box. On an advance or a return, empty means the bank.</summary>
    public Guid? BoxId { get; set; }
    public FinancePettyCashBox Box { get; set; }
    /// <summary>The advance a claim uses up or a return gives back.</summary>
    public Guid? AdvanceId { get; set; }
    public FinanceExpenseDocument Advance { get; set; }
    public Guid? PrepaidId { get; set; }
    public FinancePrepaidCost Prepaid { get; set; }
    public Guid? ProjectId { get; set; }
    public FinanceProject Project { get; set; }
    /// <summary>Where the costs of a project go.</summary>
    public Guid? AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    /// <summary>For a document with one amount. A claim, a voucher and a bill add up their lines instead. A count holds what was counted.</summary>
    public Guid? CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal? Amount { get; set; }
    /// <summary>What the box should have held when it was counted.</summary>
    public decimal? Expected { get; set; }
    public Guid? ReceiptId { get; set; }
    public FinanceExpenseReceipt Receipt { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    /// <summary>The warnings the approver saw and accepted.</summary>
    public List<string> AcceptedWarnings { get; set; } = [];
    /// <summary>When the money of an advance was handed over.</summary>
    public DateOnly? PaidOn { get; set; }
    public Guid? PaidById { get; set; }
    public User PaidBy { get; set; }
    public DateTime? ReversedAt { get; set; }
    public List<FinanceExpenseLine> Lines { get; set; } = [];

    /// <summary>The <see cref="FinanceEvent.SourceKey"/> of the fact it saves.</summary>
    public static string Source(Guid id) => $"expense:{id}";

    private static readonly string[] Prefixes = ["EXP", "ADV", "RET", "PCV", "PCT", "PCB", "PCC", "SRV", "PPE", "PRC", "PRF"];
    public static string NumberOf(FinanceExpenseKind kind, int number) => $"{Prefixes[(int)kind]}-{number:0000}";
}

public class FinanceExpenseLine
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid DocumentId { get; set; }
    public FinanceExpenseDocument Document { get; set; }
    public int Order { get; set; }
    /// <summary>When the cost was made.</summary>
    public DateOnly Date { get; set; }
    public Guid CategoryId { get; set; }
    public FinanceExpenseCategory Category { get; set; }
    public Guid? ProjectId { get; set; }
    public FinanceProject Project { get; set; }
    /// <summary>The part of the company it is for. Empty takes the one of the person's department when it is posted.</summary>
    public Guid? CostCentreId { get; set; }
    public FinanceCostCentre CostCentre { get; set; }
    [Required, StringLength(300)] public string Description { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal Amount { get; set; }
    /// <summary>Who was paid, and the number on the receipt.</summary>
    [StringLength(200)] public string Merchant { get; set; }
    [StringLength(100)] public string ReceiptNumber { get; set; }
    public Guid? ReceiptId { get; set; }
    public FinanceExpenseReceipt Receipt { get; set; }
    [StringLength(300)] public string NoReceiptReason { get; set; }
    /// <summary>For an allowance: the rate, and the days it is for. ORYX works out the amount.</summary>
    public Guid? AllowanceId { get; set; }
    public FinanceTravelAllowance Allowance { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal? Days { get; set; }
    /// <summary>For a cost paid ahead: over how many months it becomes an expense, and the first of them.</summary>
    public int? SpreadMonths { get; set; }
    public DateOnly? SpreadFrom { get; set; }
    /// <summary>The account it went to, fixed at approval.</summary>
    public Guid? AccountId { get; set; }
    public FinanceAccount Account { get; set; }
}

/// <summary>A type of expense in words people know, with the account behind it and its limits. Limits are in the ledger currency.</summary>
public class FinanceExpenseCategory
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    public Guid AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    /// <summary>Such as training: always an expense, also in a project whose costs are an asset.</summary>
    public bool NeverCapitalise { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>The rate for costs paid from an advance: the one the advance was paid at, or the one of the day the claim counts, with an exchange gain or loss.</summary>
public enum FinanceAdvanceRate { OfAdvance, OfClaim }

/// <summary>
/// The rules for staff money in one company, from a day on. A row never changes: another answer is a new row that a second person approves, so what
/// counted on an earlier day stays known. Before the first row the values here count.
/// </summary>
public class FinanceExpenseSettings
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The rules this change started from, which say what it changed. Empty for the first.</summary>
    public Guid? BasedOnId { get; set; }
    public FinanceExpenseSettings BasedOn { get; set; }
    /// <summary>The first day these rules count.</summary>
    public DateOnly FromDate { get; set; }
    /// <summary>From this amount, in the ledger currency, a cost without a receipt is a warning for the approver.</summary>
    public decimal ReceiptFrom { get; set; }
    /// <summary>A cost claimed after more days than this is a warning.</summary>
    public int OldestDays { get; set; } = 90;
    /// <summary>How long a person has to account for an advance, when the advance names no day.</summary>
    public int AdvanceDays { get; set; } = 30;
    /// <summary>The longest time anybody can be given to account for an advance.</summary>
    public int LongestAdvanceDays { get; set; } = 366;
    /// <summary>One advance above this is a warning. Empty is no limit.</summary>
    public decimal? AdvanceLimit { get; set; }
    /// <summary>How often a person is reminded of an advance that is late.</summary>
    public int ReminderDays { get; set; } = 7;
    /// <summary>The longest trip one allowance can cover, both days counted.</summary>
    public int LongestTripDays { get; set; } = 366;
    /// <summary>How long after its day a bill can be due.</summary>
    public int LongestBillDays { get; set; } = 730;
    /// <summary>Over how many months a cost paid ahead can be spread.</summary>
    public int MostSpreadMonths { get; set; } = 120;
    /// <summary>Takes what a count of petty cash finds too much or too little.</summary>
    public Guid? CashDifferenceAccountId { get; set; }
    public FinanceAccount CashDifferenceAccount { get; set; }
    /// <summary>What costs paid from an advance in another currency are worth in the books.</summary>
    public FinanceAdvanceRate AdvanceRate { get; set; }
    /// <summary>What costs less than this, in the ledger currency, is not expected to become an asset. The approver is warned. Empty is no smallest amount.</summary>
    public decimal? AssetFrom { get; set; }
    /// <summary>Limits for types of expense and boxes. One that is not listed has no limit.</summary>
    public List<FinanceExpenseLimit> Limits { get; set; } = [];
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }

    public FinanceExpenseLimit LimitOf(Guid of) => Limits.Find(item => item.Of == of);
}

/// <summary>The most for a type of expense (one cost, and one person in a month, in the ledger currency) or for one payment from a box, in its currency.</summary>
public class FinanceExpenseLimit
{
    /// <summary>The type of expense or the petty cash box.</summary>
    public Guid Of { get; set; }
    public decimal? One { get; set; }
    /// <summary>Only for a type of expense.</summary>
    public decimal? Month { get; set; }
}

/// <summary>What a person may claim for a day in a place, without receipts. One person enters it and another approves it.</summary>
public class FinanceTravelAllowance
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(100)] public string Place { get; set; }
    /// <summary>The staff level it is for. Empty is for everybody whose level has no amount of its own.</summary>
    public EmployeeLevel? Level { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal DailyAmount { get; set; }
    /// <summary>Whether tax is due on it for the person. Payroll works out the tax; another answer starts from a later day with a new allowance.</summary>
    public bool IsTaxed { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>A photo or scan of a receipt or bill. The file itself is in the file store and is only given out after a permission check.</summary>
public class FinanceExpenseReceipt
{
    public const string Bucket = "financereceipts";
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    [Required, StringLength(100)] public string ContentType { get; set; }
    public long Size { get; set; }
    /// <summary>The same file always has the same one, whoever sends it.</summary>
    [Required, StringLength(64)] public string Fingerprint { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

/// <summary>A box of cash with one keeper and a fixed amount. Cash and approved receipts together always make that amount.</summary>
public class FinancePettyCashBox
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal FixedAmount { get; set; }
    public Guid KeeperId { get; set; }
    public User Keeper { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>A cost paid ahead. ORYX makes an equal part of it an expense on the last day of each month.</summary>
public class FinancePrepaidCost
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The line of the bill that brought it.</summary>
    public Guid LineId { get; set; }
    public FinanceExpenseLine Line { get; set; }
    public DateOnly FirstMonth { get; set; }
    public int Months { get; set; }
    /// <summary>No month follows any more: it was ended, or one of its months was reversed.</summary>
    public DateTime? StoppedAt { get; set; }

    public static string Source(Guid id, int month) => $"prepaid:{id}:{month}";
}

/// <summary>Something the company wants to know the cost of, such as a new product or a new line.</summary>
public class FinanceProject
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(30)] public string Code { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    /// <summary>The research project it follows, when there is one.</summary>
    public Guid? RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    /// <summary>In the ledger currency. Spending above it is a warning for the approver.</summary>
    public decimal? Budget { get; set; }
    /// <summary>What it cost before it was kept here, in the ledger currency. It counts against the budget and is in no entry.</summary>
    public decimal? SpentBefore { get; set; }
    /// <summary>Costs made from this day are an asset on the account below. Set by an approved decision; earlier costs stay an expense.</summary>
    public DateOnly? CapitaliseFrom { get; set; }
    public Guid? CapitalAccountId { get; set; }
    public FinanceAccount CapitalAccount { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

public enum FinanceExpenseRegister { PettyCash, PrepaidCost, Project }

/// <summary>
/// What one posted entry did to one petty cash box, prepaid cost or project. For petty cash and prepaid costs the moves of an entry
/// add up to its lines on that account, so register and ledger agree on any day. A move never changes; a reversal adds the opposite.
/// </summary>
public class FinanceExpenseMove
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public int Order { get; set; }
    public FinanceExpenseRegister Register { get; set; }
    /// <summary>The box, prepaid cost or project, by the register.</summary>
    public Guid ItemId { get; set; }
    /// <summary>The account a cost of a project went to.</summary>
    public Guid? AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    /// <summary>The line of the document behind it.</summary>
    public Guid? LineId { get; set; }
    public FinanceExpenseLine Line { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    /// <summary>Above zero comes in, below zero goes out.</summary>
    public decimal CurrencyAmount { get; set; }
    /// <summary>The same in the ledger currency.</summary>
    public decimal Amount { get; set; }
}
