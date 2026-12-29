using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Leavers;

public enum LeaverStatus
{
    Open,
    Completed,
    Cancelled
}

/// <summary>Somebody leaving, from notice to the last day. Their record and sign-in close when it is completed.</summary>
public class LeaverCase : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public EmployeeInactiveStatus Reason { get; set; }
    public DateTime NoticeDate { get; set; }
    public DateTime LastDay { get; set; }
    [StringLength(2000)] public string Note { get; set; }
    public LeaverStatus Status { get; set; }
    public List<LeaverItem> Items { get; set; } = [];

    /// <summary>Unused leave to pay out, as HR decided it.</summary>
    public decimal? LeaveDaysToPay { get; set; }
    [StringLength(2000)] public string FinalPayNote { get; set; }

    /// <summary>The unused leave when the case was completed.</summary>
    public decimal? LeaveLeft { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    [StringLength(1000)] public string CancelReason { get; set; }
}

/// <summary>One thing to hand back or sign off, copied from the checklist when the case starts.</summary>
public class LeaverItem
{
    public Guid Id { get; set; }
    public Guid LeaverCaseId { get; set; }
    public LeaverCase LeaverCase { get; set; }
    public int Order { get; set; }
    [StringLength(200)] public string Name { get; set; }

    /// <summary>The department that signs it off. HR does when empty.</summary>
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }
    public DateTime? ClearedAt { get; set; }
    public Guid? ClearedById { get; set; }
    public User ClearedBy { get; set; }
    [StringLength(1000)] public string Note { get; set; }
}

public class LeaverChecklistItem : BaseEntity
{
    public int Order { get; set; }
    [StringLength(200)] public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }
}

public class LeaverChecklistItemDto
{
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Department { get; set; }
}

public class LeaverChecklistDto
{
    public List<LeaverChecklistItemDto> Items { get; set; } = [];

    /// <summary>The departments a line can belong to.</summary>
    public List<LeaverDepartmentDto> Departments { get; set; } = [];
}

public class LeaverDepartmentDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

public class SaveLeaverChecklistRequest
{
    public List<LeaverChecklistItemDto> Items { get; set; } = [];
}

public class LeaverOptionsDto
{
    public List<PersonChoiceDto> People { get; set; } = [];

    /// <summary>The company's usual notice, to suggest a last day.</summary>
    public int NoticeDays { get; set; }
}

public class StartLeaverRequest
{
    public Guid EmployeeId { get; set; }
    public EmployeeInactiveStatus Reason { get; set; }
    public DateTime NoticeDate { get; set; }
    public DateTime LastDay { get; set; }
    public string Note { get; set; }
}

public class UpdateLeaverRequest
{
    public EmployeeInactiveStatus Reason { get; set; }
    public DateTime NoticeDate { get; set; }
    public DateTime LastDay { get; set; }
    public string Note { get; set; }
    public decimal? LeaveDaysToPay { get; set; }
    public string FinalPayNote { get; set; }
}

public class ClearLeaverItemRequest
{
    public bool Cleared { get; set; }
    public string Note { get; set; }
}

public class CancelLeaverRequest
{
    public string Reason { get; set; }
}

public class LeaverListDto
{
    public Guid Id { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public DateTime LastDay { get; set; }
    public LeaverStatus Status { get; set; }
    public int Items { get; set; }
    public int Cleared { get; set; }
}

public class LeaverItemDto
{
    public bool NotApplicable { get; set; }
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Department { get; set; }
    public DateTime? ClearedAt { get; set; }
    public string ClearedBy { get; set; }
    public string Note { get; set; }

    /// <summary>Whether the signed-in person signs this item off.</summary>
    public bool IsMine { get; set; }
}

public class LeaverDto : LeaverListDto
{
    public Guid EmployeeId { get; set; }
    public string Designation { get; set; }
    public List<LeaverItemDto> Checklist { get; set; } = [];

    /// <summary>The private part, only for people who manage leavers.</summary>
    public LeaverDetailsDto Details { get; set; }
}

public class LeaverDetailsDto
{
    public EmployeeInactiveStatus Reason { get; set; }
    public DateTime NoticeDate { get; set; }
    public string Note { get; set; }
    public decimal LeaveLeft { get; set; }
    /// <summary>Owed on staff loans. Empty when nothing is owed or the reader may not see loans.</summary>
    public decimal? LoanLeft { get; set; }
    public decimal? LeaveDaysToPay { get; set; }
    public string FinalPayNote { get; set; }
    public string ClosedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string CancelReason { get; set; }
}
