using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// A set of books. Every other finance ledger record names its company. These records do not extend BaseEntity: ledger
/// rows are never soft-deleted, and a deleted-row filter would hide that something is missing.
/// </summary>
public class FinanceCompany
{
    public Guid Id { get; set; }
    [Required, StringLength(200)] public string LegalName { get; set; }
    public FinanceCompanyKind Kind { get; set; }
    public Guid LedgerCurrencyId { get; set; }
    public Currency LedgerCurrency { get; set; }
    /// <summary>Decimals of the ledger currency. Every ledger amount is rounded to it once, when the line is written.</summary>
    public int LedgerDecimals { get; set; } = 2;
    /// <summary>How many days an approved exchange rate may be used after its date.</summary>
    public int RateMaxAgeDays { get; set; } = 7;
    /// <summary>How the books value stock that leaves. It is fixed once goods have moved.</summary>
    public FinanceStockCostMethod StockCostMethod { get; set; }
    /// <summary>The number the last posted entry took.</summary>
    public int LastEntryNumber { get; set; }
    [StringLength(500)] public string Address { get; set; }
    [StringLength(50)] public string TaxNumber { get; set; }
    /// <summary>The usual currency of sales invoices, and the currency tax is worked out in. Empty until chosen in setup.</summary>
    public Guid? InvoiceCurrencyId { get; set; }
    public Currency InvoiceCurrency { get; set; }
    public Guid? TaxCurrencyId { get; set; }
    public Currency TaxCurrency { get; set; }
    /// <summary>The setup packs used and the version applied. A newer version is offered, never applied by itself.</summary>
    [StringLength(50)] public string CountryPack { get; set; }
    public int? CountryPackVersion { get; set; }
    [StringLength(50)] public string IndustryPack { get; set; }
    public int? IndustryPackVersion { get; set; }
    /// <summary>Counts changes to the settings, so two people do not overwrite each other. Posting entries does not change it.</summary>
    public int Version { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public List<FinanceCompanyMember> Members { get; set; } = [];
    public List<FinancePeriod> Periods { get; set; } = [];
}

public enum FinanceCompanyKind { Practice, Official }

/// <summary>A person allowed into one company's books. The permission key says what they may do there.</summary>
public class FinanceCompanyMember
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
}

public class FinancePeriod
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The year the financial year starts in.</summary>
    public int Year { get; set; }
    public int Number { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinancePeriodStatus Status { get; set; }
}

public enum FinancePeriodStatus { Open, Closing, Closed }

public class FinanceAccount
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(20)] public string Number { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    /// <summary>What the account is for, so posting rules never name an account number. One account per role.</summary>
    public FinanceAccountRole? Role { get; set; }
    /// <summary>Where the account appears in the statements. Empty means nobody chose yet; the statements then show it apart.</summary>
    public FinanceStatementGroup? Group { get; set; }
    /// <summary>
    /// Whose balances the account holds: customers, suppliers, other creditors or claims on suppliers. Each posted line is then
    /// an open item. It follows the use, but stays when an account with history loses that use or closes, so ageing on an
    /// earlier day still agrees with the account.
    /// </summary>
    public FinanceAccountRole? Control { get; set; }
    /// <summary>Which stock the account holds: quarantine, materials, in progress or finished. It stays with history like <see cref="Control"/>.</summary>
    public FinanceAccountRole? Stock { get; set; }
    /// <summary>An entry made by hand must name a cost centre on this account.</summary>
    public bool NeedsCostCentre { get; set; }
    /// <summary>Which register keeps the details of the account: petty cash or prepaid costs. It stays with history like <see cref="Control"/>.</summary>
    public FinanceAccountRole? Register { get; set; }
    /// <summary>Which balance with group companies the account holds: investments, owed by them or owed to them. It stays with history like <see cref="Control"/>.</summary>
    public FinanceAccountRole? Internal { get; set; }
    /// <summary>Which balance of loans and trade finance the account holds. It stays with history like <see cref="Control"/>.</summary>
    public FinanceAccountRole? Funding { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
    public int Version { get; set; }
}

public enum FinanceAccountType { Asset, Liability, Equity, Income, Expense }

/// <summary>The parts of the balance sheet, then of the profit and loss in the groups of IFRS 18.</summary>
public enum FinanceStatementGroup
{
    NonCurrentAssets, CurrentAssets, Equity, NonCurrentLiabilities, CurrentLiabilities,
    Revenue, CostOfSales, OtherOperatingIncome, OperatingExpenses, Investing, Financing, IncomeTax,
}

public enum FinanceAccountRole
{
    Bank, Customers, Suppliers, OtherCreditors, SupplierClaims, GoodsReceivedNotInvoiced, QuarantineStock, RawStock,
    WorkInProgress, FinishedStock, LabourPool, OverheadPool, Equity, Revenue, CostOfSales, QualityLoss,
    UnabsorbedOverhead, ExchangeDifference,
    /// <summary>What open balances in other currencies gained or lost by the last day of a month, beside the accounts they belong to.</summary>
    ReceivablesRevaluation = 25, PayablesRevaluation = 26, MoneyRevaluation = 27, UnrealisedExchange = 28, RetainedEarnings = 29,
    ClaimableTax = 35, TaxOnSales, TaxWithheldByCustomers, TaxWithheldFromSuppliers, TaxDue, IncomeTaxPayable, IncomeTaxPaidInAdvance, DeferredTax, IncomeTaxExpense,
    TaxNotClaimable,
    // Payments and bank.
    BankCharges = 45, BankInterestReceived = 46, BankInterestPaid = 47, MoneyBetweenAccounts = 48,
    StaffClaims = 75, StaffAdvances = 76, PettyCash = 77, PrepaidCosts = 78,
    /// <summary>No account has this use. In a posting rule it means the account the document names, such as that of an expense type or a project.</summary>
    NamedAccount = 79,
    AssetCost = 55, AccumulatedDepreciation, IntangibleAssets, RightOfUseAssets, LeaseLiabilities, RevaluationReserve, DepreciationExpense, AssetGainsAndLosses, LeaseInterest, LeaseRent,
    // Payroll. All but the last three hold open items: what is owed to staff and to each body, and what staff owe.
    NetPayOwed = 80, StaffIncomeTax = 81, SocialSecurity = 82, SecondPension = 83, ThirdPension = 84, OtherPayDeductions = 85, StaffLoans = 86,
    LeaveOwed = 87, EndOfServiceOwed = 88, StaffCosts = 89,
    // Between companies of a group.
    GroupInvestments = 90, OwedByGroup = 91, OwedToGroup = 92, GroupIncome = 93, GroupCosts = 94,
    // Loans and trade finance.
    LoansAfterYear = 65, LoansWithinYear = 66, InterestPayable = 67, LoanCosts = 68, LoanFeesToSpread = 69, BankFees = 70, MarginDeposits = 71,
    AcceptedBills = 72, ImportFinance = 73, GuaranteesCalled = 74,
    SupplierRebates = 95, SupplierRebateClaims = 96,
    // Credit and collections: what is expected to be lost on customers, what that costs, and what came back after a write-off.
    ExpectedLossAllowance = 100, ExpectedLosses = 101, RecoveredLosses = 102,
}

/// <summary>One unit of the base currency equals <see cref="Rate"/> units of the quote currency from <see cref="Date"/>.</summary>
public class FinanceRate
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid BaseCurrencyId { get; set; }
    public Currency BaseCurrency { get; set; }
    public Guid QuoteCurrencyId { get; set; }
    public Currency QuoteCurrency { get; set; }
    public decimal Rate { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(200)] public string Source { get; set; }
    /// <summary>An invented rate that came with the sample story of a practice company. It has no approver.</summary>
    public bool IsSample { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceDecision { AwaitingApproval, Approved, Rejected }

/// <summary>
/// An entry waits for approval, then is posted or rejected. After that decision the database refuses any change to it or
/// its lines; a posted entry is corrected by a second entry that reverses it.
/// </summary>
public class FinanceEntry
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Set by the client, so sending the same form twice makes one entry.</summary>
    public Guid RequestId { get; set; }
    /// <summary>Given when posted.</summary>
    public int? Number { get; set; }
    public DateOnly Date { get; set; }
    public Guid PeriodId { get; set; }
    public FinancePeriod Period { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public FinanceEntryStatus Status { get; set; }
    public FinanceEntryKind Kind { get; set; }
    public Guid? ReversesEntryId { get; set; }
    public FinanceEntry ReversesEntry { get; set; }
    /// <summary>The fact and the rule behind an entry ORYX wrote by itself. The approved rule stands in for a second person.</summary>
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
    public Guid? RuleId { get; set; }
    public FinancePostingRule Rule { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    public List<FinanceEntryLine> Lines { get; set; } = [];
}

/// <summary>A year transfer moves the profit of a finished year to retained earnings. It is no income or cost, so the profit and loss leaves it out.</summary>
public enum FinanceEntryKind { Ordinary, YearTransfer }

public enum FinanceEntryStatus { AwaitingApproval, Posted, Rejected }

public class FinanceEntryLine
{
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public int Order { get; set; }
    public Guid AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    /// <summary>Ledger currency. Exactly one of the two sides is above zero.</summary>
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    /// <summary>The amount as written on the document, in its own currency.</summary>
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal CurrencyAmount { get; set; }
    /// <summary>The approved rate used. Empty when the line is already in the ledger currency.</summary>
    public Guid? RateId { get; set; }
    public FinanceRate Rate { get; set; }
    [StringLength(300)] public string Note { get; set; }
    /// <summary>Who owes or is owed, on an account that holds such balances. The line is then an open item until it is matched.</summary>
    public Guid? PartyId { get; set; }
    public FinanceParty Party { get; set; }
    /// <summary>The number on the legal document, as the other side knows it.</summary>
    [StringLength(100)] public string Document { get; set; }
    /// <summary>When a bill or an invoice must be paid. Empty on money and credits.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>The part of the company the amount belongs to. Empty means nobody said.</summary>
    public Guid? CostCentreId { get; set; }
    public FinanceCostCentre CostCentre { get; set; }
}
