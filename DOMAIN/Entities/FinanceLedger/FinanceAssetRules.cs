using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a company chose. A class uses the first seven, the leases use the last two.</summary>
public class FinanceAssetRuleValues
{
    public FinanceDepreciationMethod Method { get; set; }
    public int? LifeMonths { get; set; }
    /// <summary>The part of the value that goes in a year with a reducing balance: 0.25 is 25%.</summary>
    public decimal? YearRate { get; set; }
    /// <summary>What is left at the end, as a part of the cost.</summary>
    public decimal ResidualShare { get; set; }
    /// <summary>Its depreciation is factory overhead and becomes part of the cost of batches.</summary>
    public bool Factory { get; set; }
    /// <summary>Depreciation starts in the month after the asset is ready. Otherwise the month in which it is ready counts whole.</summary>
    public bool FromNextMonth { get; set; }
    /// <summary>The class in the tax book, by its key in the country's tax file.</summary>
    [StringLength(20)] public string TaxClass { get; set; }
    /// <summary>A lease of at most this many months may stay off the balance sheet. Zero means that none may.</summary>
    public int? ShortMonths { get; set; }
    /// <summary>The most a leased thing costs when new, in the ledger currency, to stay off the balance sheet for its low value. Empty sets no limit.</summary>
    public decimal? LowValue { get; set; }
}

/// <summary>One set of rules of a class of assets, or of the leases when it names no class. It counts from a day on, once another person approved it.</summary>
public class FinanceAssetRule
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid? ClassId { get; set; }
    public FinanceAssetClass Class { get; set; }
    /// <summary>The rules it replaces.</summary>
    public Guid? BasedOnId { get; set; }
    public FinanceAssetRule BasedOn { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceAssetRuleValues Values { get; set; } = new();
    [StringLength(500)] public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public class FinanceAssetRuleDto
{
    public Guid Id { get; set; }
    public Guid? ClassId { get; set; }
    public string Class { get; set; }
    public DateOnly FromDate { get; set; }
    public FinanceAssetRuleValues Values { get; set; }
    /// <summary>The rules before this change. Empty for the first ones.</summary>
    public FinanceAssetRuleValues Before { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceAssetRuleSetDto
{
    public FinanceAssetRuleDto InUse { get; set; }
    /// <summary>Approved, and starts on a later day.</summary>
    public FinanceAssetRuleDto Next { get; set; }
    public FinanceAssetRuleDto Waiting { get; set; }
}

public class FinanceLeaseRulesDto
{
    public FinanceOptionDto Currency { get; set; }
    /// <summary>What counts while the company has set nothing.</summary>
    public FinanceAssetRuleValues Usual { get; set; }
    public FinanceAssetRuleSetDto Rules { get; set; }
}

public class AskFinanceAssetRulesRequest
{
    public DateOnly FromDate { get; set; }
    public FinanceAssetRuleValues Values { get; set; }
    public string Reason { get; set; }
    /// <summary>The newest approved rules the person saw.</summary>
    public Guid? BasedOn { get; set; }
}

public class CreateFinanceAssetClassRequest
{
    public string Name { get; set; }
    /// <summary>Fixed once the class exists.</summary>
    public FinanceAssetKind Kind { get; set; }
    /// <summary>The first rules. The class can be used once another person approved them.</summary>
    public AskFinanceAssetRulesRequest Rules { get; set; }
}
