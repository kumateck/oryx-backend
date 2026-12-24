using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What an asset is, which decides the accounts it is kept on.</summary>
public enum FinanceAssetKind { Tangible, Intangible, RightOfUse }

public enum FinanceDepreciationMethod { None, StraightLine, ReducingBalance, Units }

/// <summary>A group of assets that are treated alike. What it says is only a first choice for a new asset; changing it changes no asset.</summary>
public class FinanceAssetClass
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    public FinanceAssetKind Kind { get; set; }
    public FinanceDepreciationMethod Method { get; set; }
    public int? LifeMonths { get; set; }
    /// <summary>The part of the value that goes in a year with a reducing balance: 0.25 is 25%.</summary>
    public decimal? YearRate { get; set; }
    /// <summary>What is left at the end, as a part of the cost.</summary>
    public decimal ResidualShare { get; set; }
    /// <summary>Its depreciation is factory overhead and becomes part of the cost of batches.</summary>
    public bool Factory { get; set; }
    /// <summary>The class in the tax book, by its key in the country's tax file.</summary>
    [StringLength(20)] public string TaxClass { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
}

public enum FinanceAssetStatus { AwaitingApproval, UnderConstruction, InUse, Disposed, Refused }

/// <summary>
/// One asset, or one major part of another with a life of its own. It holds no amounts: cost, depreciation and value are the
/// sum of its <see cref="FinanceAssetMove"/> rows, which are saved with their ledger entry.
/// </summary>
public class FinanceAsset
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(40)] public string Number { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    public Guid ClassId { get; set; }
    public FinanceAssetClass Class { get; set; }
    public FinanceAssetKind Kind { get; set; }
    /// <summary>The asset this is a part of.</summary>
    public Guid? ParentId { get; set; }
    public FinanceAsset Parent { get; set; }
    public FinanceAssetStatus Status { get; set; }
    public DateOnly AcquiredOn { get; set; }
    /// <summary>The day it was ready for use. Empty while it is being built.</summary>
    public DateOnly? ReadyOn { get; set; }
    public DateOnly? DisposedOn { get; set; }
    public bool Factory { get; set; }
    /// <summary>How it is depreciated now. Earlier terms stay on record.</summary>
    public Guid? TermsId { get; set; }
    public FinanceAssetTerms Terms { get; set; }
    /// <summary>What to use once it is ready for use, as asked for when it was registered.</summary>
    public FinanceAssetPlan Plan { get; set; }
    [StringLength(200)] public string Location { get; set; }
    public Guid? DepartmentId { get; set; }
    [StringLength(200)] public string Custodian { get; set; }
    [StringLength(100)] public string SerialNumber { get; set; }
    [StringLength(1000)] public string Note { get; set; }
    /// <summary>The equipment record of ORYX it stands for. Finance reads that record and never changes it.</summary>
    public Guid? EquipmentId { get; set; }
    /// <summary>The lease it came from, for a right to use something.</summary>
    public Guid? LeaseId { get; set; }
    [StringLength(20)] public string TaxClass { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>How an asset will be depreciated.</summary>
public class FinanceAssetPlan
{
    public FinanceDepreciationMethod Method { get; set; }
    public int? Months { get; set; }
    public decimal? YearRate { get; set; }
    /// <summary>Everything it can make in its life, with the units method.</summary>
    public decimal? Units { get; set; }
    /// <summary>What it will still be worth at the end, in the ledger currency.</summary>
    public decimal Residual { get; set; }
}

/// <summary>
/// How an asset is depreciated from a month on. It never changes: a new life or a new value makes new terms, so the months
/// before stay as they were.
/// </summary>
public class FinanceAssetTerms
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid AssetId { get; set; }
    public FinanceAsset Asset { get; set; }
    /// <summary>The first day of the first month they are used for.</summary>
    public DateOnly FromMonth { get; set; }
    public FinanceDepreciationMethod Method { get; set; }
    public int? Months { get; set; }
    public decimal? YearRate { get; set; }
    public decimal? Units { get; set; }
    public decimal Residual { get; set; }
    /// <summary>What the asset was worth when they started.</summary>
    public decimal Base { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>What can be done to an asset. Each one is asked for by one person and approved by another.</summary>
public enum FinanceAssetChangeKind { Buy, TakeOn, AddCost, PutInUse, ChangeTerms, Revalue, Impair, Restore, Dispose, Move }

public enum FinanceAssetChangeStatus { AwaitingApproval, Approved, Rejected, Reversed }

/// <summary>A request to change an asset. It takes effect when another person approves it, together with its ledger entry.</summary>
public class FinanceAssetChange
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid AssetId { get; set; }
    public FinanceAsset Asset { get; set; }
    public FinanceAssetChangeKind Kind { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public FinanceAssetChangeDetails Details { get; set; } = new();
    public FinanceAssetChangeStatus Status { get; set; }
    /// <summary>The entry it posted. Empty when no amount changed.</summary>
    public Guid? EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    /// <summary>How the asset and its parts stood before, so a reversal can put them back.</summary>
    public List<FinanceAssetBefore> Before { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public class FinanceAssetBefore
{
    public Guid AssetId { get; set; }
    public FinanceAssetStatus Status { get; set; }
    public Guid? TermsId { get; set; }
    public DateOnly? ReadyOn { get; set; }
    /// <summary>The terms the change left behind. Others now mean that the asset changed again.</summary>
    public Guid? AfterTermsId { get; set; }
}

/// <summary>What a cost is for. The standard on fixed assets allows the first group in the cost of an asset, and not the second.</summary>
public enum FinanceAssetCostKind { Price, Delivery, Installation, Testing, ProfessionalFees, Other, Training, Opening, GeneralOverhead }

public class FinanceAssetCost
{
    public FinanceAssetCostKind Kind { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The part of the asset it belongs to. Empty means the asset itself.</summary>
    public Guid? AssetId { get; set; }
}

/// <summary>The numbers of a request. Only those of its own kind are filled in.</summary>
public class FinanceAssetChangeDetails
{
    public Guid? CurrencyId { get; set; }
    public List<FinanceAssetCost> Costs { get; set; } = [];
    /// <summary>Paid from the bank on the day. Otherwise it is owed to the supplier, or by the buyer.</summary>
    public bool Paid { get; set; }
    public Guid? PartyId { get; set; }
    public string Document { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>What was already depreciated before ORYX, for an asset that is taken on.</summary>
    public decimal Depreciated { get; set; }
    public DateOnly? ReadyOn { get; set; }
    public FinanceAssetPlan Plan { get; set; }
    /// <summary>The new value, or the amount that can be recovered.</summary>
    public decimal? Value { get; set; }
    /// <summary>The cost of the part that leaves. Empty means all of it.</summary>
    public decimal? CostPart { get; set; }
    public decimal Proceeds { get; set; }
    public string Location { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Custodian { get; set; }
    /// <summary>Cost or proceeds for the tax book, in the tax currency. Empty lets ORYX convert at the approved rate of the day.</summary>
    public decimal? TaxAmount { get; set; }
    /// <summary>A car that is not a commercial vehicle: tax counts its cost only up to a limit.</summary>
    public bool PrivateCar { get; set; }
}

/// <summary>What one entry did to one asset, in the ledger currency. Rows never change; a reversal adds the exact opposite.</summary>
public class FinanceAssetMove
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public Guid AssetId { get; set; }
    public FinanceAsset Asset { get; set; }
    public FinanceAssetMoveKind Kind { get; set; }
    public decimal Cost { get; set; }
    /// <summary>Above zero takes value away.</summary>
    public decimal Depreciation { get; set; }
    /// <summary>The change in the revaluation reserve that belongs to the asset.</summary>
    public decimal Reserve { get; set; }
    /// <summary>What went to the profit and loss because its value changed or it left. Below zero is a loss.</summary>
    public decimal Result { get; set; }
    public decimal Proceeds { get; set; }
    /// <summary>The terms a month was charged under.</summary>
    public Guid? TermsId { get; set; }
    public decimal Units { get; set; }
}

public enum FinanceAssetMoveKind { Bought, TakenOn, Depreciation, Revaluation, Impairment, Restored, Disposal, LeaseStart, LeaseChange, LeaseEnd }

public enum FinanceAssetRunKind { Depreciation, LeaseInterest }

/// <summary>One month of depreciation or of lease interest for the whole company. A month has one live run of each kind.</summary>
public class FinanceAssetRun
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public FinanceAssetRunKind Kind { get; set; }
    /// <summary>The first day of the month.</summary>
    public DateOnly Month { get; set; }
    public List<FinanceAssetRunLine> Lines { get; set; } = [];
    public FinanceAssetChangeStatus Status { get; set; }
    public Guid? EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What the person who prepared the month saw for one asset or lease. Approval is refused when it is no longer the same.</summary>
public class FinanceAssetRunLine
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public decimal Amount { get; set; }
    public decimal Units { get; set; }
    /// <summary>The exchange difference on a lease in another currency. Below zero is a loss.</summary>
    public decimal Exchange { get; set; }
    public bool Factory { get; set; }
}

/// <summary>A cost, a sale or a balance brought in, in the tax currency. The tax book is worked out from these and never touches the ledger.</summary>
public class FinanceAssetTaxItem
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid? AssetId { get; set; }
    public FinanceAsset Asset { get; set; }
    public Guid? ChangeId { get; set; }
    public FinanceAssetTaxItemKind Kind { get; set; }
    [Required, StringLength(20)] public string TaxClass { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    /// <summary>What was allowed before ORYX, for a class where each asset has its own pool.</summary>
    public decimal AllowedBefore { get; set; }
    public int? LifeYears { get; set; }
    [StringLength(200)] public string Description { get; set; }
    /// <summary>The first approved tax year it is part of. An item that arrives after a year is approved goes into the next one.</summary>
    public int? Year { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
}

public enum FinanceAssetTaxItemKind { Opening, Cost, Sale }

/// <summary>The capital allowances of one financial year. Once approved it never changes and the next year starts from it.</summary>
public class FinanceAssetTaxYear
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public int Year { get; set; }
    /// <summary>The tax file used, such as "ghana-v1".</summary>
    [Required, StringLength(60)] public string Rules { get; set; }
    public List<FinanceAssetTaxLine> Lines { get; set; } = [];
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>One pool in one year. A class without a shared pool has a line for each asset.</summary>
public class FinanceAssetTaxLine
{
    public string TaxClass { get; set; }
    public string Name { get; set; }
    /// <summary>The item, when it has a pool of its own.</summary>
    public Guid? ItemId { get; set; }
    public string Item { get; set; }
    public decimal Rate { get; set; }
    /// <summary>The first cost, for an item with a pool of its own.</summary>
    public decimal Cost { get; set; }
    public decimal Opening { get; set; }
    public decimal Added { get; set; }
    public decimal Sold { get; set; }
    public decimal Allowance { get; set; }
    /// <summary>Sales above what was left in the pool. It is income for tax.</summary>
    public decimal Income { get; set; }
    public decimal Closing { get; set; }
}

/// <summary>A walk through the company to see that each asset is there. It changes no amount.</summary>
public class FinanceAssetCount
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Only the assets of this place. Empty means everywhere.</summary>
    [StringLength(200)] public string Location { get; set; }
    public FinanceAssetCountStatus Status { get; set; }
    public List<FinanceAssetCountLine> Lines { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
}

public enum FinanceAssetCountStatus { Counting, Approved }

public class FinanceAssetCountLine
{
    public Guid Id { get; set; }
    public Guid CountId { get; set; }
    public FinanceAssetCount Count { get; set; }
    public Guid AssetId { get; set; }
    public FinanceAsset Asset { get; set; }
    /// <summary>Where the register said it was when the count started.</summary>
    [StringLength(200)] public string Expected { get; set; }
    public FinanceAssetFound Found { get; set; }
    [StringLength(200)] public string Location { get; set; }
    public FinanceAssetCondition? Condition { get; set; }
    [StringLength(500)] public string Note { get; set; }
    public DateTime? CountedAt { get; set; }
    public Guid? CountedById { get; set; }
    public User CountedBy { get; set; }
}

public enum FinanceAssetFound { NotCounted, Found, Missing }
public enum FinanceAssetCondition { Good, NeedsRepair, NotUsable }
