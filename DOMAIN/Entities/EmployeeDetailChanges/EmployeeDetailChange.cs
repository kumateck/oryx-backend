using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.EmployeeDetailChanges;

/// <summary>
/// What an employee asks HR to change on their own record. One request covers one group of details, so it reaches only the
/// people who may see and change that group. The record changes when the request is approved, and the request keeps both values.
/// </summary>
public class EmployeeDetailChange : BaseEntity
{
    public const int LongestNote = 500;
    public const int LongestOther = 1000;

    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public DetailChangeKind Kind { get; set; }
    public DetailChangeStatus Status { get; set; }
    [StringLength(LongestNote)] public string Reason { get; set; }
    /// <summary>Anything without a field of its own, such as a new child. Whoever approves enters it on the record.</summary>
    [StringLength(LongestOther)] public string Other { get; set; }
    public List<EmployeeDetailChangeLine> Lines { get; set; } = [];
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(LongestNote)] public string DecisionNote { get; set; }
}

public class EmployeeDetailChangeLine
{
    public Guid Id { get; set; }
    public Guid EmployeeDetailChangeId { get; set; }
    public EmployeeDetailChange EmployeeDetailChange { get; set; }
    public DetailField Field { get; set; }
    [StringLength(200)] public string OldValue { get; set; }
    [StringLength(200)] public string NewValue { get; set; }
}

/// <summary>The same groups as the private details of an employee. Names and contact numbers go with the personal ones.</summary>
public enum DetailChangeKind
{
    Personal,
    Bank,
    Identity
}

public enum DetailChangeStatus
{
    Waiting,
    Approved,
    Rejected,
    Withdrawn
}

public enum DetailField
{
    FirstName,
    LastName,
    PhoneNumber,
    ResidentialAddress,
    Region,
    MaritalStatus,
    EmergencyContactName,
    EmergencyContactNumber,
    EmergencyContactRelationship,
    EmergencyContactAddress,
    NextOfKinName,
    NextOfKinNumber,
    NextOfKinRelationship,
    NextOfKinAddress,
    BankName,
    BankBranch,
    BankAccountNumber,
    SsnitNumber,
    GhanaCardNumber
}
