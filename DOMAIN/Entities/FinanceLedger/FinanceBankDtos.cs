namespace DOMAIN.Entities.FinanceLedger;

public class FinanceBankAccountDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string BankName { get; set; }
    public string Branch { get; set; }
    /// <summary>Only the last four characters.</summary>
    public string MaskedNumber { get; set; }
    public string Swift { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public Guid LedgerAccountId { get; set; }
    public string LedgerAccountNumber { get; set; }
    public string LedgerAccountName { get; set; }
    public decimal PaymentLimit { get; set; }
    public decimal DailyLimit { get; set; }
    /// <summary>Limits that wait for a second person.</summary>
    public decimal? NewPaymentLimit { get; set; }
    public decimal? NewDailyLimit { get; set; }
    public Guid? LimitsAskedById { get; set; }
    public string LimitsAskedBy { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class CreateFinanceBankAccountRequest
{
    public string Name { get; set; }
    public string BankName { get; set; }
    public string Branch { get; set; }
    public string AccountNumber { get; set; }
    public string Swift { get; set; }
    public Guid CurrencyId { get; set; }
    public Guid LedgerAccountId { get; set; }
    public decimal PaymentLimit { get; set; }
    public decimal DailyLimit { get; set; }
}

public class ChangeFinanceBankLimitsRequest { public decimal PaymentLimit { get; set; } public decimal DailyLimit { get; set; } public int Version { get; set; } }

public class FinanceVersionRequest { public int Version { get; set; } public string Reason { get; set; } }

/// <summary>A full account number, for a person who may see it.</summary>
public class FinanceBankNumberDto { public string AccountNumber { get; set; } }

public class FinancePartyBankDetailDto
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public string Party { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public string BankName { get; set; }
    public string Branch { get; set; }
    public string Swift { get; set; }
    public string AccountName { get; set; }
    public string MaskedNumber { get; set; }
    public string Evidence { get; set; }
    public string CalledPerson { get; set; }
    public DateOnly? CalledOn { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public DateTime? EndedAt { get; set; }
    public string EndReason { get; set; }
    /// <summary>The first day a payment to it can go to the bank.</summary>
    public DateOnly? UsableFrom { get; set; }
    /// <summary>Things to look into before approving: another supplier, an employee or the company itself has the same number.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class CreateFinancePartyBankDetailRequest
{
    public Guid PartyId { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public Guid CurrencyId { get; set; }
    public string BankName { get; set; }
    public string Branch { get; set; }
    public string Swift { get; set; }
    public string AccountName { get; set; }
    public string AccountNumber { get; set; }
    public string Evidence { get; set; }
}

public class ApproveFinancePartyBankDetailRequest { public string CalledPerson { get; set; } public DateOnly CalledOn { get; set; } }

/// <summary>A bill that could be paid, or why it cannot.</summary>
public class FinancePayableChoiceDto
{
    /// <summary>The open item.</summary>
    public Guid Id { get; set; }
    public Guid? PartyId { get; set; }
    public string Party { get; set; }
    public Guid AccountId { get; set; }
    public string AccountName { get; set; }
    public Guid EntryId { get; set; }
    public string Document { get; set; }
    public string Description { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public int DaysLate { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Open { get; set; }
    /// <summary>What payments not finished yet already take.</summary>
    public decimal InPayments { get; set; }
    public decimal Available { get; set; }
    public Guid? HoldId { get; set; }
    public string HoldReason { get; set; }
    /// <summary>Payments and credits of the same supplier, in this currency, that are not matched yet.</summary>
    public decimal NotMatched { get; set; }
    /// <summary>What suppliers must still settle on claims, in this currency.</summary>
    public decimal Claims { get; set; }
    /// <summary>Why it cannot be paid now, or empty.</summary>
    public string Blocked { get; set; }
}

public class CreateFinancePaymentRunRequest
{
    public Guid RequestId { get; set; }
    public Guid BankAccountId { get; set; }
    public DateOnly PayDate { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public List<FinancePaymentRequestItem> Items { get; set; } = [];
}

/// <summary>How much of one bill to pay, in the currency of the bill.</summary>
public class FinancePaymentRequestItem { public Guid Id { get; set; } public decimal Amount { get; set; } }

public class FinancePaymentRunSummaryDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public string BankAccount { get; set; }
    public DateOnly PayDate { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public FinanceDecision Status { get; set; }
    public int Payments { get; set; }
    /// <summary>Payments that still need a step: approval, sending or an answer from the bank.</summary>
    public int Unfinished { get; set; }
    public List<FinanceCurrencyAmountDto> Totals { get; set; } = [];
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class FinanceCurrencyAmountDto { public FinanceOptionDto Currency { get; set; } public decimal Amount { get; set; } }

public class FinancePaymentRunDto : FinancePaymentRunSummaryDto
{
    public Guid BankAccountId { get; set; }
    public FinanceOptionDto BankCurrency { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public FinancePaymentFileFormat? FileFormat { get; set; }
    /// <summary>The format the bank account is set up for. Without one the person chooses a standard file.</summary>
    public FinancePaymentFileFormat? AccountFileFormat { get; set; }
    public string FileHash { get; set; }
    public DateTime? FileMadeAt { get; set; }
    public string FileMadeBy { get; set; }
    public List<FinancePaymentDto> Lines { get; set; } = [];
}

public class FinancePaymentDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public Guid PartyId { get; set; }
    public string Party { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The bank and the last four characters of the account it goes to.</summary>
    public string PaidTo { get; set; }
    /// <summary>Said before the run is approved or sent: new bank details, a hold, or details that ended.</summary>
    public string Warning { get; set; }
    public FinancePaymentStatus Status { get; set; }
    public string BankReference { get; set; }
    public DateOnly? PaidOn { get; set; }
    public decimal? BankAmount { get; set; }
    public string PaidBy { get; set; }
    public Guid? PaidEntryId { get; set; }
    public string EndReason { get; set; }
    public string EndedBy { get; set; }
    public DateOnly? ReturnedOn { get; set; }
    public Guid? ReturnedEntryId { get; set; }
    public List<FinancePaymentItemDto> Items { get; set; } = [];
}

public class FinancePaymentItemDto
{
    public Guid Id { get; set; }
    public string Document { get; set; }
    public string Description { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal Amount { get; set; }
}

public class ApproveFinancePaymentRunRequest
{
    /// <summary>Payments the approver takes out. The rest is approved.</summary>
    public List<Guid> LeaveOut { get; set; } = [];
    /// <summary>Needed when a payment is left out.</summary>
    public string Reason { get; set; }
}

/// <summary>Says that approved payments were given to the bank or handed over. A cheque needs its number.</summary>
public class SendFinancePaymentsRequest { public List<SendFinancePaymentItem> Payments { get; set; } = []; }
public class SendFinancePaymentItem { public Guid Id { get; set; } public string Reference { get; set; } }

public class ConfirmFinancePaymentsPaidRequest
{
    public List<Guid> PaymentIds { get; set; } = [];
    public DateOnly Date { get; set; }
    public string BankReference { get; set; }
    /// <summary>What left the bank account. Only for one payment in another currency than the bank account.</summary>
    public decimal? BankAmount { get; set; }
    /// <summary>The bank line that shows it. The date then comes from the bank, and the two are matched.</summary>
    public Guid? StatementLineId { get; set; }
}

/// <summary>For a payment that was not carried out.</summary>
public class FinanceReasonRequest { public string Reason { get; set; } }

public class ReturnFinancePaymentRequest { public DateOnly Date { get; set; } public string Reason { get; set; } public Guid? StatementLineId { get; set; } }

public class CreateFinancePaymentHoldRequest { public Guid PartyId { get; set; } public Guid? ItemId { get; set; } public string Reason { get; set; } }

public class FinancePaymentHoldDto
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public string Party { get; set; }
    public string Document { get; set; }
    /// <summary>Stops everything owed to the supplier, not one bill.</summary>
    public bool IsWholeSupplier { get; set; }
    public string Reason { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string ReleasedBy { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string ReleaseReason { get; set; }
}

/// <summary>The format is chosen once. Asking again gives the same file.</summary>
public class MakeFinancePaymentFileRequest { public FinancePaymentFileFormat? Format { get; set; } }

/// <summary>A file as text, with its fingerprint.</summary>
public class FinancePaymentFileDto { public string FileName { get; set; } public string Content { get; set; } public string Hash { get; set; } }

public class CheckFinancePaymentFileRequest { public string FileContent { get; set; } }

public class FinancePaymentFileCheckDto { public bool Same { get; set; } }

public class FinanceReceiptDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public Guid PartyId { get; set; }
    public string Party { get; set; }
    public string BankAccount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
    public string Reference { get; set; }
    public Guid EntryId { get; set; }
    public int EntryNumber { get; set; }
    public string CreatedBy { get; set; }
    public DateOnly? ReturnedOn { get; set; }
    public string ReturnReason { get; set; }
}

public class CreateFinanceReceiptRequest
{
    public Guid RequestId { get; set; }
    public Guid BankAccountId { get; set; }
    public Guid PartyId { get; set; }
    public DateOnly Date { get; set; }
    public FinancePaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
    public string Reference { get; set; }
    /// <summary>The invoices it is for, in their own currency. What they do not take stays open for the customer.</summary>
    public List<FinancePaymentRequestItem> Items { get; set; } = [];
    public Guid? StatementLineId { get; set; }
}

/// <summary>Which columns of a CSV file hold what, counted from 1. Money is in one column, or in one for each direction.</summary>
public class FinanceStatementColumns
{
    public int Date { get; set; }
    public int? Amount { get; set; }
    public int? MoneyIn { get; set; }
    public int? MoneyOut { get; set; }
    public int? Balance { get; set; }
    public int? Reference { get; set; }
    public int? Description { get; set; }
    /// <summary>Such as "dd/MM/yyyy". Empty lets ORYX choose when only one way of reading fits.</summary>
    public string DateFormat { get; set; }
    public bool DecimalComma { get; set; }
}

public class ImportFinanceBankStatementRequest
{
    public string FileName { get; set; }
    /// <summary>The whole file as text.</summary>
    public string FileContent { get; set; }
    /// <summary>For a CSV file whose headings ORYX does not know.</summary>
    public FinanceStatementColumns Columns { get; set; }
    /// <summary>The last day the file covers, when that is later than its last line. A CSV file does not say it.</summary>
    public DateOnly? CoversTo { get; set; }
    /// <summary>For a CSV file without a balance column.</summary>
    public decimal? Opening { get; set; }
    public decimal? Closing { get; set; }
}

/// <summary>What a file holds, before anything is saved.</summary>
public class FinanceStatementPreviewDto
{
    public FinanceStatementFormat Format { get; set; }
    /// <summary>The headings of a CSV file, to choose columns from.</summary>
    public List<string> Headings { get; set; } = [];
    public FinanceStatementColumns Columns { get; set; }
    /// <summary>Why it cannot be imported, or empty.</summary>
    public string Problem { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal? Opening { get; set; }
    public decimal? Closing { get; set; }
    public int NewLines { get; set; }
    public int KnownLines { get; set; }
    /// <summary>The first lines.</summary>
    public List<FinanceStatementLineDto> Lines { get; set; } = [];
}

public class FinanceStatementLineDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Reference { get; set; }
    public string Description { get; set; }
    public bool IsOpening { get; set; }
    public Guid? MatchId { get; set; }
    public string Explanation { get; set; }
    public string ExplainedBy { get; set; }
}

public class FinanceBankStatementDto
{
    public Guid Id { get; set; }
    public string FileName { get; set; }
    public FinanceStatementFormat Format { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public decimal Opening { get; set; }
    public decimal Closing { get; set; }
    public int NewLines { get; set; }
    public int KnownLines { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum FinanceBankCandidateKind { LedgerLine, Payment, PaymentRun }

/// <summary>Something in ORYX that could be the same money as a bank line.</summary>
public class FinanceBankCandidateDto
{
    public FinanceBankCandidateKind Kind { get; set; }
    /// <summary>The ledger line, or the payments that are with the bank.</summary>
    public List<Guid> Ids { get; set; } = [];
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; }
    public string Reference { get; set; }
    /// <summary>What agrees, in words.</summary>
    public List<string> Reasons { get; set; } = [];
}

public class FinanceBankLineSuggestionDto
{
    public FinanceStatementLineDto Line { get; set; }
    public List<FinanceBankCandidateDto> Candidates { get; set; } = [];
    /// <summary>One candidate only, and more than the amount agrees.</summary>
    public bool IsCertain { get; set; }
}

public class MatchFinanceBankLinesRequest
{
    public Guid RequestId { get; set; }
    public List<Guid> StatementLineIds { get; set; } = [];
    public List<Guid> EntryLineIds { get; set; } = [];
}

/// <summary>A line of the bank account in the ledger, in the currency of the bank account.</summary>
public class FinanceBankLedgerLineDto
{
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public int EntryNumber { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; }
    public string Reference { get; set; }
    public decimal Amount { get; set; }
}

public enum FinanceBankCostKind { Charge, InterestReceived, InterestPaid }

public class PostFinanceBankCostRequest
{
    public FinanceBankCostKind Kind { get; set; }
    /// <summary>The part of the company it is for, or empty.</summary>
    public Guid? CostCentreId { get; set; }
}

public class RecordFinanceBankTransferRequest
{
    public Guid RequestId { get; set; }
    public Guid FromId { get; set; }
    public Guid ToId { get; set; }
    public DateOnly SentOn { get; set; }
    public decimal SentAmount { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public decimal ReceivedAmount { get; set; }
    public string Reference { get; set; }
}

/// <summary>Money moved between two bank accounts of the company.</summary>
public class FinanceBankTransferDto
{
    /// <summary>The fact that posted the money going out.</summary>
    public Guid Id { get; set; }
    public string From { get; set; }
    public string To { get; set; }
    public DateOnly SentOn { get; set; }
    public decimal SentAmount { get; set; }
    public FinanceOptionDto SentCurrency { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public decimal ReceivedAmount { get; set; }
    public FinanceOptionDto ReceivedCurrency { get; set; }
    public string Reference { get; set; }
    public Guid SentEntryId { get; set; }
    public Guid ReceivedEntryId { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Accepts what ORYX suggests with certainty for these bank lines. Lines that are no longer certain are left alone.</summary>
public class AcceptFinanceBankSuggestionsRequest { public List<Guid> StatementLineIds { get; set; } = []; }

/// <summary>A match of bank lines with ledger lines, to show and to undo.</summary>
public class FinanceBankMatchDto
{
    public Guid Id { get; set; }
    public FinanceBankMatchKind Kind { get; set; }
    public string Why { get; set; }
    public decimal Amount { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string UndoneBy { get; set; }
    public DateTime? UndoneAt { get; set; }
    public string UndoReason { get; set; }
    public List<FinanceStatementLineDto> StatementLines { get; set; } = [];
    public List<FinanceBankLedgerLineDto> LedgerLines { get; set; } = [];
}

/// <summary>
/// The statement of differences on a day, in the currency of the bank account:
/// the ledger, less what the bank does not show yet, plus what the books do not have yet, equals the bank.
/// </summary>
public class FinanceBankReportDto
{
    public Guid BankAccountId { get; set; }
    public string BankAccount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly AsOf { get; set; }
    /// <summary>The last day the statements cover, or empty.</summary>
    public DateOnly? CoveredTo { get; set; }
    public decimal LedgerBalance { get; set; }
    /// <summary>What the bank account is worth in the ledger currency.</summary>
    public decimal LedgerValue { get; set; }
    public decimal StatementBalance { get; set; }
    public decimal NotAtBank { get; set; }
    public decimal NotInBooks { get; set; }
    public bool Agrees { get; set; }
    public List<FinanceBankLedgerLineDto> LedgerOnly { get; set; } = [];
    public List<FinanceStatementLineDto> StatementOnly { get; set; } = [];
    /// <summary>Why it cannot be signed yet, or empty.</summary>
    public string Blocked { get; set; }
}

public class PrepareFinanceBankReconciliationRequest { public DateOnly AsOf { get; set; } public string Note { get; set; } }

public class FinanceBankReconciliationDto
{
    public Guid Id { get; set; }
    public DateOnly AsOf { get; set; }
    public decimal LedgerBalance { get; set; }
    public decimal StatementBalance { get; set; }
    public FinanceReconciliationStatus Status { get; set; }
    public string Note { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public string ReopenReason { get; set; }
    /// <summary>The ledger balance of that day is not what was agreed any more, because an entry was posted later.</summary>
    public bool LedgerChanged { get; set; }
}

public class FinanceCashPositionDto
{
    public DateOnly AsOf { get; set; }
    public List<FinanceCashAccountDto> Accounts { get; set; } = [];
    public List<FinanceCashForecastDto> Currencies { get; set; } = [];
}

public class FinanceCashAccountDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal LedgerBalance { get; set; }
    public decimal? StatementBalance { get; set; }
    public DateOnly? StatementDate { get; set; }
    /// <summary>Approved payments and payments with the bank that are not confirmed.</summary>
    public decimal? PaymentsUnderWay { get; set; }
    /// <summary>The ledger balance less payments under way. Empty when a payment is in a currency without an approved rate.</summary>
    public decimal? Available { get; set; }
    public DateOnly? ReconciledTo { get; set; }
}

/// <summary>What will come in and go out by week, from open bills and invoices only.</summary>
public class FinanceCashForecastDto
{
    public FinanceOptionDto Currency { get; set; }
    public decimal Balance { get; set; }
    /// <summary>Money and credits not matched yet. They are not in the weeks.</summary>
    public decimal NotMatchedFromCustomers { get; set; }
    public decimal NotMatchedWithSuppliers { get; set; }
    /// <summary>Late items are counted in the first week. Customers may not pay them then.</summary>
    public decimal LateFromCustomers { get; set; }
    public decimal LateToSuppliers { get; set; }
    /// <summary>Items due after the last week.</summary>
    public decimal LaterIn { get; set; }
    public decimal LaterOut { get; set; }
    public List<FinanceCashWeekDto> Weeks { get; set; } = [];
}

public class FinanceCashWeekDto
{
    public DateOnly Start { get; set; }
    public decimal In { get; set; }
    /// <summary>Payments approved or with the bank, then other bills by due date.</summary>
    public decimal OutInPayments { get; set; }
    public decimal OutDue { get; set; }
    public decimal Closing { get; set; }
}
