using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// An approved payroll, brought into the books as totals. It never holds a person, a staff number or one person's pay:
/// groups with few people are joined before anything is saved. See docs/finance-ledger.md.
/// </summary>
public class FinancePayroll
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Set by the client, so sending the same form twice brings the payroll in once.</summary>
    public Guid RequestId { get; set; }
    public FinancePayrollKind Kind { get; set; }
    /// <summary>The number of the payroll as people know it. One live payroll has it.</summary>
    [Required, StringLength(60)] public string Reference { get; set; }
    /// <summary>Who is on this payroll, such as "All staff" or "Casual staff". Each has one regular payroll for a period.</summary>
    [Required, StringLength(60)] public string StaffGroup { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    /// <summary>The day of the entry, normally the last day of the period.</summary>
    public DateOnly Date { get; set; }
    /// <summary>The day net pay is due to staff.</summary>
    public DateOnly PayDate { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public int People { get; set; }
    public decimal GrossPay { get; set; }
    public decimal EmployerCost { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetPay { get; set; }
    public List<FinancePayrollItemTotal> Items { get; set; } = [];
    public List<FinancePayrollCost> Costs { get; set; } = [];
    public List<FinancePayrollDebt> Debts { get; set; } = [];
    public FinancePayrollSource Source { get; set; }
    /// <summary>The ORYX payroll run it came from. Empty for a sheet.</summary>
    public Guid? RunId { get; set; }
    /// <summary>Names the exact totals or file, so the same one is never brought in twice. The file itself is not kept.</summary>
    [Required, StringLength(64)] public string Fingerprint { get; set; }
    /// <summary>The payroll a correction is about.</summary>
    public Guid? CorrectsId { get; set; }
    public FinancePayroll Corrects { get; set; }
    public FinancePayrollStatus Status { get; set; }
    /// <summary>The fact that posts it, once approved.</summary>
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinancePayrollKind { Regular, OffCycle, Correction }
public enum FinancePayrollSource { OryxRun, Sheet }
/// <summary>Reversed is noted when the payroll is brought in again after its entry was reversed.</summary>
public enum FinancePayrollStatus { AwaitingApproval, Approved, Rejected, Reversed }

public class FinancePayrollItemTotal
{
    public string Name { get; set; }
    public FinancePayItemKind Kind { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>What one part of the company cost. Few people are joined with others, so it never shows one person.</summary>
public class FinancePayrollCost
{
    public string Department { get; set; }
    public string WorkCentre { get; set; }
    public Guid AccountId { get; set; }
    /// <summary>The ORYX department, when the cost is of that one alone. Its cost centre goes on the entry line.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? DepartmentId { get; set; }
    /// <summary>Pay and employer costs together. Apart, the second could show the pay of a few.</summary>
    public decimal Amount { get; set; }
}

public class FinancePayrollDebt
{
    public FinanceAccountRole Use { get; set; }
    /// <summary>Who is owed, such as the tax authority. Net pay is owed to staff as one total.</summary>
    public string Body { get; set; }
    /// <summary>Below zero when a correction lowers the debt.</summary>
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; }
}

/// <summary>What a line of a payroll is and where it goes in the books.</summary>
public class FinancePayItem
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Written on the sheet. ORYX payroll runs use the codes of the usual items.</summary>
    [Required, StringLength(40)] public string Code { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    public FinancePayItemKind Kind { get; set; }
    /// <summary>The debt a deduction or an employer cost makes. Empty for pay.</summary>
    public FinanceAccountRole? Use { get; set; }
    [StringLength(100)] public string Body { get; set; }
    /// <summary>The day of the next month it must be paid by. Empty takes the last day of that month.</summary>
    public int? DueDay { get; set; }
    /// <summary>The account its cost goes to. Empty takes the accounts of the department.</summary>
    public Guid? AccountId { get; set; }
    public FinanceAccount Account { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

public enum FinancePayItemKind { Pay, Deduction, EmployerCost }

/// <summary>Where the cost of a department goes. Its parts add up to 100 percent.</summary>
public class FinancePayDepartment
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    /// <summary>The ORYX department it stands for, so a payroll run finds it.</summary>
    public Guid? DepartmentId { get; set; }
    public List<FinancePayDepartmentPart> Parts { get; set; } = [];
    public bool IsClosed { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

public class FinancePayDepartmentPart
{
    public Guid AccountId { get; set; }
    /// <summary>The work centre of the production rates, so the actual cost can be compared with the rate.</summary>
    public string WorkCentre { get; set; }
    public decimal Percent { get; set; }
}

/// <summary>
/// One change of the fewest people a payroll figure may stand for. The newest approved change counts for payrolls brought in
/// after it; without one the default counts. A change always needs another person and is never edited, so it is also the history.
/// </summary>
public class FinancePayrollGroupChange
{
    public const int Default = 5, Lowest = 3, Highest = 100;
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The number in use when the change was asked for.</summary>
    public int OldPeople { get; set; }
    public int People { get; set; }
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

/// <summary>What is owed to staff on a day for leave or for the end of their service, as one total. ORYX posts the change.</summary>
public class FinanceStaffProvision
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public FinanceStaffProvisionKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    /// <summary>The whole amount owed on that day, not the change.</summary>
    public decimal Amount { get; set; }
    public int People { get; set; }
    /// <summary>How it was worked out, such as "Days not taken at daily pay".</summary>
    [Required, StringLength(300)] public string Basis { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceStaffProvisionKind { Leave, EndOfService }
