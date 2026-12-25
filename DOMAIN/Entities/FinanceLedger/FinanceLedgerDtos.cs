namespace DOMAIN.Entities.FinanceLedger;

public class FinanceOptionDto { public Guid Id { get; set; } public string Name { get; set; } public string Symbol { get; set; } }

public class FinanceCompanyDto
{
    public Guid Id { get; set; }
    public string LegalName { get; set; }
    public FinanceCompanyKind Kind { get; set; }
    public FinanceOptionDto LedgerCurrency { get; set; }
    public int LedgerDecimals { get; set; }
    public int RateMaxAgeDays { get; set; }
    public FinanceStockCostMethod StockCostMethod { get; set; }
    /// <summary>Goods have moved, so the cost method can no longer change.</summary>
    public bool StockCostMethodFixed { get; set; }
    public string Address { get; set; }
    public string TaxNumber { get; set; }
    public FinanceOptionDto InvoiceCurrency { get; set; }
    public FinanceOptionDto TaxCurrency { get; set; }
    public string CountryPack { get; set; }
    public int? CountryPackVersion { get; set; }
    public string IndustryPack { get; set; }
    public int? IndustryPackVersion { get; set; }
    public int Version { get; set; }
    public DateOnly FirstDate { get; set; }
    public DateOnly LastDate { get; set; }
    public List<FinancePeriodDto> Periods { get; set; } = [];
}

public class FinancePeriodDto
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public int Number { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinancePeriodStatus Status { get; set; }
}

public class CreateFinanceCompanyRequest
{
    public string LegalName { get; set; }
    public Guid LedgerCurrencyId { get; set; }
    public FinanceCompanyKind Kind { get; set; }
    /// <summary>First day of the first financial year. Twelve monthly periods are made from it.</summary>
    public DateOnly YearStart { get; set; }
    /// <summary>Keys of the setup packs to start from. Leave one out to begin without its accounts.</summary>
    public string CountryPack { get; set; }
    public string IndustryPack { get; set; }
}

public class EditFinanceCompanySettingsRequest
{
    public string LegalName { get; set; }
    public string Address { get; set; }
    public string TaxNumber { get; set; }
    public Guid? InvoiceCurrencyId { get; set; }
    public Guid? TaxCurrencyId { get; set; }
    public int RateMaxAgeDays { get; set; }
    /// <summary>Empty leaves it as it is.</summary>
    public FinanceStockCostMethod? StockCostMethod { get; set; }
    public int Version { get; set; }
}

public enum FinancePackKind { Country, Industry }

/// <summary>A setup pack: a data file that never changes after release. A correction is a new version.</summary>
public class FinancePackDto
{
    public string Key { get; set; }
    public int Version { get; set; }
    public FinancePackKind Kind { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public List<string> Notes { get; set; } = [];
    public List<string> Sources { get; set; } = [];
    /// <summary>The adviser who checked this version. Empty means nobody has.</summary>
    public string ReviewedBy { get; set; }
    public List<FinancePackAccountDto> Accounts { get; set; } = [];
    public List<FinancePackRuleDto> Rules { get; set; } = [];
    /// <summary>Tax codes with their rates, the returns and the income tax calendar. Only a country pack has them.</summary>
    public FinancePackTaxDto Tax { get; set; }
}

public class FinancePackAccountDto
{
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceAccountRole? Role { get; set; }
    public FinanceStatementGroup? Group { get; set; }
}

public class ApplyFinancePackRequest { public string Key { get; set; } public int PackVersion { get; set; } public int Version { get; set; } }

/// <summary>What applying a pack would do. It adds accounts and gives a place in the statements to those without one.</summary>
public class FinancePackChangeDto
{
    public List<FinancePackAccountDto> Added { get; set; } = [];
    public List<FinancePackSkippedDto> Skipped { get; set; } = [];
    /// <summary>Kinds of fact that get their first posting rule. A kind the company already has a rule for keeps it.</summary>
    public List<FinanceEventType> RulesAdded { get; set; } = [];
    /// <summary>Kinds of fact whose rule came from an earlier version of this pack and gets the newer one.</summary>
    public List<FinanceEventType> RulesUpdated { get; set; } = [];
    /// <summary>Accounts the company has under the same number and type, without a place in the statements, that get the one of the pack.</summary>
    public List<FinancePackAccountDto> Grouped { get; set; } = [];
    /// <summary>Accounts the company has under the same number and type, without a use, that get the one of the pack.</summary>
    public List<FinancePackAccountDto> UsesGiven { get; set; } = [];
    /// <summary>Tax codes that are new or have a newer version. Each waits until another person approves it.</summary>
    public List<string> TaxCodes { get; set; } = [];
}

public class FinancePackSkippedDto { public string Number { get; set; } public string Name { get; set; } public string Reason { get; set; } }

public enum FinanceCheckState { Ready, Attention, Missing }

public class FinanceReadinessDto
{
    /// <summary>Nothing is missing. Points that only need attention do not stop the start.</summary>
    public bool Ready { get; set; }
    public List<FinanceCheckDto> Checks { get; set; } = [];
}

public class FinanceCheckDto
{
    public FinanceCheckCode Code { get; set; }
    public FinanceCheckState State { get; set; }
    public string Detail { get; set; }
}

public enum FinanceCheckCode { Details, Currencies, CountryPack, IndustryPack, AccountUses, OpenMonth, EntryPeople, RatePeople, Rates, FirstEntry, PostingRules, WaitingFacts, StatementGroups, ProductionRates, TaxCodes = 26, TaxReturns = 27, BankAccounts = 28, BankReconciliation = 29, ExpenseSetup = 36, StaffAdvances = 37, AssetMonths = 32, LeaseMonths = 33, PayrollSetup = 38, PayrollDebts = 39, Budget = 30, GroupAccounts = 40, GroupDealings = 41, LoanInterest = 34, FundingDue = 35, SupplierRebates = 42, CreditRule = 44, LossRates = 45 }

public class FinanceMemberDto { public Guid UserId { get; set; } public string Name { get; set; } public bool IsMember { get; set; } }

public class SetFinanceMembersRequest { public List<Guid> UserIds { get; set; } = []; }

public class FinanceAccountDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceAccountRole? Role { get; set; }
    public FinanceStatementGroup? Group { get; set; }
    /// <summary>Set when the account holds balances of customers or suppliers, so each line needs a name.</summary>
    public FinanceAccountRole? Control { get; set; }
    /// <summary>An entry made by hand must name a cost centre on this account.</summary>
    public bool NeedsCostCentre { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class CreateFinanceAccountRequest
{
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceStatementGroup? Group { get; set; }
}

public class EditFinanceAccountRequest
{
    public string Name { get; set; }
    /// <summary>Where it appears in the statements. Empty leaves it as it is.</summary>
    public FinanceStatementGroup? Group { get; set; }
    /// <summary>Whether an entry made by hand must name a cost centre here. Empty leaves it as it is.</summary>
    public bool? NeedsCostCentre { get; set; }
    public int Version { get; set; }
}

public class SetFinanceAccountRoleRequest { public FinanceAccountRole? Role { get; set; } public int Version { get; set; } }

public class CloseFinanceAccountRequest { public int Version { get; set; } }

public class FinanceRateDto
{
    /// <summary>The company lets the person who prepared it approve it too.</summary>
    public bool OwnMayApprove { get; set; }
    public Guid Id { get; set; }
    public FinanceOptionDto BaseCurrency { get; set; }
    public FinanceOptionDto QuoteCurrency { get; set; }
    public decimal Rate { get; set; }
    public DateOnly Date { get; set; }
    public string Source { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceRateRequest
{
    public Guid BaseCurrencyId { get; set; }
    public Guid QuoteCurrencyId { get; set; }
    public decimal Rate { get; set; }
    public DateOnly Date { get; set; }
    public string Source { get; set; }
}

public class FinanceDecisionRequest { public string Reason { get; set; } }

public class FinanceEntrySummaryDto
{
    public Guid Id { get; set; }
    public int? Number { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public FinanceEntryStatus Status { get; set; }
    public decimal Total { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class FinanceEntryDto : FinanceEntrySummaryDto
{
    /// <summary>The company lets the person who prepared it approve it too.</summary>
    public bool OwnMayApprove { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public FinanceEntryLinkDto Reverses { get; set; }
    /// <summary>The reversal of this entry that is posted or waiting, if there is one.</summary>
    public FinanceEntryLinkDto ReversedBy { get; set; }
    /// <summary>Set when ORYX wrote the entry from a fact.</summary>
    public FinanceEntrySourceDto Source { get; set; }
    public List<FinanceEntryLineDto> Lines { get; set; } = [];
    /// <summary>The batches behind the stock lines.</summary>
    public List<FinanceStockMoveDto> Stock { get; set; } = [];
}

public class FinanceEntryLinkDto { public Guid Id { get; set; } public int? Number { get; set; } public FinanceEntryStatus Status { get; set; } }

public class FinanceEntryLineDto
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string AccountNumber { get; set; }
    public string AccountName { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal CurrencyAmount { get; set; }
    public decimal? Rate { get; set; }
    public DateOnly? RateDate { get; set; }
    public string Note { get; set; }
    public string Party { get; set; }
    public string Document { get; set; }
    public DateOnly? DueDate { get; set; }
    public string CostCentre { get; set; }
}

public class CreateFinanceEntryRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public List<CreateFinanceEntryLineRequest> Lines { get; set; } = [];
}

public class CreateFinanceEntryLineRequest
{
    public Guid AccountId { get; set; }
    public FinanceSide Side { get; set; }
    public Guid CurrencyId { get; set; }
    public decimal Amount { get; set; }
    public string Note { get; set; }
    /// <summary>The customer or supplier. Needed on an account that holds their balances, and refused on any other.</summary>
    public Guid? PartyId { get; set; }
    public string Document { get; set; }
    /// <summary>For a bill or an invoice. Empty takes the payment days of the customer or supplier.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>The part of the company it belongs to. Refused on an account of customers or suppliers.</summary>
    public Guid? CostCentreId { get; set; }
}

public enum FinanceSide { Debit, Credit }

public class ReverseFinanceEntryRequest { public Guid RequestId { get; set; } public DateOnly Date { get; set; } public string Reason { get; set; } }

public class FinanceTrialBalanceDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceTrialBalanceLineDto> Lines { get; set; } = [];
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
}

public class FinanceTrialBalanceLineDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    /// <summary>The closing balance, on the side it falls.</summary>
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
