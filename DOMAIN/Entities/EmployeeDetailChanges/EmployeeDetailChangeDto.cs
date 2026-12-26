using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.EmployeeDetailChanges;

/// <summary>The new values an employee asks for. A value left empty, or the same as today, is not a change.</summary>
public class RequestDetailChangeRequest
{
    public DetailChangeKind Kind { get; set; }
    public string FirstName { get; set; }
    public string LastName { get; set; }
    public string PhoneNumber { get; set; }
    public string ResidentialAddress { get; set; }
    public string Region { get; set; }
    public MaritalStatus? MaritalStatus { get; set; }
    public DetailContactRequest EmergencyContact { get; set; }
    public DetailContactRequest NextOfKin { get; set; }
    public string BankName { get; set; }
    public string BankBranch { get; set; }
    public string BankAccountNumber { get; set; }
    public string SsnitNumber { get; set; }
    public string GhanaCardNumber { get; set; }
    public string Reason { get; set; }
    public string Other { get; set; }
}

public class DetailContactRequest
{
    public string FullName { get; set; }
    public string ContactNumber { get; set; }
    public string Relationship { get; set; }
    public string ResidentialAddress { get; set; }
}

public class DecideDetailChangeRequest
{
    public string Note { get; set; }
}

/// <summary>The signed-in person's own details and what they asked to change.</summary>
public class MyDetailsDto
{
    /// <summary>False when the login is not linked to an employee.</summary>
    public bool IsEmployee { get; set; }
    public string Name { get; set; }
    public string StaffNumber { get; set; }
    /// <summary>False until HR sets up the person's pay, which holds the account salaries are paid to.</summary>
    public bool HasPay { get; set; }
    public List<DetailValueDto> Values { get; set; } = [];
    public List<EmployeeDetailChangeDto> Requests { get; set; } = [];
}

public class DetailValueDto
{
    public DetailField Field { get; set; }
    public DetailChangeKind Kind { get; set; }
    public string Value { get; set; }
}

public class EmployeeDetailChangeDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string StaffName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public DetailChangeKind Kind { get; set; }
    public DetailChangeStatus Status { get; set; }
    public string Reason { get; set; }
    public string Other { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionNote { get; set; }
    /// <summary>The signed-in person's own request, which somebody else decides.</summary>
    public bool IsMine { get; set; }
    public List<EmployeeDetailChangeLineDto> Lines { get; set; } = [];
}

public class EmployeeDetailChangeLineDto
{
    public DetailField Field { get; set; }
    public string OldValue { get; set; }
    public string NewValue { get; set; }
}
