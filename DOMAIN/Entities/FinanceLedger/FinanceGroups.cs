using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// A parent and the companies it controls. The group has its own accounts, rates and entries; the books of a company are read
/// and never changed. See docs/finance-ledger.md.
/// </summary>
public class FinanceGroup
{
    public Guid Id { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    /// <summary>The currency of the combined statements.</summary>
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public int Decimals { get; set; } = 2;
    public Guid ParentCompanyId { get; set; }
    public FinanceCompany ParentCompany { get; set; }
    public int LastDealingNumber { get; set; }
    public int LastEntryNumber { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

/// <summary>A person who may see the combined figures. It gives no right in any company of the group.</summary>
public class FinanceGroupMember
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
}

/// <summary>A company belongs to one group at most.</summary>
public class FinanceGroupCompany
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
}

/// <summary>
/// The share of a company the group owns from a day on. The first one brings the company into the group, a share of zero is
/// its sale. One person enters it and another approves it; after that it never changes, so an earlier report stays the same.
/// </summary>
public class FinanceOwnershipChange
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The group has this share from the start of the day.</summary>
    public DateOnly Date { get; set; }
    /// <summary>In percent, from 0 to 100.</summary>
    public decimal Share { get; set; }
    /// <summary>Paid for a larger share, or received for a smaller one, in the ledger currency of the parent.</summary>
    public decimal Price { get; set; }
    /// <summary>How much the cost of the investment in the parent's books changed. ORYX works it out at approval; below zero for a sale.</summary>
    public decimal Cost { get; set; }
    /// <summary>ORYX posts it in the books of the parent. Otherwise the books already hold it, for example in the opening balances.</summary>
    public bool PostInBooks { get; set; }
    public Guid? EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceGroupRateKind
{
    /// <summary>The rate on one day, for balances and for the day a share was bought or sold.</summary>
    Day,
    /// <summary>The average of a month, for income, costs and movements in equity.</summary>
    MonthAverage,
}

/// <summary>A rate the group uses to translate books kept in another currency. The companies' own rates are not used.</summary>
public class FinanceGroupRate
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public FinanceGroupRateKind Kind { get; set; }
    /// <summary>For an average, the first day of its month.</summary>
    public DateOnly Date { get; set; }
    /// <summary>One unit of the base currency equals <see cref="Rate"/> units of the quote currency. One of them is the group's.</summary>
    public Guid BaseCurrencyId { get; set; }
    public Currency BaseCurrency { get; set; }
    public Guid QuoteCurrencyId { get; set; }
    public Currency QuoteCurrency { get; set; }
    public decimal Rate { get; set; }
    [Required, StringLength(200)] public string Source { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>The accountant's yearly answer: does this currency have very high inflation? Then the usual translation may not be used (IAS 29).</summary>
public class FinanceGroupInflation
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public int Year { get; set; }
    public bool VeryHigh { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public DateTime DecidedAt { get; set; }
    public Guid DecidedById { get; set; }
    public User DecidedBy { get; set; }
}

public class FinanceGroupAccount
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    [Required, StringLength(20)] public string Number { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceStatementGroup Place { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>Says to which group account an account of a company belongs.</summary>
public class FinanceGroupAccountMatch
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public Guid CompanyId { get; set; }
    public Guid AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public Guid GroupAccountId { get; set; }
    public FinanceGroupAccount GroupAccount { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid UpdatedById { get; set; }
}

/// <summary>What one company of the group does with another.</summary>
public enum FinanceDealingKind
{
    Goods, Services, Loan, Interest,
    /// <summary>One company paid a cost of the other.</summary>
    PaidOnBehalf,
    Dividend,
    /// <summary>Money that settles earlier dealings.</summary>
    Payment,
    /// <summary>What two companies owe each other, set against each other by agreement. No money moves.</summary>
    SetOff,
}

public enum FinanceDealingStatus { AwaitingApproval, Sent, Accepted, Disputed, Withdrawn, Cancelled }

public enum FinanceDealingPriceBasis { NotStated, Cost, CostPlusMargin, MarketPrice }

/// <summary>
/// One document for both companies. One of them prepares and approves it, the other accepts it. Only then ORYX posts it, in
/// both books at once with the same amount, so what one is owed is always what the other owes.
/// </summary>
public class FinanceDealing
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    /// <summary>Set by the client, so sending the same form twice makes one dealing.</summary>
    public Guid RequestId { get; set; }
    /// <summary>The shared reference in both books.</summary>
    public int Number { get; set; }
    public FinanceDealingKind Kind { get; set; }
    /// <summary>Who is owed: the seller, the lender, the one who paid, or the one a payment goes to.</summary>
    public Guid ClaimCompanyId { get; set; }
    public FinanceCompany ClaimCompany { get; set; }
    /// <summary>Who owes, or who pays.</summary>
    public Guid DebtCompanyId { get; set; }
    public FinanceCompany DebtCompany { get; set; }
    /// <summary>The one of the two that prepared it. The other must accept.</summary>
    public Guid PreparedByCompanyId { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? DueDate { get; set; }
    [StringLength(100)] public string Document { get; set; }
    [Required, StringLength(400)] public string Description { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal Amount { get; set; }
    public FinanceDealingPriceBasis PriceBasis { get; set; }
    /// <summary>The agreement the price or the set-off rests on.</summary>
    [StringLength(300)] public string Agreement { get; set; }
    public List<FinanceDealingLot> Lots { get; set; } = [];
    /// <summary>For a cost paid for the other: where the one that owes records it. Only that company sees it.</summary>
    public Guid? CostAccountId { get; set; }
    public FinanceAccount CostAccount { get; set; }
    /// <summary>What each side recorded in its own ledger currency, and the rate it used. Set when both sides are posted.</summary>
    public decimal ClaimLedger { get; set; }
    public decimal DebtLedger { get; set; }
    public Guid? ClaimRateId { get; set; }
    public Guid? DebtRateId { get; set; }
    public FinanceDealingStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedById { get; set; }
    public User ApprovedBy { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public Guid? AcceptedById { get; set; }
    public User AcceptedBy { get; set; }
    /// <summary>Why it was disputed or withdrawn, and the answer of the company that prepared it.</summary>
    [StringLength(500)] public string Remark { get; set; }
    [StringLength(500)] public string Answer { get; set; }
    /// <summary>One company asked to cancel it. It stays until the other agrees.</summary>
    public Guid? CancelCompanyId { get; set; }
    public DateOnly? CancelDate { get; set; }
    [StringLength(500)] public string CancelReason { get; set; }
    public Guid? CancelAskedById { get; set; }
    public User CancelAskedBy { get; set; }
    public Guid? CancelAcceptedById { get; set; }
    public User CancelAcceptedBy { get; set; }
    public int Version { get; set; }
    public List<FinanceDealingPart> Parts { get; set; } = [];
}

/// <summary>Goods sold inside the group. The buyer gets its own batch with the same number, so profit and recall can follow it.</summary>
public class FinanceDealingLot
{
    /// <summary>The batch in the seller's books.</summary>
    public Guid LotId { get; set; }
    /// <summary>The key of the batch in the buyer's books.</summary>
    public string BuyerKey { get; set; }
    public string Number { get; set; }
    public string ItemKey { get; set; }
    public string ItemName { get; set; }
    public string Unit { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>The price of the whole quantity, in the currency of the dealing.</summary>
    public decimal Amount { get; set; }
}

/// <summary>What a payment or a set-off takes from an earlier dealing.</summary>
public class FinanceDealingPart
{
    public Guid Id { get; set; }
    public Guid DealingId { get; set; }
    public FinanceDealing Dealing { get; set; }
    public Guid SettlesId { get; set; }
    public FinanceDealing Settles { get; set; }
    /// <summary>In the currency of both dealings.</summary>
    public decimal Amount { get; set; }
    /// <summary>What it takes from each side's ledger balance. Set when posted.</summary>
    public decimal ClaimLedger { get; set; }
    public decimal DebtLedger { get; set; }
}

/// <summary>Joins a dealing to the entries it made, one in each company, and later to the entries that took them back.</summary>
public class FinanceDealingPosting
{
    public Guid Id { get; set; }
    public Guid DealingId { get; set; }
    public FinanceDealing Dealing { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
}

/// <summary>Lines of the combined statements that no account of a company holds.</summary>
public enum FinanceGroupLine
{
    Goodwill, EarlierResults, OwnershipChanges, TranslationReserve, OutsideOwners,
    /// <summary>The part of the profit that belongs to outside owners. It is shown under the profit and is not part of it.</summary>
    OutsideShareOfProfit,
    ExchangeBetweenCompanies,
    /// <summary>A company bought for less than its net assets.</summary>
    BargainPurchase,
}

/// <summary>An entry in the group's own book, such as a fair value or another accounting rule. No company's books change.</summary>
public class FinanceGroupEntry
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public Guid RequestId { get; set; }
    public int? Number { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    /// <summary>The company whose result it changes. Its outside owners then take their share.</summary>
    public Guid? CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public List<FinanceGroupEntryLine> Lines { get; set; } = [];
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public class FinanceGroupEntryLine
{
    /// <summary>Exactly one of the two is given.</summary>
    public Guid? GroupAccountId { get; set; }
    public FinanceGroupLine? Line { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

/// <summary>A saved version of the combined statements. One person prepares it, another publishes it, and it never changes.</summary>
public class FinanceGroupReport
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public FinanceGroup Group { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    /// <summary>Counts the versions for the same days.</summary>
    public int Version { get; set; }
    /// <summary>The whole report as it was calculated. Each reader gets only what they may see of it.</summary>
    [Required] public string Content { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}
