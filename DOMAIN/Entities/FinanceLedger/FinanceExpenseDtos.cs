using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>A document of one kind. Only the fields of that kind are read. A new claim is a draft; every other kind goes straight to the approver.</summary>
public class SaveFinanceExpenseRequest
{
    public Guid RequestId { get; set; }
    /// <summary>The version that was read, when a claim is changed.</summary>
    public int Version { get; set; }
    public string Title { get; set; }
    /// <summary>The day it counts in the books. A claim takes its last cost until it is approved.</summary>
    public DateOnly? Date { get; set; }
    /// <summary>Empty means the person signed in.</summary>
    public Guid? EmployeeId { get; set; }
    public Guid? PartyId { get; set; }
    public Guid? ServiceMemoId { get; set; }
    public string Document { get; set; }
    public DateOnly? DueDate { get; set; }
    public Guid? BoxId { get; set; }
    public Guid? AdvanceId { get; set; }
    public Guid? PrepaidId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CurrencyId { get; set; }
    public decimal? Amount { get; set; }
    public Guid? ReceiptId { get; set; }
    public List<SaveFinanceExpenseLineRequest> Lines { get; set; } = [];
}

public class SaveFinanceExpenseLineRequest
{
    public DateOnly Date { get; set; }
    public Guid CategoryId { get; set; }
    public Guid? ProjectId { get; set; }
    /// <summary>The part of the company it is for. Empty takes the one of the person's department.</summary>
    public Guid? CostCentreId { get; set; }
    public string Description { get; set; }
    public Guid? CurrencyId { get; set; }
    /// <summary>Not read for an allowance: ORYX works it out from the days.</summary>
    public decimal Amount { get; set; }
    public string Merchant { get; set; }
    public string ReceiptNumber { get; set; }
    public Guid? ReceiptId { get; set; }
    public string NoReceiptReason { get; set; }
    public Guid? AllowanceId { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal? Days { get; set; }
    public int? SpreadMonths { get; set; }
    public DateOnly? SpreadFrom { get; set; }
}

public class ApproveFinanceExpenseRequest
{
    /// <summary>For a claim: the day it counts in the books, from its last cost to today. Empty means today.</summary>
    public DateOnly? Date { get; set; }
    /// <summary>Needed when there are warnings.</summary>
    public string Reason { get; set; }
    /// <summary>The keys of the warnings the approver saw. When others came up since, the approval is refused.</summary>
    public List<string> AcceptedWarnings { get; set; } = [];
}

public class PayFinanceAdvanceRequest
{
    public DateOnly Date { get; set; }
    /// <summary>The petty cash box it is paid from. Empty means the bank.</summary>
    public Guid? BoxId { get; set; }
}

public enum FinanceExpenseWarningCode
{
    PossibleDuplicate, NoReceipt, AboveItemLimit, AboveMonthLimit, OldCost, AllowanceOverlaps, AdvanceStillOpen, AdvanceLate, AboveAdvanceLimit,
    AbovePaymentLimit, AboveAgreedPrice, AboveProjectBudget, LimitNotChecked, BelowAssetAmount,
}

/// <summary>Something the approver must look at. It never accuses anybody; it says what was found.</summary>
public class FinanceExpenseWarningDto
{
    /// <summary>The same finding always has the same key.</summary>
    public string Key { get; set; }
    public FinanceExpenseWarningCode Code { get; set; }
    /// <summary>The order of the line it is about. Empty for the whole document.</summary>
    public int? Line { get; set; }
    public string Detail { get; set; }
}

public class FinanceMoneyDto
{
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
}

public class FinanceExpenseDocumentDto
{
    public Guid Id { get; set; }
    public FinanceExpenseKind Kind { get; set; }
    public string Number { get; set; }
    public FinanceExpenseStatus Status { get; set; }
    public DateOnly Date { get; set; }
    public string Title { get; set; }
    /// <summary>The employee, the supplier or the petty cash box.</summary>
    public string Who { get; set; }
    public List<FinanceMoneyDto> Totals { get; set; } = [];
    public string CreatedBy { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? PaidOn { get; set; }
    /// <summary>What is left of an advance, in its own currency. Empty until it is in the books.</summary>
    public decimal? Open { get; set; }
    /// <summary>For a claim in the books: the person has been paid everything it owed them.</summary>
    public bool? Settled { get; set; }
}

public class FinanceExpenseDetailDto : FinanceExpenseDocumentDto
{
    public int Version { get; set; }
    public FinanceOptionDto LedgerCurrency { get; set; }
    public Guid? EmployeeId { get; set; }
    /// <summary>The person signed in may not approve it: they made it, it is their own, or they keep the box.</summary>
    public bool IsOwnWork { get; set; }
    /// <summary>It is the claim or advance of the person signed in.</summary>
    public bool IsMine { get; set; }
    public string Document { get; set; }
    public Guid? PartyId { get; set; }
    public Guid? ServiceMemoId { get; set; }
    public string ServiceMemo { get; set; }
    public Guid? BoxId { get; set; }
    public string Box { get; set; }
    public Guid? AdvanceId { get; set; }
    public string Advance { get; set; }
    public Guid? PrepaidId { get; set; }
    public Guid? ProjectId { get; set; }
    public string Project { get; set; }
    public string Account { get; set; }
    public decimal? Expected { get; set; }
    public FinanceExpenseReceiptDto Receipt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public string PaidBy { get; set; }
    /// <summary>For one not decided yet: what the approver must look at. Afterwards: what the approver accepted.</summary>
    public List<FinanceExpenseWarningDto> Warnings { get; set; } = [];
    public List<string> AcceptedWarnings { get; set; } = [];
    /// <summary>Why it is approved but not in the books yet.</summary>
    public string WaitReason { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public List<FinanceExpenseLineDto> Lines { get; set; } = [];
}

public class FinanceExpenseLineDto
{
    public int Order { get; set; }
    public DateOnly Date { get; set; }
    public Guid CategoryId { get; set; }
    public string Category { get; set; }
    public Guid? ProjectId { get; set; }
    public string Project { get; set; }
    public Guid? CostCentreId { get; set; }
    public string CostCentre { get; set; }
    public string Description { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
    public string Merchant { get; set; }
    public string ReceiptNumber { get; set; }
    public FinanceExpenseReceiptDto Receipt { get; set; }
    public string NoReceiptReason { get; set; }
    public Guid? AllowanceId { get; set; }
    public string Allowance { get; set; }
    /// <summary>Tax is due on this allowance. Payroll works it out.</summary>
    public bool AllowanceIsTaxed { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal? Days { get; set; }
    public int? SpreadMonths { get; set; }
    public DateOnly? SpreadFrom { get; set; }
    public string Account { get; set; }
}

public class FinanceExpenseReceiptDto { public Guid Id { get; set; } public string Name { get; set; } public string ContentType { get; set; } public long Size { get; set; } }

/// <summary>An account a type of expense, a project or a cash difference can use.</summary>
public class FinanceExpenseAccountDto { public Guid Id { get; set; } public string Name { get; set; } public FinanceAccountType Type { get; set; } }

public class FinanceExpenseCategoryDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public Guid AccountId { get; set; }
    public string Account { get; set; }
    public decimal? ItemLimit { get; set; }
    public decimal? MonthLimit { get; set; }
    public bool NeverCapitalise { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class SaveFinanceExpenseCategoryRequest
{
    public string Name { get; set; }
    public Guid AccountId { get; set; }
    public bool NeverCapitalise { get; set; }
    /// <summary>A closed type cannot be chosen any more.</summary>
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

/// <summary>The rules of a company from a day on. An empty limit is no limit.</summary>
public class FinanceExpenseSettingsDto
{
    public DateOnly FromDate { get; set; }
    public decimal ReceiptFrom { get; set; }
    public int OldestDays { get; set; }
    public int AdvanceDays { get; set; }
    public int LongestAdvanceDays { get; set; }
    public decimal? AdvanceLimit { get; set; }
    public int ReminderDays { get; set; }
    public int LongestTripDays { get; set; }
    public int LongestBillDays { get; set; }
    public int MostSpreadMonths { get; set; }
    public Guid? CashDifferenceAccountId { get; set; }
    /// <summary>Its number and name, in an answer only.</summary>
    public string CashDifferenceAccount { get; set; }
    public FinanceAdvanceRate AdvanceRate { get; set; }
    public decimal? AssetFrom { get; set; }
    public List<FinanceExpenseLimit> Limits { get; set; } = [];
    /// <summary>Why the rules change.</summary>
    public string Reason { get; set; }
    /// <summary>In a request: the newest approved rules the change starts from, so nobody undoes a change they have not seen.</summary>
    public Guid? BasedOn { get; set; }
}

public class FinanceExpenseSettingsChangeDto : FinanceExpenseSettingsDto
{
    public Guid Id { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    /// <summary>The rules before this change, so everybody sees what it changes.</summary>
    public FinanceExpenseSettingsDto Before { get; set; }
}

/// <summary>The rules that count today, the newest approved ones when they start later, and the change that waits for approval.</summary>
public class FinanceExpenseRulesDto
{
    public FinanceExpenseSettingsChangeDto InUse { get; set; }
    public FinanceExpenseSettingsChangeDto Next { get; set; }
    public FinanceExpenseSettingsChangeDto Waiting { get; set; }
}

public class FinanceTravelAllowanceDto
{
    public Guid Id { get; set; }
    public string Place { get; set; }
    /// <summary>Empty is for everybody whose level has no amount of its own.</summary>
    public EmployeeLevel? Level { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal DailyAmount { get; set; }
    public bool IsTaxed { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceTravelAllowanceRequest
{
    public string Place { get; set; }
    /// <summary>Empty is for everybody whose level has no amount of its own.</summary>
    public EmployeeLevel? Level { get; set; }
    public Guid CurrencyId { get; set; }
    public decimal DailyAmount { get; set; }
    public bool IsTaxed { get; set; }
    public DateOnly FromDate { get; set; }
}

/// <summary>What the forms offer to choose from. Closed records are left out.</summary>
public class FinanceExpenseChoicesDto
{
    public FinanceOptionDto LedgerCurrency { get; set; }
    public List<FinanceOptionDto> Currencies { get; set; } = [];
    public List<FinanceExpenseCategoryDto> Categories { get; set; } = [];
    public List<FinanceTravelAllowanceDto> Allowances { get; set; } = [];
    public List<FinanceOptionDto> Projects { get; set; } = [];
    public List<FinanceOptionDto> CostCentres { get; set; } = [];
    /// <summary>The employee record of the person signed in. Empty when there is none.</summary>
    public FinanceOptionDto Me { get; set; }
    public EmployeeLevel? MyLevel { get; set; }
    public int MostSpreadMonths { get; set; }
    public decimal ReceiptFrom { get; set; }
}

public class FinancePettyCashBoxDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal FixedAmount { get; set; }
    public decimal? PaymentLimit { get; set; }
    public Guid KeeperId { get; set; }
    public string Keeper { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
    /// <summary>What the books say it holds, in its own currency and in the ledger currency.</summary>
    public decimal InBooks { get; set; }
    public decimal Ledger { get; set; }
    /// <summary>What went in or out and is not in the books yet.</summary>
    public decimal NotInBooks { get; set; }
    /// <summary>What a count should find.</summary>
    public decimal InBox { get; set; }
    public DateOnly? LastCount { get; set; }
}

public class SaveFinancePettyCashBoxRequest
{
    public string Name { get; set; }
    /// <summary>Cannot change later.</summary>
    public Guid CurrencyId { get; set; }
    public decimal FixedAmount { get; set; }
    public Guid KeeperId { get; set; }
    /// <summary>Only an empty box can be closed.</summary>
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class FinancePrepaidCostDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Supplier { get; set; }
    public Guid DocumentId { get; set; }
    public string Document { get; set; }
    public string Account { get; set; }
    public string Project { get; set; }
    public DateOnly FirstMonth { get; set; }
    public int Months { get; set; }
    /// <summary>In the ledger currency, as the books had it on the day asked for.</summary>
    public decimal Total { get; set; }
    public decimal Used { get; set; }
    public decimal Left { get; set; }
    public bool IsStopped { get; set; }
}

public class FinanceProjectDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public Guid? RndProjectId { get; set; }
    public string RndProject { get; set; }
    public decimal? Budget { get; set; }
    /// <summary>What it cost before it was kept here.</summary>
    public decimal? SpentBefore { get; set; }
    public DateOnly? CapitaliseFrom { get; set; }
    public string CapitalAccount { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
    /// <summary>In the ledger currency. Everything the project cost, whatever happened to it later.</summary>
    public decimal Cost { get; set; }
    public decimal Expensed { get; set; }
    /// <summary>What still stands on its asset account.</summary>
    public decimal Capital { get; set; }
}

public class FinanceProjectDetailDto : FinanceProjectDto
{
    public List<FinanceProjectCostDto> ByType { get; set; } = [];
}

public class FinanceProjectCostDto { public string Category { get; set; } public string Account { get; set; } public bool IsAsset { get; set; } public decimal Amount { get; set; } }

/// <summary>One thing that happened to a box, a prepaid cost or a project.</summary>
public class FinanceExpenseMoveDto
{
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public int EntryNumber { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; }
    public string Account { get; set; }
    public string Category { get; set; }
    public decimal CurrencyAmount { get; set; }
    public string Currency { get; set; }
    public decimal Amount { get; set; }
}

public class SaveFinanceProjectRequest
{
    public string Code { get; set; }
    public string Name { get; set; }
    public Guid? RndProjectId { get; set; }
    public decimal? Budget { get; set; }
    /// <summary>What it cost before it was kept here.</summary>
    public decimal? SpentBefore { get; set; }
    public int Version { get; set; }
}

/// <summary>One kind of balance beside its ledger account, on one day.</summary>
public class FinanceExpenseBalanceDto
{
    public FinanceAccountRole Use { get; set; }
    /// <summary>The accounts, by number and name.</summary>
    public string Accounts { get; set; }
    /// <summary>What the claims, advances, boxes or prepaid costs add up to.</summary>
    public decimal Records { get; set; }
    /// <summary>What was entered by hand, without one of those records.</summary>
    public decimal ByHand { get; set; }
    public decimal Ledger { get; set; }
    /// <summary>Approved documents that are not in the books yet. They are on neither side.</summary>
    public int Waiting { get; set; }
    public bool Agrees { get; set; }
}

public class FinanceExpenseBalancesDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceExpenseBalanceDto> Rows { get; set; } = [];
    public bool Agrees { get; set; }
}

/// <summary>A service memo a bill can be for.</summary>
public class FinanceServiceMemoDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Provider { get; set; }
    public decimal Agreed { get; set; }
    public FinanceOptionDto Currency { get; set; }
}
