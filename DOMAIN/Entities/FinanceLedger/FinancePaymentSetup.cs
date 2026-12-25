using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a company chooses about its payments and its bank. The numbers have limits, in <see cref="FinancePaymentSettings.Limits"/>.</summary>
public interface IFinancePaymentChoices
{
    int NewBankDetailDays { get; set; }
    int NewBankDetailWarningDays { get; set; }
    int RateDifferencePercent { get; set; }
    int MatchDaysBefore { get; set; }
    int MatchDaysAfter { get; set; }
    int ForecastWeeks { get; set; }
    int ReconciledWithinDays { get; set; }
    bool ReceiptsNeedApproval { get; set; }
    bool TransfersNeedApproval { get; set; }
    bool ApproverMayConfirm { get; set; }
}

/// <summary>
/// How a company handles its money, as one person asked and another approved. A version never changes: the newest approved one
/// counts, and without any the defaults count. See docs/finance-ledger.md.
/// </summary>
public class FinancePaymentSettings : IFinancePaymentChoices
{
    /// <summary>Each number with the least and the most a company can choose.</summary>
    public static readonly IReadOnlyList<(string Name, string Words, int Least, int Most, Func<IFinancePaymentChoices, int> Value)> Limits =
    [
        (nameof(NewBankDetailDays), "The waiting days of new bank details", 0, 60, item => item.NewBankDetailDays),
        (nameof(NewBankDetailWarningDays), "The days new bank details are pointed out", 0, 365, item => item.NewBankDetailWarningDays),
        (nameof(RateDifferencePercent), "The difference from the approved rate in percent", 1, 100, item => item.RateDifferencePercent),
        (nameof(MatchDaysBefore), "The days a match may be before the line of the bank", 0, 365, item => item.MatchDaysBefore),
        (nameof(MatchDaysAfter), "The days a match may be after the line of the bank", 0, 60, item => item.MatchDaysAfter),
        (nameof(ForecastWeeks), "The weeks of the cash position", 1, 52, item => item.ForecastWeeks),
        (nameof(ReconciledWithinDays), "The days between agreements with the bank", 1, 366, item => item.ReconciledWithinDays),
    ];

    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Days between the approval of a supplier's bank details and the first payment to them.</summary>
    public int NewBankDetailDays { get; set; } = 3;
    /// <summary>How long a payment run points out that bank details are new.</summary>
    public int NewBankDetailWarningDays { get; set; } = 30;
    /// <summary>How far what the bank moved may be from the approved rate, in percent. More is refused as a slip.</summary>
    public int RateDifferencePercent { get; set; } = 20;
    /// <summary>How many days before a line of the bank its ledger entry may be, to be suggested.</summary>
    public int MatchDaysBefore { get; set; } = 120;
    /// <summary>How many days after a line of the bank its ledger entry may be, to be suggested.</summary>
    public int MatchDaysAfter { get; set; } = 7;
    /// <summary>How many weeks the cash position looks ahead.</summary>
    public int ForecastWeeks { get; set; } = 13;
    /// <summary>The setup page warns when a bank account was not agreed with its statement for more days than this.</summary>
    public int ReconciledWithinDays { get; set; } = 45;
    public bool ReceiptsNeedApproval { get; set; }
    public bool TransfersNeedApproval { get; set; }
    /// <summary>Whether the person who approved a payment run may also record that the bank paid it.</summary>
    public bool ApproverMayConfirm { get; set; } = true;
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What one column of a CSV payment file holds.</summary>
public enum FinancePaymentFileField { Payment, Day, FromAccount, PayTo, Bank, Branch, Swift, AccountNumber, Currency, Amount, For }

public class FinancePaymentFileColumn
{
    public FinancePaymentFileField Field { get; set; }
    public string Heading { get; set; }
}

/// <summary>
/// The payment file one bank reads. A version never changes, and a run remembers the one its file was made with, so the file can
/// always be made again. One person asks, another approves, and the newest approved one counts.
/// </summary>
public class FinancePaymentFileSetup
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public FinancePaymentFileFormat Format { get; set; }
    /// <summary>For CSV: the columns in their order.</summary>
    public List<FinancePaymentFileColumn> Columns { get; set; } = [];
    [StringLength(1)] public string Separator { get; set; }
    [StringLength(20)] public string DateFormat { get; set; }
    public bool HasHeadings { get; set; }
    /// <summary>For ISO 20022: the version of the message, such as "pain.001.001.03".</summary>
    [StringLength(20)] public string MessageVersion { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceMoneyRequestKind { Receipt, Transfer }

/// <summary>
/// A receipt or a transfer that waits for a second person, in a company that asks for one. Nothing is posted before the approval,
/// and then everything is checked again.
/// </summary>
public class FinanceMoneyRequest
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public FinanceMoneyRequestKind Kind { get; set; }
    /// <summary>What the person sent, as JSON.</summary>
    [Required] public string Content { get; set; }
    /// <summary>Where a receipt came in, or where a transfer left.</summary>
    public Guid BankAccountId { get; set; }
    public FinanceCompanyBankAccount BankAccount { get; set; }
    public Guid? ToBankAccountId { get; set; }
    public FinanceCompanyBankAccount ToBankAccount { get; set; }
    public Guid? PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public Guid? StatementLineId { get; set; }
    public FinanceBankStatementLine StatementLine { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal? ReceivedAmount { get; set; }
    [StringLength(100)] public string Reference { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}
