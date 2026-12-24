using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a tax code is for. It decides the account and the side.</summary>
public enum FinanceTaxKind
{
    /// <summary>Charged to a customer and owed to the tax office.</summary>
    Sale,
    /// <summary>Charged by a supplier.</summary>
    Purchase,
    /// <summary>Assessed on goods or services from abroad and owed to customs or the tax office, not to the supplier.</summary>
    Import,
    /// <summary>Kept back when a supplier is paid, and owed to the tax office for them.</summary>
    WithheldFromSupplier,
    /// <summary>Kept back by a customer who pays. It lowers the company's own tax once the certificate is here.</summary>
    WithheldByCustomer,
    /// <summary>Worked out on the profit of a year.</summary>
    Profit,
}

public enum FinanceTaxTreatment { Taxable, ZeroRated, Exempt }

/// <summary>How much of the tax on a purchase can be claimed back.</summary>
public enum FinanceTaxRecovery
{
    Full,
    None,
    /// <summary>Used for taxable and exempt sales. The return works out the share that can be claimed.</summary>
    Shared,
}

/// <summary>
/// One version of a tax code, from a date. The country pack brings it, waiting for approval; a decided version never changes and a
/// new rate is the next version. No rate is ever written in code.
/// </summary>
public class FinanceTaxCode
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(40)] public string Code { get; set; }
    public int Version { get; set; }
    [Required, StringLength(120)] public string Name { get; set; }
    public FinanceTaxKind Kind { get; set; }
    public FinanceTaxTreatment Treatment { get; set; }
    public FinanceTaxRecovery Recovery { get; set; }
    public List<FinanceTaxPart> Parts { get; set; } = [];
    /// <summary>The return its amounts belong to, as named in the country pack. Empty when it is in none.</summary>
    [StringLength(40)] public string Return { get; set; }
    /// <summary>Withholding starts when what was paid to one name in a calendar year is above this, in the tax currency.</summary>
    public decimal? YearlyThreshold { get; set; }
    public DateOnly FromDate { get; set; }
    /// <summary>The last day the law gives for it. Empty when it has none.</summary>
    public DateOnly? ToDate { get; set; }
    [Required, StringLength(500)] public string Source { get; set; }
    /// <summary>The day the source was read.</summary>
    public DateOnly SourceDate { get; set; }
    /// <summary>What is still open about it, such as two sources that disagree.</summary>
    [StringLength(500)] public string Note { get; set; }
    /// <summary>The country pack it came from, such as "ghana-v3". Empty when a person entered it.</summary>
    [StringLength(60)] public string Pack { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>One tax or levy inside a code. Each is worked out, posted and reported by itself.</summary>
public class FinanceTaxPart
{
    public string Name { get; set; }
    /// <summary>Per cent. Empty when only an assessment can say the amount, such as import duty by tariff heading.</summary>
    public decimal? Rate { get; set; }
    /// <summary>Earlier parts that are added to the value before the rate is applied.</summary>
    public List<string> On { get; set; } = [];
    /// <summary>It can never be claimed back, whatever the code says.</summary>
    public bool NeverClaimed { get; set; }
}

/// <summary>Asks for tax on a fact. ORYX works out the amounts from the code approved for the day.</summary>
public class FinanceEventTax
{
    public string Code { get; set; }
    /// <summary>The value the tax is worked out on, before tax.</summary>
    public decimal Base { get; set; }
    public Guid CurrencyId { get; set; }
    /// <summary>Amounts on an official assessment or on the document itself. They replace what ORYX would work out.</summary>
    public List<FinanceTaxAssessed> Assessed { get; set; } = [];
    /// <summary>A credit note or a return: every amount goes the other way.</summary>
    public bool Credit { get; set; }
    /// <summary>The number of the tax invoice, or of the certificate a customer gave.</summary>
    public string Evidence { get; set; }
    /// <summary>The value of the fact already holds the part that cannot be claimed, so that part is noted and not posted again.</summary>
    public bool CostInValue { get; set; }
    /// <summary>Why this treatment applies, such as the tariff heading or the proof of export.</summary>
    public string Reason { get; set; }
}

public class FinanceTaxAssessed { public string Part { get; set; } public decimal Amount { get; set; } }

/// <summary>
/// What one entry says about one tax. Its ledger amount is one posted line of a tax account, so a tax report and the account
/// are the same figures. It never changes; a reversal adds the opposite. Only the proof can be added, once.
/// </summary>
public class FinanceTaxLine
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    /// <summary>The line on the tax account. Empty when nothing is posted: a rate of zero, or cost that is inside the value.</summary>
    public Guid? EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    public Guid CodeId { get; set; }
    public FinanceTaxCode Code { get; set; }
    [Required, StringLength(60)] public string Part { get; set; }
    public decimal? Rate { get; set; }
    /// <summary>False for tax that is a cost. Tax on a shared purchase starts as claimable and its return takes the lost share off.</summary>
    public bool Claimable { get; set; }
    public Guid CurrencyId { get; set; }
    /// <summary>As on the document. Below zero for a credit or a reversal.</summary>
    public decimal Base { get; set; }
    public decimal Amount { get; set; }
    public decimal LedgerBase { get; set; }
    public decimal LedgerAmount { get; set; }
    /// <summary>In the tax currency: the amounts a return is made of.</summary>
    public decimal TaxBase { get; set; }
    public decimal TaxAmount { get; set; }
    /// <summary>Two parts of one document share this, so its value is counted once.</summary>
    public Guid DocumentId { get; set; }
    public Guid? PartyId { get; set; }
    public FinanceParty Party { get; set; }
    [StringLength(100)] public string Document { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    /// <summary>The number of the tax invoice or of the certificate, the day it was entered or given, and by whom.</summary>
    [StringLength(100)] public string Evidence { get; set; }
    public DateOnly? EvidenceDate { get; set; }
    public Guid? EvidenceById { get; set; }
    public User EvidenceBy { get; set; }
    /// <summary>The reversed line this one takes back.</summary>
    public Guid? ReversesLineId { get; set; }
}

/// <summary>
/// One return for one tax period. Approving it posts the entry that moves its lines to what is due, and locks the period: no tax of
/// this return can be posted in it afterwards. ORYX sends nothing to a tax office; a person files it and notes the receipt.
/// </summary>
public class FinanceTaxReturn
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    [Required, StringLength(40)] public string Return { get; set; }
    [Required, StringLength(120)] public string Name { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>In the tax currency. Below zero when the tax office owes the company.</summary>
    public decimal Due { get; set; }
    public decimal Charged { get; set; }
    public decimal Claimed { get; set; }
    public decimal Withheld { get; set; }
    /// <summary>Shared tax that cannot be claimed, and tax whose time to claim ended.</summary>
    public decimal Lost { get; set; }
    public decimal Expired { get; set; }
    public decimal TaxableSales { get; set; }
    public decimal AllSales { get; set; }
    /// <summary>Lines are only ever added, so another number at approval means the books changed.</summary>
    public int LineCount { get; set; }
    /// <summary>The settling entry. Empty for a return with nothing in it.</summary>
    public Guid? EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    /// <summary>The receipt of the tax office, noted by the person who filed it there.</summary>
    [StringLength(100)] public string FiledReference { get; set; }
    public DateOnly? FiledOn { get; set; }
    public Guid? FiledById { get; set; }
    public List<FinanceTaxReturnLine> Lines { get; set; } = [];
}

/// <summary>Saved at approval. A tax line is taken once only, so nothing is claimed or paid twice.</summary>
public class FinanceTaxReturnLine
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? ReturnId { get; set; }
    public FinanceTaxReturn Return { get; set; }
    /// <summary>The income tax calculation that took a certificate, when no return did.</summary>
    public Guid? PaperId { get; set; }
    public FinanceIncomeTaxPaper Paper { get; set; }
    public Guid TaxLineId { get; set; }
    public FinanceTaxLine TaxLine { get; set; }
}

public enum FinanceTaxPaymentKind
{
    /// <summary>For a return.</summary>
    Return,
    /// <summary>Assessed on an import, not part of a return.</summary>
    Import,
    /// <summary>Income tax paid during the year.</summary>
    Instalment,
    /// <summary>What was left of the income tax of a year.</summary>
    IncomeTax,
}

/// <summary>Money paid to the tax office. ORYX moves no money: a person paid at the bank and records it, and another approves the entry.</summary>
public class FinanceTaxPayment
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceTaxPaymentKind Kind { get; set; }
    public Guid? ReturnId { get; set; }
    public FinanceTaxReturn Return { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    /// <summary>In the tax currency.</summary>
    public decimal Amount { get; set; }
    /// <summary>What it took from the account of what was due.</summary>
    public decimal LedgerAmount { get; set; }
    [Required, StringLength(100)] public string Reference { get; set; }
}

/// <summary>What the tax office knows about a customer or a supplier.</summary>
public class FinanceTaxParty
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    [StringLength(50)] public string TaxNumber { get; set; }
    /// <summary>A certificate that frees this name from withholding, and its last day.</summary>
    [StringLength(100)] public string ExemptionReference { get; set; }
    public DateOnly? ExemptUntil { get; set; }
    public int Version { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid UpdatedById { get; set; }
}

public enum FinanceTaxLabel
{
    /// <summary>In the profit for tax as in the books.</summary>
    Counts,
    /// <summary>Taken out of the profit for tax, such as depreciation or a gift.</summary>
    LeftOut,
}

/// <summary>How the income tax calculation treats one income or expense account. An account without a label needs a decision.</summary>
public class FinanceTaxAccountLabel
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public FinanceTaxLabel Label { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid UpdatedById { get; set; }
}

public enum FinanceIncomeTaxKind { Estimate, Final }

/// <summary>The income tax calculation of one year. An approved one never changes; a later one posts only the difference.</summary>
public class FinanceIncomeTaxPaper
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public FinanceIncomeTaxKind Kind { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public FinanceIncomeTaxInput Input { get; set; }
    public FinanceIncomeTaxResult Result { get; set; }
    public Guid? EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What a person adds to the books to get the income tax. Amounts are in the ledger currency unless they say otherwise.</summary>
public class FinanceIncomeTaxInput
{
    /// <summary>Profit still expected in the rest of the year. Only for an estimate.</summary>
    public decimal ExpectedProfit { get; set; }
    public List<FinanceIncomeTaxAdjustment> Adjustments { get; set; } = [];
    /// <summary>The code for all income that is not in a share.</summary>
    public string GeneralCode { get; set; }
    public List<FinanceIncomeTaxShare> Shares { get; set; } = [];
    public List<FinanceIncomeTaxLoss> Losses { get; set; } = [];
    /// <summary>Codes worked out on the profit before tax, not on the income for tax.</summary>
    public List<string> LevyCodes { get; set; } = [];
    public List<FinanceIncomeTaxDifference> Differences { get; set; } = [];
    /// <summary>The rate used for deferred tax. Empty takes the general code on the last day.</summary>
    public string DeferredCode { get; set; }
    /// <summary>Why a deferred tax asset is probable. Needed when the result is an asset.</summary>
    public string DeferredAssetReason { get; set; }
}

/// <summary>Above zero raises the income for tax.</summary>
public class FinanceIncomeTaxAdjustment { public string Name { get; set; } public decimal Amount { get; set; } public bool Permanent { get; set; } public string Reason { get; set; } }

/// <summary>Income taxed by another code, with the proof for it.</summary>
public class FinanceIncomeTaxShare { public string Code { get; set; } public decimal Amount { get; set; } public string Proof { get; set; } }

public class FinanceIncomeTaxLoss { public int Year { get; set; } public decimal Available { get; set; } public decimal Used { get; set; } }

/// <summary>Something that is worth another amount in the books than for tax. The tax value may be in the tax currency.</summary>
public class FinanceIncomeTaxDifference
{
    public string Name { get; set; }
    public bool Liability { get; set; }
    public decimal BookValue { get; set; }
    public decimal TaxValue { get; set; }
    public bool InTaxCurrency { get; set; }
}

public class FinanceIncomeTaxResult
{
    public decimal ProfitBeforeTax { get; set; }
    public decimal LeftOut { get; set; }
    public decimal Adjustments { get; set; }
    public decimal LossesUsed { get; set; }
    public decimal Chargeable { get; set; }
    public List<FinanceIncomeTaxLine> Taxes { get; set; } = [];
    public List<FinanceIncomeTaxLine> Levies { get; set; } = [];
    public decimal IncomeTax { get; set; }
    public decimal Levy { get; set; }
    public List<FinanceIncomeTaxLine> Deferred { get; set; } = [];
    /// <summary>Deferred tax owed on the last day. Below zero is an asset.</summary>
    public decimal DeferredTax { get; set; }
    public decimal DeferredBefore { get; set; }
    /// <summary>What earlier approved calculations of the year already posted.</summary>
    public decimal AlreadyPosted { get; set; }
    public decimal PaidInAdvance { get; set; }
    /// <summary>Tax customers withheld, with a certificate and without one. Only the first is taken off.</summary>
    public decimal ProvenCertificates { get; set; }
    public decimal UnprovenCertificates { get; set; }
    public decimal StillToPay { get; set; }
    /// <summary>The income tax of the year in the tax currency, by the rate of the last day.</summary>
    public decimal IncomeTaxInTaxCurrency { get; set; }
    public List<FinanceIncomeTaxLine> WhyNotGeneralRate { get; set; } = [];
}

public class FinanceIncomeTaxLine { public string Name { get; set; } public decimal Base { get; set; } public decimal? Rate { get; set; } public decimal Amount { get; set; } }
