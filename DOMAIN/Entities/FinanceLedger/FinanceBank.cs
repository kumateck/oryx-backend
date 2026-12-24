using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// A bank account of a company, with the ledger account that holds its money. One person adds it and another approves it.
/// Only its limits can change, and a new limit needs a second person too. ORYX never connects to the bank.
/// </summary>
public class FinanceCompanyBankAccount
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    [Required, StringLength(100)] public string BankName { get; set; }
    [StringLength(100)] public string Branch { get; set; }
    /// <summary>Digits and letters only. Never written to a log and shown only with its last four characters, unless a person may see it.</summary>
    [Required, StringLength(34)] public string AccountNumber { get; set; }
    [StringLength(11)] public string Swift { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    /// <summary>One ledger account holds the money of one bank account, so the two can be compared.</summary>
    public Guid LedgerAccountId { get; set; }
    public FinanceAccount LedgerAccount { get; set; }
    /// <summary>The most one payment may be, and all payments of one day together, in the currency of the account.</summary>
    public decimal PaymentLimit { get; set; }
    public decimal DailyLimit { get; set; }
    public decimal? NewPaymentLimit { get; set; }
    public decimal? NewDailyLimit { get; set; }
    public Guid? LimitsAskedById { get; set; }
    public User LimitsAskedBy { get; set; }
    public DateTime? LimitsAskedAt { get; set; }
    public Guid? LimitsDecidedById { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public int Version { get; set; }
}

/// <summary>How money moves. ORYX makes a file for a transfer or mobile money; a cheque is written by hand.</summary>
public enum FinancePaymentMethod { Transfer, MobileMoney, Cheque }

/// <summary>
/// Where one supplier is paid, in one currency. It never changes: a new number is a new record that a second person approves
/// after calling the supplier, and the old one is used until then. A payment names the record it was approved with.
/// </summary>
public class FinancePartyBankDetail
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    [Required, StringLength(100)] public string BankName { get; set; }
    [StringLength(100)] public string Branch { get; set; }
    [StringLength(11)] public string Swift { get; set; }
    [Required, StringLength(100)] public string AccountName { get; set; }
    [Required, StringLength(34)] public string AccountNumber { get; set; }
    /// <summary>What the change is based on, such as a signed letter and its date.</summary>
    [Required, StringLength(500)] public string Evidence { get; set; }
    /// <summary>The call the second person made, on a number known before the request.</summary>
    [StringLength(200)] public string CalledPerson { get; set; }
    public DateOnly? CalledOn { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    /// <summary>When a newer record took its place, or a person stopped its use.</summary>
    public DateTime? EndedAt { get; set; }
    public Guid? EndedById { get; set; }
    [StringLength(500)] public string EndReason { get; set; }
}

/// <summary>Stops the payment of one bill, or of everything owed to one supplier, until a person releases it.</summary>
public class FinancePaymentHold
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public Guid? EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public Guid? ReleasedById { get; set; }
    public User ReleasedBy { get; set; }
    [StringLength(500)] public string ReleaseReason { get; set; }
}

/// <summary>Payments prepared together from open items. Another person approves them; only then can they go to the bank.</summary>
public class FinancePaymentRun
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Set by the client, so sending the same form twice makes one run.</summary>
    public Guid RequestId { get; set; }
    public int Number { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public DateOnly PayDate { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    /// <summary>The file for the bank. It is made again from the same records and must give the same fingerprint.</summary>
    public FinancePaymentFileFormat? FileFormat { get; set; }
    /// <summary>The set-up it was made with, or null for the standard file.</summary>
    public Guid? FileSetupId { get; set; }
    public FinancePaymentFileSetup FileSetup { get; set; }
    [StringLength(64)] public string FileHash { get; set; }
    public DateTime? FileMadeAt { get; set; }
    public Guid? FileMadeById { get; set; }
    public User FileMadeBy { get; set; }
    public List<FinancePayment> Payments { get; set; } = [];
}

public enum FinancePaymentFileFormat { Csv, Iso20022 }

/// <summary>
/// Proposed, Approved and Sent payments keep their part of the bills, so no other payment can take it. Only Paid and Returned
/// are in the ledger. A payment left out, not paid or returned never comes back; the bill can be paid by a new one.
/// </summary>
public enum FinancePaymentStatus { Proposed, LeftOut, Approved, Sent, Paid, NotPaid, Returned }

/// <summary>One amount to one supplier, for one or more bills on one ledger account.</summary>
public class FinancePayment
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid RunId { get; set; }
    public FinancePaymentRun Run { get; set; }
    public int Order { get; set; }
    /// <summary>The number people and the bank see, such as "PAY000012-03".</summary>
    [Required, StringLength(30)] public string Number { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    /// <summary>The ledger account that holds the bills.</summary>
    public Guid AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal Amount { get; set; }
    public Guid? BankDetailId { get; set; }
    public FinancePartyBankDetail BankDetail { get; set; }
    public FinancePaymentStatus Status { get; set; }
    public DateTime? SentAt { get; set; }
    public Guid? SentById { get; set; }
    /// <summary>The cheque number, or the reference the bank gave.</summary>
    [StringLength(100)] public string BankReference { get; set; }
    public DateOnly? PaidOn { get; set; }
    /// <summary>What left the bank account, in its own currency.</summary>
    public decimal? BankAmount { get; set; }
    public DateTime? PaidAt { get; set; }
    public Guid? PaidById { get; set; }
    public User PaidBy { get; set; }
    public Guid? PaidEventId { get; set; }
    public FinanceEvent PaidEvent { get; set; }
    /// <summary>Why it was left out, not paid or returned, and who said so.</summary>
    [StringLength(500)] public string EndReason { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? EndedById { get; set; }
    public User EndedBy { get; set; }
    public DateOnly? ReturnedOn { get; set; }
    public Guid? ReturnedEventId { get; set; }
    public FinanceEvent ReturnedEvent { get; set; }
    public List<FinancePaymentItem> Items { get; set; } = [];
}

public class FinancePaymentItem
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PaymentId { get; set; }
    public FinancePayment Payment { get; set; }
    /// <summary>The open item it pays.</summary>
    public Guid EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    /// <summary>In the currency of the bill. It can be a part of what is open.</summary>
    public decimal Amount { get; set; }
}

/// <summary>Money a customer paid into a bank account. It is posted when it is recorded, and the bank statement proves it.</summary>
public class FinanceReceipt
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public DateOnly Date { get; set; }
    public FinancePaymentMethod Method { get; set; }
    /// <summary>In the currency of the bank account.</summary>
    public decimal Amount { get; set; }
    [Required, StringLength(100)] public string Reference { get; set; }
    public Guid EventId { get; set; }
    public FinanceEvent Event { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateOnly? ReturnedOn { get; set; }
    public Guid? ReturnedEventId { get; set; }
    public FinanceEvent ReturnedEvent { get; set; }
    [StringLength(500)] public string ReturnReason { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public Guid? ReturnedById { get; set; }
    public User ReturnedBy { get; set; }
}

/// <summary>A statement file, kept as it came. The same file is never read twice.</summary>
public class FinanceBankStatement
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    [Required, StringLength(200)] public string FileName { get; set; }
    public FinanceStatementFormat Format { get; set; }
    [Required, StringLength(64)] public string Hash { get; set; }
    [Required] public string Content { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public decimal Opening { get; set; }
    public decimal Closing { get; set; }
    public int NewLines { get; set; }
    /// <summary>Lines an earlier file already brought.</summary>
    public int KnownLines { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

public enum FinanceStatementFormat { Csv, Mt940, Camt053 }

/// <summary>
/// One line of the bank. All lines of an account up to a day add up to the balance the bank gives for that day; the first
/// statement brings an opening line for that reason. A line never changes; a person can only add why it is not in the books yet.
/// </summary>
public class FinanceBankStatementLine
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public Guid StatementId { get; set; }
    public FinanceBankStatement Statement { get; set; }
    /// <summary>Zero for the opening balance of the first statement.</summary>
    public int Order { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Above zero when money came in.</summary>
    public decimal Amount { get; set; }
    [StringLength(200)] public string Reference { get; set; }
    [StringLength(1000)] public string Description { get; set; }
    /// <summary>What the line says and which of several equal lines of the day it is. Unique in the bank account.</summary>
    [Required, StringLength(64)] public string Fingerprint { get; set; }
    [StringLength(500)] public string Explanation { get; set; }
    public DateTime? ExplainedAt { get; set; }
    public Guid? ExplainedById { get; set; }
    public User ExplainedBy { get; set; }
}

public enum FinanceBankMatchKind { ByHand, Suggested, WithEntry }

/// <summary>
/// Says that lines of the bank and lines of the ledger are the same money. The two sides are equal. It changes no entry. Undoing it
/// keeps it on record. Not to be confused with <see cref="FinanceMatch"/>, which sets payments against bills.
/// </summary>
public class FinanceBankMatch
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public Guid RequestId { get; set; }
    public FinanceBankMatchKind Kind { get; set; }
    /// <summary>Why ORYX suggested it.</summary>
    [StringLength(200)] public string Why { get; set; }
    public int LineCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? UndoneAt { get; set; }
    public Guid? UndoneById { get; set; }
    public User UndoneBy { get; set; }
    [StringLength(500)] public string UndoReason { get; set; }
    public List<FinanceBankMatchLine> Lines { get; set; } = [];
}

/// <summary>One line of either side. A line can be in one live match only; the database keeps that.</summary>
public class FinanceBankMatchLine
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid MatchId { get; set; }
    public FinanceBankMatch Match { get; set; }
    public Guid? StatementLineId { get; set; }
    public FinanceBankStatementLine StatementLine { get; set; }
    public Guid? EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    /// <summary>In the currency of the bank account, above zero when money came in.</summary>
    public decimal Amount { get; set; }
    public bool IsLive { get; set; } = true;
}

public enum FinanceReconciliationStatus { AwaitingApproval, Approved, Rejected, Reopened }

/// <summary>A bank account agreed with the ledger on a day. One person prepares it and another signs it. What was signed is kept as it was.</summary>
public class FinanceBankReconciliation
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public DateOnly AsOf { get; set; }
    public decimal LedgerBalance { get; set; }
    public decimal StatementBalance { get; set; }
    /// <summary>The statement of differences, as JSON.</summary>
    [Required] public string Report { get; set; }
    [StringLength(500)] public string Note { get; set; }
    public FinanceReconciliationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    public DateTime? ReopenedAt { get; set; }
    public Guid? ReopenedById { get; set; }
    public User ReopenedBy { get; set; }
    [StringLength(500)] public string ReopenReason { get; set; }
}
