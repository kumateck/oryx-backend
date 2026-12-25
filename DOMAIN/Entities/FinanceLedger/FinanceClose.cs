using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// One person's signature under one task of a month, with what they saw. It never changes; signing again adds another, and
/// the newest one counts. It stands only while what was seen is still true.
/// </summary>
public class FinanceCloseSignature
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid PeriodId { get; set; }
    public FinancePeriod Period { get; set; }
    /// <summary>How often the month had been reopened. After a reopening every task is signed again.</summary>
    public int Round { get; set; }
    /// <summary>The key of the check or task, such as "bank-agreed".</summary>
    [Required, StringLength(60)] public string Task { get; set; }
    public FinanceCloseResult Result { get; set; }
    /// <summary>What proves it: a document number, a file name or an explanation.</summary>
    [Required, StringLength(1000)] public string Evidence { get; set; }
    /// <summary>A mark of the figures the person signed for. When it differs from today's, the task must be signed again.</summary>
    [Required, StringLength(200)] public string Seen { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

public enum FinanceCloseResult { Done, NotNeeded, Problem }

/// <summary>One closing of a month, with every check as it stood. A month closed again after a reopening has another one.</summary>
public class FinancePeriodClosing
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid PeriodId { get; set; }
    public FinancePeriod Period { get; set; }
    public int Round { get; set; }
    /// <summary>The last entry number given when the month closed. No entry of the month can have a higher one.</summary>
    public int LastEntryNumber { get; set; }
    public List<FinanceClosedTask> Tasks { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

/// <summary>A check as it stood when the month closed, kept in words so later changes of names do not touch it.</summary>
public class FinanceClosedTask
{
    public string Key { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    public FinanceCloseResult? Result { get; set; }
    public string Evidence { get; set; }
    public string SignedBy { get; set; }
    public DateTime? SignedAt { get; set; }
}

/// <summary>A request to open a closed month again. The month opens only when another person approves it.</summary>
public class FinancePeriodReopening
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid PeriodId { get; set; }
    public FinancePeriod Period { get; set; }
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
