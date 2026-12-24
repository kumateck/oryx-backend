namespace DOMAIN.Entities.FinanceLedger;

public class FinanceGroupDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public int Version { get; set; }
    /// <summary>Every company of it is a practice company, so the group can be removed.</summary>
    public bool Practice { get; set; }
    public List<FinanceGroupCompanyDto> Companies { get; set; } = [];
}

/// <summary>A company of the group. Without a name and an id, the reader may not open it.</summary>
public class FinanceGroupCompanyDto
{
    public Guid? CompanyId { get; set; }
    public string Name { get; set; }
    public bool IsParent { get; set; }
    /// <summary>The share today, in percent. Empty before the first approved share.</summary>
    public decimal? Share { get; set; }
    public FinanceOptionDto LedgerCurrency { get; set; }
    /// <summary>Accounts that have no group account yet.</summary>
    public int UnmatchedAccounts { get; set; }
    public List<FinanceOwnershipChangeDto> Changes { get; set; } = [];
}

public class FinanceOwnershipChangeDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public decimal Share { get; set; }
    public decimal Price { get; set; }
    public decimal Cost { get; set; }
    public bool PostInBooks { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceGroupRequest
{
    public string Name { get; set; }
    public Guid CurrencyId { get; set; }
    /// <summary>The parent. The group starts with its accounts.</summary>
    public Guid ParentCompanyId { get; set; }
    /// <summary>The first day of the group, usually the first day of the parent's books.</summary>
    public DateOnly Date { get; set; }
}

public class EditFinanceGroupRequest { public string Name { get; set; } public int Version { get; set; } }

public class AddFinanceGroupCompanyRequest { public Guid CompanyId { get; set; } }

public class CreateFinanceOwnershipChangeRequest
{
    public Guid CompanyId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Share { get; set; }
    public decimal Price { get; set; }
    public bool PostInBooks { get; set; }
    public string Reason { get; set; }
}

public class FinanceGroupRateDto
{
    public Guid Id { get; set; }
    public FinanceGroupRateKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public FinanceOptionDto BaseCurrency { get; set; }
    public FinanceOptionDto QuoteCurrency { get; set; }
    public decimal Rate { get; set; }
    public string Source { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceGroupRateRequest
{
    public FinanceGroupRateKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public Guid BaseCurrencyId { get; set; }
    public Guid QuoteCurrencyId { get; set; }
    public decimal Rate { get; set; }
    public string Source { get; set; }
}

public class FinanceGroupInflationDto
{
    public FinanceOptionDto Currency { get; set; }
    public int Year { get; set; }
    public bool VeryHigh { get; set; }
    public string Reason { get; set; }
    public string DecidedBy { get; set; }
    public DateTime DecidedAt { get; set; }
}

public class SetFinanceGroupInflationRequest { public Guid CurrencyId { get; set; } public int Year { get; set; } public bool VeryHigh { get; set; } public string Reason { get; set; } }

public class FinanceGroupAccountDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceStatementGroup Place { get; set; }
    public int Version { get; set; }
}

public class CreateFinanceGroupAccountRequest { public string Number { get; set; } public string Name { get; set; } public FinanceAccountType Type { get; set; } public FinanceStatementGroup Place { get; set; } }

public class EditFinanceGroupAccountRequest { public string Name { get; set; } public FinanceStatementGroup Place { get; set; } public int Version { get; set; } }

public class FinanceGroupAccountMatchDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public Guid? GroupAccountId { get; set; }
    /// <summary>A group account with the same number and type, offered while nothing is chosen.</summary>
    public Guid? SuggestedId { get; set; }
}

public class SetFinanceGroupAccountMatchesRequest { public List<FinanceGroupAccountChoiceDto> Matches { get; set; } = []; }
public class FinanceGroupAccountChoiceDto { public Guid AccountId { get; set; } public Guid GroupAccountId { get; set; } }

public class FinanceDealingPartnerDto
{
    public Guid CompanyId { get; set; }
    public string Name { get; set; }
}

public class FinanceDealingSummaryDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public FinanceDealingKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>The company whose list it is on is the one that is owed.</summary>
    public bool IsClaim { get; set; }
    public string OtherCompany { get; set; }
    public Guid OtherCompanyId { get; set; }
    public string Document { get; set; }
    public string Description { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
    /// <summary>What is not paid or set off yet. Zero for payments and until it is posted.</summary>
    public decimal Open { get; set; }
    public FinanceDealingStatus Status { get; set; }
    /// <summary>This company prepared it, so the other one accepts.</summary>
    public bool PreparedHere { get; set; }
    /// <summary>One company asked to cancel it. True when this one must answer.</summary>
    public bool? CancelWaitsHere { get; set; }
    public Guid CreatedById { get; set; }
    public int Version { get; set; }
}

public class FinanceDealingDto : FinanceDealingSummaryDto
{
    public FinanceDealingPriceBasis PriceBasis { get; set; }
    public string Agreement { get; set; }
    /// <summary>The account this company chose for a cost the other paid.</summary>
    public string CostAccount { get; set; }
    public string CreatedBy { get; set; }
    public string ApprovedBy { get; set; }
    public string AcceptedBy { get; set; }
    public string Remark { get; set; }
    public string Answer { get; set; }
    public DateOnly? CancelDate { get; set; }
    public string CancelReason { get; set; }
    public string CancelAskedBy { get; set; }
    public Guid? CancelAskedById { get; set; }
    public string CancelAcceptedBy { get; set; }
    public List<FinanceDealingLotDto> Lots { get; set; } = [];
    /// <summary>For a payment or a set-off, what it settles. Otherwise what settled it.</summary>
    public List<FinanceDealingPartDto> Parts { get; set; } = [];
    /// <summary>The entries in the books of the company whose list it is on. Those of the other company are not shown.</summary>
    public List<FinanceEntryLinkDto> Entries { get; set; } = [];
}

public class FinanceDealingLotDto { public string Number { get; set; } public string ItemName { get; set; } public string Unit { get; set; } public decimal Quantity { get; set; } public decimal Amount { get; set; } }

public class FinanceDealingPartDto { public Guid DealingId { get; set; } public int Number { get; set; } public FinanceDealingKind Kind { get; set; } public bool IsClaim { get; set; } public DateOnly Date { get; set; } public decimal Amount { get; set; } }

/// <summary>A batch a company can sell inside the group.</summary>
public class FinanceDealingStockDto { public Guid LotId { get; set; } public string Number { get; set; } public string ItemName { get; set; } public string Unit { get; set; } public decimal Quantity { get; set; } }

public class CreateFinanceDealingRequest
{
    public Guid RequestId { get; set; }
    public FinanceDealingKind Kind { get; set; }
    public Guid OtherCompanyId { get; set; }
    /// <summary>True when the company that prepares it is the one that is owed, or that receives the payment.</summary>
    public bool IsClaim { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? DueDate { get; set; }
    public string Document { get; set; }
    public string Description { get; set; }
    public Guid CurrencyId { get; set; }
    /// <summary>Left out for goods, a payment and a set-off: ORYX adds up the batches or the parts.</summary>
    public decimal Amount { get; set; }
    public FinanceDealingPriceBasis PriceBasis { get; set; }
    public string Agreement { get; set; }
    /// <summary>For a cost the other company paid, when the one that owes prepares it.</summary>
    public Guid? CostAccountId { get; set; }
    public List<FinanceDealingLotRequest> Lots { get; set; } = [];
    public List<FinanceDealingPartRequest> Parts { get; set; } = [];
}

public class FinanceDealingLotRequest { public Guid LotId { get; set; } public decimal Quantity { get; set; } public decimal Amount { get; set; } }
public class FinanceDealingPartRequest { public Guid DealingId { get; set; } public decimal Amount { get; set; } }

public class FinanceDealingStepRequest { public int Version { get; set; } public string Reason { get; set; } }
public class AcceptFinanceDealingRequest
{
    public int Version { get; set; }
    /// <summary>For a cost the other company paid: the account of this company it belongs to.</summary>
    public Guid? CostAccountId { get; set; }
}
/// <summary>Agrees to a cancellation, or refuses it with a reason.</summary>
public class AnswerFinanceDealingCancellationRequest { public int Version { get; set; } public bool Agree { get; set; } public string Reason { get; set; } }
public class CancelFinanceDealingRequest { public int Version { get; set; } public DateOnly Date { get; set; } public string Reason { get; set; } }

/// <summary>What two companies owe each other in one currency, read from the books of each. The two sides must be the same.</summary>
public class FinanceGroupBalanceDto
{
    public string ClaimCompany { get; set; }
    public string DebtCompany { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Claim { get; set; }
    public decimal Debt { get; set; }
    public decimal Difference { get; set; }
    /// <summary>Dealings the other company has not accepted yet, or disputes.</summary>
    public int Waiting { get; set; }
    public decimal WaitingAmount { get; set; }
}

public class FinanceGroupEntryDto
{
    public Guid Id { get; set; }
    public int? Number { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public string Company { get; set; }
    public decimal Total { get; set; }
    public List<FinanceGroupEntryLineDto> Lines { get; set; } = [];
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceGroupEntryLineDto { public string Number { get; set; } public string Label { get; set; } public decimal Debit { get; set; } public decimal Credit { get; set; } }

public class CreateFinanceGroupEntryRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public Guid? CompanyId { get; set; }
    public List<FinanceGroupEntryLine> Lines { get; set; } = [];
}

// ---- The combined statements ----

public enum FinanceGroupProblemCode
{
    AccountWithoutMatch, RateMissing, VeryHighInflation, InvestmentDiffers, DealingWaiting, BooksEndEarlier, InflationNotDecided, EntriesWaiting, FactsWaiting, AgreementDiffers,
}

public enum FinanceGroupProblemEffect
{
    /// <summary>There are no figures until it is solved.</summary>
    StopsFigures,
    /// <summary>The figures show, but the report cannot be published.</summary>
    StopsPublishing,
    Attention,
}

public class FinanceGroupProblemDto
{
    public FinanceGroupProblemCode Code { get; set; }
    public FinanceGroupProblemEffect Effect { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? OtherCompanyId { get; set; }
    public string Detail { get; set; }
}

public enum FinanceGroupAdjustmentKind
{
    Purchase, ShareChange, Sale, GoodwillTranslation, OutsideOwners, Balances, Dealings, Dividends, ProfitInStock, GroupEntry,
}

/// <summary>One adjustment. Its lines add up to zero; debits are above zero and credits below.</summary>
public class FinanceGroupAdjustmentDto
{
    public FinanceGroupAdjustmentKind Kind { get; set; }
    public string Label { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? OtherCompanyId { get; set; }
    public List<FinanceGroupAdjustmentLineDto> Lines { get; set; } = [];
}

public class FinanceGroupAdjustmentLineDto
{
    public Guid? GroupAccountId { get; set; }
    public FinanceGroupLine? Line { get; set; }
    public string Number { get; set; }
    public string Label { get; set; }
    public decimal Amount { get; set; }
}

public class FinanceGroupColumnDto
{
    /// <summary>Empty for the column that adds up the companies the reader may not open.</summary>
    public Guid? CompanyId { get; set; }
    public string Name { get; set; }
    public decimal? Share { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>Units of the company's currency for one unit of the group's, on the last day.</summary>
    public decimal? ClosingRate { get; set; }
}

/// <summary>One row: what each company brings, what the adjustments change, and the group figure. The first two always add up to the third.</summary>
public class FinanceGroupRowDto
{
    public FinanceStatementRowKind Kind { get; set; }
    public string Label { get; set; }
    public Guid? GroupAccountId { get; set; }
    public FinanceGroupLine? Line { get; set; }
    public string Number { get; set; }
    /// <summary>In the order of the columns. Empty on a heading.</summary>
    public List<decimal> Companies { get; set; } = [];
    public decimal? Adjustments { get; set; }
    public decimal? Amount { get; set; }
    /// <summary>The accounts behind it, of companies the reader may open.</summary>
    public List<FinanceGroupDetailDto> Details { get; set; } = [];
}

public class FinanceGroupDetailDto
{
    public Guid CompanyId { get; set; }
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    /// <summary>In the company's own currency, on the same side as the row.</summary>
    public decimal Ledger { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The days whose lines make up the ledger amount, for opening them.</summary>
    public DateOnly? From { get; set; }
    public DateOnly To { get; set; }
}

public class FinanceGroupReportDto
{
    public Guid GroupId { get; set; }
    public string Group { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public DateTime CalculatedAt { get; set; }
    public List<FinanceGroupColumnDto> Columns { get; set; } = [];
    public List<FinanceGroupRowDto> ProfitAndLoss { get; set; } = [];
    public List<FinanceGroupRowDto> BalanceSheet { get; set; } = [];
    public List<FinanceGroupAdjustmentDto> Adjustments { get; set; } = [];
    public List<FinanceGroupProblemDto> Problems { get; set; } = [];
    public bool CanPublish { get; set; }
}

public class FinanceGroupReportSummaryDto
{
    public Guid Id { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int Version { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class PrepareFinanceGroupReportRequest { public DateOnly From { get; set; } public DateOnly To { get; set; } }

public class FinanceGroupExportDto
{
    public string Notice { get; set; }
    public DateTime ExportedAt { get; set; }
    public string ExportedBy { get; set; }
    /// <summary>The published version, or empty for figures calculated now.</summary>
    public int? Version { get; set; }
    public FinanceGroupReportDto Report { get; set; }
}
