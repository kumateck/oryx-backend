using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.OvertimeRequests;

public class OvertimeRequest : BaseEntity, IRequireApproval
{
    public string Code { get; set; }
    /// <summary>The same person can be on many requests; the links are in OvertimeRequestEmployees.</summary>
    public List<Employee> Employees { get; set; }
    public DateTime OvertimeDate { get; set; }
    public string StartTime { get; set; }
    public string EndTime { get; set; }
    public OvertimeStatus Status { get; set; } = OvertimeStatus.Pending;

    public string Justification { get; set; }

    public Guid DepartmentId { get; set; }

    public Department Department { get; set; }
    public List<OvertimeRequestApproval> Approvals { get; set; } = [];
    public bool Approved { get; set; }
    public ApprovalStatus ApprovalStatus { get; set; }

    public decimal TotalHours => OvertimeHours.Between(StartTime, EndTime);
}

public class OvertimeRequestApproval : ResponsibleApprovalStage
{
    public Guid Id { get; set; }

    public Guid OvertimeRequestId { get; set; }

    public OvertimeRequest LeaveRequest { get; set; }

    public Guid ApprovalId { get; set; }

    public Approval Approval { get; set; }
}

public enum OvertimeStatus
{
    Pending,
    Approved,
    Rejected,
    Expired
}
