using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>Why a lease is not put on the balance sheet, if it is not.</summary>
public enum FinanceLeaseExemption { None, ShortTerm, LowValue }

public enum FinanceLeaseStatus { AwaitingApproval, Active, Ended, Refused }

/// <summary>
/// A contract to use something of somebody else. Its debt is the sum of its <see cref="FinanceLeaseMove"/> rows, and the right
/// to use it is a <see cref="FinanceAsset"/> of its own.
/// </summary>
public class FinanceLease
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    [Required, StringLength(40)] public string Number { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    [Required, StringLength(200)] public string Lessor { get; set; }
    [StringLength(100)] public string Contract { get; set; }
    public Guid ClassId { get; set; }
    public FinanceAssetClass Class { get; set; }
    public bool Factory { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public FinanceLeaseExemption Exemption { get; set; }
    /// <summary>The company may buy the asset at the end. A lease like this is never a short one.</summary>
    public bool PurchaseOption { get; set; }
    public FinanceLeaseStatus Status { get; set; }
    /// <summary>Paid to get the lease, and received from the lessor, in the currency of the lease. Both change the asset only.</summary>
    public decimal StartCosts { get; set; }
    public decimal Incentive { get; set; }
    /// <summary>What the thing costs when new, in the ledger currency. Asked for when the company limits leases of low value.</summary>
    public decimal? NewValue { get; set; }
    /// <summary>The terms used now. Earlier ones stay on record.</summary>
    public Guid? TermsId { get; set; }
    public FinanceLeaseTerms Terms { get; set; }
    public Guid? AssetId { get; set; }
    public DateOnly? EndedOn { get; set; }
    [StringLength(1000)] public string Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What is still to be paid from a day on, and at what rate it is discounted. It never changes; a change of the lease makes the next one.</summary>
public class FinanceLeaseTerms
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid LeaseId { get; set; }
    public FinanceLease Lease { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly EndsOn { get; set; }
    /// <summary>The effective rate of a year: 0.10 is 10%.</summary>
    public decimal YearRate { get; set; }
    public List<FinanceLeasePayment> Payments { get; set; } = [];
    /// <summary>What the payments were worth on the first day, not rounded, so no cent is lost on the way.</summary>
    public decimal Opening { get; set; }
    /// <summary>Over how many months the right to use is depreciated.</summary>
    public int AssetMonths { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class FinanceLeasePayment { public DateOnly Date { get; set; } public decimal Amount { get; set; } }

public enum FinanceLeaseChangeKind { Payment, Terms, End }

/// <summary>A payment, a change of the contract or its early end. It takes effect when another person approves it, with its ledger entry.</summary>
public class FinanceLeaseChange
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid LeaseId { get; set; }
    public FinanceLease Lease { get; set; }
    public FinanceLeaseChangeKind Kind { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    /// <summary>What was paid: rent, or the penalty for ending early. In the currency of the lease.</summary>
    public decimal Amount { get; set; }
    public decimal? YearRate { get; set; }
    public DateOnly? EndsOn { get; set; }
    public List<FinanceLeasePayment> Payments { get; set; } = [];
    /// <summary>The part of the leased thing that is given back: 0.25 is a quarter.</summary>
    public decimal GivenBack { get; set; }
    public FinanceAssetChangeStatus Status { get; set; }
    public Guid? EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    /// <summary>The terms of the lease and of its asset before, so a reversal can put them back.</summary>
    public Guid? BeforeTermsId { get; set; }
    public Guid? BeforeAssetTermsId { get; set; }
    public Guid? AfterTermsId { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What one entry did to the debt of one lease. Rows never change; a reversal adds the exact opposite.</summary>
public class FinanceLeaseMove
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public Guid LeaseId { get; set; }
    public FinanceLease Lease { get; set; }
    /// <summary>The change of the debt in the currency of the lease, and in the ledger currency.</summary>
    public decimal Amount { get; set; }
    public decimal Value { get; set; }
    /// <summary>The terms the payment falls under.</summary>
    public Guid? TermsId { get; set; }
    /// <summary>What was paid, in the currency of the lease, and the day interest on it stops. A reversal keeps that day.</summary>
    public decimal PaidAmount { get; set; }
    public DateOnly? PaidOn { get; set; }
    /// <summary>In the ledger currency, for the disclosure figures. An exchange loss is above zero, because it adds to the debt.</summary>
    public decimal Interest { get; set; }
    public decimal Exchange { get; set; }
    public decimal Paid { get; set; }
    /// <summary>The cost of a lease that is not on the balance sheet.</summary>
    public decimal Rent { get; set; }
    public decimal Result { get; set; }
}
