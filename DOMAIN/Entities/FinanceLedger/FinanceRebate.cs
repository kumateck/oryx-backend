using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What the steps of an agreement are counted in.</summary>
public enum FinanceRebateMeasure { Quantity, Value }

/// <summary>What a step gives: a percentage of the purchases, or an amount for each unit bought.</summary>
public enum FinanceRebateReward { Percentage, AmountPerUnit }

/// <summary>Whether a step counts for all purchases of the period once it is reached, or only for the part above it.</summary>
public enum FinanceRebateScope { AllPurchases, AboveStep }

/// <summary>
/// What a supplier promised to give back when enough is bought. Its terms never change once saved: a mistake is rejected, or
/// ended and entered again. A rebate lowers what the goods cost; it is not income. See docs/finance-ledger.md.
/// </summary>
public class FinanceRebateAgreement
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    /// <summary>The number of the signed agreement or letter.</summary>
    [Required, StringLength(100)] public string Reference { get; set; }
    /// <summary>Goods received from the first to the last day count, once quality control accepts them.</summary>
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    /// <summary>The items that count. Empty means everything the supplier delivers.</summary>
    public List<FinanceRebateItem> Items { get; set; } = [];
    /// <summary>The one unit of all its items, when quantity matters.</summary>
    [StringLength(30)] public string Unit { get; set; }
    public FinanceRebateMeasure Measure { get; set; }
    public FinanceRebateReward Reward { get; set; }
    public FinanceRebateScope Scope { get; set; }
    /// <summary>The purchases that growth is counted from. Each step is then a percentage above it.</summary>
    public decimal? GrowthBase { get; set; }
    public List<FinanceRebateStep> Steps { get; set; } = [];
    /// <summary>Days after the last day by which the claim must be with the supplier.</summary>
    public int ClaimDays { get; set; }
    /// <summary>Days after a claim by which the supplier must give the credit.</summary>
    public int CreditDays { get; set; }
    [StringLength(1000)] public string Notes { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    /// <summary>The last day that counts when the agreement stopped early. The day before the first one means that nothing counts.</summary>
    public DateOnly? EndedOn { get; set; }
    [StringLength(500)] public string EndReason { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? EndedById { get; set; }
    public User EndedBy { get; set; }

    public DateOnly LastDay => EndedOn ?? EndDate;
}

public class FinanceRebateItem { public string Key { get; set; } public string Name { get; set; } }

public class FinanceRebateStep
{
    /// <summary>A quantity, a value, or a percentage of growth. The step is reached at this very figure.</summary>
    public decimal From { get; set; }
    /// <summary>A percentage, or an amount for each unit.</summary>
    public decimal Reward { get; set; }
}

public enum FinanceRebateChangeKind
{
    /// <summary>The rebate the purchases so far should bring.</summary>
    Expected,
    /// <summary>The supplier gave less or more than was claimed.</summary>
    Difference,
}

/// <summary>
/// A change of the recorded rebate, prepared by one person and approved by another. Approving it posts the change to the goods it
/// is for. It keeps the purchases it was worked out from, so the figure can be proved later.
/// </summary>
public class FinanceRebateChange
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid AgreementId { get; set; }
    public FinanceRebateAgreement Agreement { get; set; }
    public FinanceRebateChangeKind Kind { get; set; }
    /// <summary>The claim a difference is on.</summary>
    public Guid? ClaimId { get; set; }
    public FinanceRebateClaim Claim { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>What counted towards the steps on that day.</summary>
    public decimal Counted { get; set; }
    /// <summary>What the whole period is expected to reach, when a step is counted on before it is reached.</summary>
    public decimal? ExpectedTotal { get; set; }
    /// <summary>The recorded rebate after this change, in the currency of the agreement. For a difference, what it changes the claim by.</summary>
    public decimal Total { get; set; }
    /// <summary>Above zero is more rebate, below zero is less.</summary>
    public decimal Amount { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public List<FinanceRebateShare> Shares { get; set; } = [];
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>The part of a change that belongs to one received batch.</summary>
public class FinanceRebateShare
{
    public Guid LotId { get; set; }
    public string Key { get; set; }
    public string Number { get; set; }
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>A rebate asked from the supplier. It is an open item in the ledger until the credit comes.</summary>
public class FinanceRebateClaim
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid AgreementId { get; set; }
    public FinanceRebateAgreement Agreement { get; set; }
    public int Number { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>In the currency of the agreement.</summary>
    public decimal Amount { get; set; }
    [StringLength(500)] public string Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }

    public string Document => $"RC-{Number:0000}";
}

/// <summary>A credit note of the supplier for a claim. It lowers what the company owes that supplier.</summary>
public class FinanceRebateCredit
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid ClaimId { get; set; }
    public FinanceRebateClaim Claim { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>The number on the credit note of the supplier.</summary>
    [Required, StringLength(100)] public string Document { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}
