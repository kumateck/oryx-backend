using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.EmploymentContracts;

public enum ContractKind
{
    Permanent,
    FixedTerm,
    /// <summary>Casual or temporary work.</summary>
    Temporary
}

/// <summary>The terms somebody works under. A person has one current contract; a new one closes the one before it.</summary>
public class EmploymentContract : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public ContractKind Kind { get; set; }
    public DateTime StartDate { get; set; }

    /// <summary>The last day agreed. A permanent contract has none.</summary>
    public DateTime? EndDate { get; set; }
    public DateTime? ProbationEndDate { get; set; }
    public DateTime? ConfirmedOn { get; set; }
    public Guid? ConfirmedById { get; set; }
    public User ConfirmedBy { get; set; }

    /// <summary>The day it stopped counting, because another contract followed or the person left. Null while it is current.</summary>
    public DateTime? ClosedOn { get; set; }
    [StringLength(1000)] public string Note { get; set; }
}

/// <summary>Company-wide figures for contracts. One row; the defaults stand until somebody saves.</summary>
public class EmploymentRules : BaseEntity
{
    public int ProbationMonths { get; set; } = 6;
    public int FixedTermMonths { get; set; } = 12;
    public int TemporaryMonths { get; set; } = 3;

    /// <summary>Temporary work for this long without a break is treated as permanent by law.</summary>
    public int TemporaryLimitMonths { get; set; } = 6;

    /// <summary>How many days ahead to remind about an ending contract, an ending probation or the temporary work limit.</summary>
    public int ReminderDays { get; set; } = 30;
    public int NoticeDays { get; set; } = 30;
}

/// <summary>What changed about a person's job on a day. The names are kept as they were.</summary>
public class JobHistoryEntry : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public DateTime Date { get; set; }
    [StringLength(60)] public string What { get; set; }
    [StringLength(300)] public string From { get; set; }
    [StringLength(300)] public string To { get; set; }
}

public class SaveEmploymentContractRequest
{
    public Guid EmployeeId { get; set; }
    public ContractKind Kind { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? ProbationEndDate { get; set; }
    public string Note { get; set; }
}

public class ConfirmEmploymentRequest
{
    /// <summary>The day the person was confirmed.</summary>
    public DateTime Date { get; set; }
}

public class ExtendProbationRequest
{
    public DateTime ProbationEndDate { get; set; }
    public string Reason { get; set; }
}

public class EmploymentRulesDto
{
    public int ProbationMonths { get; set; }
    public int FixedTermMonths { get; set; }
    public int TemporaryMonths { get; set; }
    public int TemporaryLimitMonths { get; set; }
    public int ReminderDays { get; set; }
    public int NoticeDays { get; set; }
}

public enum ContractAttention
{
    None,
    NoContract,
    ContractEnding,
    ContractOver,
    ProbationEnding,
    ProbationOver,
    /// <summary>Close to, or past, the longest time somebody may work as temporary staff.</summary>
    TemporaryLimit
}

public class EmploymentContractListDto
{
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public string Designation { get; set; }
    public ContractKind? Kind { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? ProbationEndDate { get; set; }
    public DateTime? ConfirmedOn { get; set; }
    public ContractAttention Attention { get; set; }

    /// <summary>The date <see cref="Attention"/> is about.</summary>
    public DateTime? AttentionDate { get; set; }
}

public class EmploymentContractDto
{
    public Guid Id { get; set; }
    public ContractKind Kind { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? ProbationEndDate { get; set; }
    public DateTime? ConfirmedOn { get; set; }
    public string ConfirmedBy { get; set; }
    public DateTime? ClosedOn { get; set; }
    public string Note { get; set; }
}

public class JobHistoryDto
{
    public Guid Id { get; set; }
    public DateTime Date { get; set; }
    public string What { get; set; }
    public string From { get; set; }
    public string To { get; set; }
    public string RecordedBy { get; set; }
}

public class EmploymentFileDto : EmploymentContractListDto
{
    public DateTime DateEmployed { get; set; }
    public EmployeeStatus Status { get; set; }
    public List<EmploymentContractDto> Contracts { get; set; } = [];
    public List<JobHistoryDto> History { get; set; } = [];
    /// <summary>The usual lengths, to fill in a new contract.</summary>
    public EmploymentRulesDto Rules { get; set; }
}
