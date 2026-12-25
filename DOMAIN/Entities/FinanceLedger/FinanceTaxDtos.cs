namespace DOMAIN.Entities.FinanceLedger;

public class FinancePackTaxDto
{
    public List<FinancePackTaxCodeDto> Codes { get; set; } = [];
    public List<FinancePackTaxReturnDto> Returns { get; set; } = [];
    public FinancePackIncomeTaxDto IncomeTax { get; set; }
}

public class FinancePackTaxCodeDto
{
    public string Code { get; set; }
    public string Name { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public FinanceTaxTreatment Treatment { get; set; }
    public FinanceTaxRecovery Recovery { get; set; }
    public List<FinanceTaxPart> Parts { get; set; } = [];
    public string Return { get; set; }
    public decimal? YearlyThreshold { get; set; }
    public DateOnly From { get; set; }
    public DateOnly? To { get; set; }
    public string Source { get; set; }
    public DateOnly Checked { get; set; }
    public string Note { get; set; }
}

/// <summary>A monthly return and its rules. Months without a number of days are due on their last day.</summary>
public class FinancePackTaxReturnDto
{
    public string Key { get; set; }
    public string Name { get; set; }
    /// <summary>The day of the next month it is due. Empty is the last day.</summary>
    public int? DueDay { get; set; }
    /// <summary>Months after which tax on a purchase can no longer be claimed.</summary>
    public int? ClaimMonths { get; set; }
    /// <summary>Below this share of taxable sales nothing shared is claimed; above the other everything is. Per cent.</summary>
    public decimal? NothingBelow { get; set; }
    public decimal? AllAbove { get; set; }
    public string Source { get; set; }
}

public class FinancePackIncomeTaxDto
{
    public string GeneralCode { get; set; }
    public List<string> LevyCodes { get; set; } = [];
    public int Instalments { get; set; }
    /// <summary>Months after the last day of the year the return is due.</summary>
    public int ReturnMonths { get; set; }
    /// <summary>Years a loss can be used after its own.</summary>
    public int LossYears { get; set; }
    public string Source { get; set; }
}

public class FinanceTaxCodeDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public int Version { get; set; }
    public string Name { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public FinanceTaxTreatment Treatment { get; set; }
    public FinanceTaxRecovery Recovery { get; set; }
    public List<FinanceTaxPart> Parts { get; set; } = [];
    public string Return { get; set; }
    public decimal? YearlyThreshold { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public string Source { get; set; }
    public DateOnly SourceDate { get; set; }
    public string Note { get; set; }
    public string Pack { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceTaxCodeRequest
{
    public string Code { get; set; }
    public string Name { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public FinanceTaxTreatment Treatment { get; set; }
    public FinanceTaxRecovery Recovery { get; set; }
    public List<FinanceTaxPart> Parts { get; set; } = [];
    public string Return { get; set; }
    public decimal? YearlyThreshold { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public string Source { get; set; }
    public DateOnly SourceDate { get; set; }
    public string Note { get; set; }
}

/// <summary>Asks what tax a line has. Nothing is saved.</summary>
public class FinanceTaxQuoteRequest
{
    public string Code { get; set; }
    public decimal Base { get; set; }
    public Guid CurrencyId { get; set; }
    public DateOnly Date { get; set; }
    public Guid? PartyId { get; set; }
    public List<FinanceTaxAssessed> Assessed { get; set; } = [];
}

/// <summary>The tax on one line. Preview, not checked by a tax adviser.</summary>
public class FinanceTaxQuoteDto
{
    public string Notice { get; set; }
    public string Code { get; set; }
    public int CodeVersion { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public FinanceTaxTreatment Treatment { get; set; }
    public List<FinanceTaxQuotePartDto> Parts { get; set; } = [];
    public decimal Base { get; set; }
    public decimal Tax { get; set; }
    /// <summary>What can be claimed back, before a shared part is worked out in the return, and what is a cost.</summary>
    public decimal Claimable { get; set; }
    public decimal Cost { get; set; }
    /// <summary>What the other side is billed, or paid after withholding.</summary>
    public decimal Total { get; set; }
    /// <summary>Why nothing is withheld, when that is so.</summary>
    public string Explanation { get; set; }
}

public class FinanceTaxQuotePartDto
{
    public string Name { get; set; }
    public decimal? Rate { get; set; }
    public decimal Base { get; set; }
    public decimal Amount { get; set; }
    public decimal TaxCurrencyAmount { get; set; }
    public bool Claimable { get; set; }
}

/// <summary>A purchase, sale or import with tax, entered by hand. Another person approves its entry.</summary>
public class CreateFinanceTaxDocumentRequest
{
    public Guid RequestId { get; set; }
    public string Code { get; set; }
    public DateOnly Date { get; set; }
    public Guid? PartyId { get; set; }
    public string Document { get; set; }
    public decimal Base { get; set; }
    public Guid CurrencyId { get; set; }
    /// <summary>Takes the value before tax: an expense or stock account for a purchase, an income account for a sale. Not used for an import.</summary>
    public Guid? AccountId { get; set; }
    public List<FinanceTaxAssessed> Assessed { get; set; } = [];
    public bool Credit { get; set; }
    public string Evidence { get; set; }
    public string Reason { get; set; }
}

public class FinanceTaxReturnChoiceDto { public string Key { get; set; } public string Name { get; set; } }

/// <summary>What the tax accounts hold on a day, and what they are made of. The two always agree.</summary>
public class FinanceTaxReportDto
{
    public string Notice { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto LedgerCurrency { get; set; }
    public FinanceOptionDto TaxCurrency { get; set; }
    public List<FinanceTaxAccountDto> Accounts { get; set; } = [];
    public List<FinanceTaxTotalDto> Totals { get; set; } = [];
    /// <summary>Sales in the ledger in the period, and how many of them no tax code explains.</summary>
    public decimal SalesInLedger { get; set; }
    public decimal SalesWithoutCode { get; set; }
}

public class FinanceTaxAccountDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountRole Use { get; set; }
    /// <summary>Balance in the ledger: above zero is a debit.</summary>
    public decimal Ledger { get; set; }
    /// <summary>Tax lines not in an approved return yet, what returns, payments and income tax moved, and entries by hand without a tax code.</summary>
    public decimal TaxLines { get; set; }
    public decimal Settled { get; set; }
    public decimal ByHand { get; set; }
    public bool Agrees { get; set; }
}

public class FinanceTaxTotalDto
{
    public string Return { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public FinanceTaxTreatment Treatment { get; set; }
    public string Part { get; set; }
    public decimal? Rate { get; set; }
    public bool Claimable { get; set; }
    public int Documents { get; set; }
    public decimal TaxBase { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LedgerBase { get; set; }
    public decimal LedgerAmount { get; set; }
}

public class FinanceTaxLineDto
{
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public int? EntryNumber { get; set; }
    public DateOnly Date { get; set; }
    public string Code { get; set; }
    public string CodeName { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public string Part { get; set; }
    public decimal? Rate { get; set; }
    public Guid? PartyId { get; set; }
    public string Party { get; set; }
    public string TaxNumber { get; set; }
    public string Document { get; set; }
    public string Reason { get; set; }
    public decimal Base { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; }
    public decimal TaxBase { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LedgerAmount { get; set; }
    public string Evidence { get; set; }
    public DateOnly? EvidenceDate { get; set; }
    public bool InReturn { get; set; }
    public bool Reversed { get; set; }
    /// <summary>The last day a purchase tax can be claimed.</summary>
    public DateOnly? ClaimBy { get; set; }
}

/// <summary>Which tax lines to list.</summary>
public enum FinanceTaxLineView { All, MissingProof, CertificatesToIssue, CertificatesIssued, CertificatesAwaited, CertificatesReceived }

public class SetFinanceTaxEvidenceRequest { public string Evidence { get; set; } public DateOnly Date { get; set; } }

/// <summary>A certificate for tax kept back from a supplier.</summary>
public class IssueFinanceTaxCertificateRequest { public DateOnly Date { get; set; } }

public class PrepareFinanceTaxReturnRequest
{
    public Guid RequestId { get; set; }
    public string Return { get; set; }
    /// <summary>Any day of the month it is for.</summary>
    public DateOnly Month { get; set; }
    /// <summary>The day the settling entry is dated. Not before the last day of the period.</summary>
    public DateOnly EntryDate { get; set; }
}

public class FinanceTaxReturnFigures
{
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Due { get; set; }
    public decimal Charged { get; set; }
    public decimal Claimed { get; set; }
    public decimal Withheld { get; set; }
    public decimal Lost { get; set; }
    public decimal Expired { get; set; }
    public decimal TaxableSales { get; set; }
    public decimal AllSales { get; set; }
}

public class FinanceTaxReturnDto : FinanceTaxReturnFigures
{
    public Guid Id { get; set; }
    public string Return { get; set; }
    public string Name { get; set; }
    public string Notice { get; set; }
    public FinanceDecision Status { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    /// <summary>What must be paid once credit from earlier returns is used.</summary>
    public decimal Payable { get; set; }
    public decimal Paid { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
    public string FiledReference { get; set; }
    public DateOnly? FiledOn { get; set; }
}

/// <summary>What a return would hold now, and what stays out of it.</summary>
public class FinanceTaxReturnPreviewDto : FinanceTaxReturnFigures
{
    public string Return { get; set; }
    public string Name { get; set; }
    public string Notice { get; set; }
    public int LineCount { get; set; }
    public int WithoutInvoice { get; set; }
    public decimal WithoutInvoiceAmount { get; set; }
    public List<FinanceTaxTotalDto> Totals { get; set; } = [];
}

public class RecordFinanceTaxFilingRequest { public string Reference { get; set; } public DateOnly Date { get; set; } }

public class CreateFinanceTaxPaymentRequest
{
    public Guid RequestId { get; set; }
    public FinanceTaxPaymentKind Kind { get; set; }
    public Guid? ReturnId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>In the tax currency.</summary>
    public decimal Amount { get; set; }
    public string Reference { get; set; }
}

public class FinanceTaxPaymentDto
{
    public Guid Id { get; set; }
    public FinanceTaxPaymentKind Kind { get; set; }
    public string Return { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Reference { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
}

public class FinanceTaxPartyDto
{
    public Guid PartyId { get; set; }
    public string Name { get; set; }
    public string TaxNumber { get; set; }
    public string ExemptionReference { get; set; }
    public DateOnly? ExemptUntil { get; set; }
    public int Version { get; set; }
}

public class EditFinanceTaxPartyRequest
{
    public string TaxNumber { get; set; }
    public string ExemptionReference { get; set; }
    public DateOnly? ExemptUntil { get; set; }
    public int Version { get; set; }
}

public class FinanceTaxAccountLabelDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceTaxLabel? Label { get; set; }
}

public class SetFinanceTaxAccountLabelRequest { public FinanceTaxLabel Label { get; set; } }

public class PrepareFinanceIncomeTaxRequest
{
    public Guid RequestId { get; set; }
    public FinanceIncomeTaxKind Kind { get; set; }
    /// <summary>The last day it covers, inside a financial year of the company.</summary>
    public DateOnly ToDate { get; set; }
    public FinanceIncomeTaxInput Input { get; set; } = new();
}

public class FinanceIncomeTaxPaperDto
{
    public Guid Id { get; set; }
    public string Notice { get; set; }
    public FinanceIncomeTaxKind Kind { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public FinanceIncomeTaxInput Input { get; set; }
    public FinanceIncomeTaxResult Result { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public FinanceDecision Status { get; set; }
    /// <summary>The books changed since it was made.</summary>
    public bool OutOfDate { get; set; }
    /// <summary>Accounts with movement that nobody decided how to treat. It cannot be approved with any.</summary>
    public List<string> AccountsWithoutLabel { get; set; } = [];
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public enum FinanceTaxDueKind { Return, Instalment, IncomeTaxReturn }

/// <summary>A day something is due at the tax office.</summary>
public class FinanceTaxDueDto
{
    public FinanceTaxDueKind Kind { get; set; }
    public string Name { get; set; }
    public DateOnly DueDate { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    /// <summary>In the tax currency, when it is known.</summary>
    public decimal? Amount { get; set; }
    public bool Done { get; set; }
    public bool Late { get; set; }
}
