using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// One change of one setting of a company. The newest approved change is the value in use; without one the default counts.
/// A change always needs another person, is never edited and never deleted, so the table is also the history.
/// </summary>
public class FinanceSettingChange
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Such as "approval.entry" or "close.bank-agreed". A company's own close task is "task." and its number.</summary>
    [Required, StringLength(60)] public string Key { get; set; }
    /// <summary>The value in use when the change was asked for. Null for a new close task.</summary>
    [StringLength(2000)] public string OldValue { get; set; }
    [Required, StringLength(2000)] public string Value { get; set; }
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

public enum FinanceSettingKind { Switch, Choice, Number }

/// <summary>A task of the month close that a company added itself.</summary>
public class FinanceOwnCloseTask
{
    public string Name { get; set; }
    public string Detail { get; set; }
    /// <summary>The only person who may sign it, or null for everyone with the right to sign.</summary>
    public Guid? SignerId { get; set; }
    public bool InUse { get; set; } = true;
}
