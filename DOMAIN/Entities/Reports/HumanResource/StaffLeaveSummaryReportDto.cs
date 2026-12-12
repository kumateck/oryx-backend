namespace DOMAIN.Entities.Reports.HumanResource;

public class StaffLeaveSummaryReportDto
{
    public List<StaffLeaveSummaryDto> Departments { get; set; } = [];
}

public class StaffLeaveSummaryDto
{
    public string DepartmentName { get; set; }
    public int StaffDueForLeave { get; set; }
    public decimal TotalLeaveEntitlement { get; set; }
    public int DaysUsed { get; set; }
    public decimal DaysLeft => TotalLeaveEntitlement - DaysUsed;
    public double PercentUsed => TotalLeaveEntitlement > 0 ? (double)(DaysUsed / TotalLeaveEntitlement * 100) : 0;
    public double PercentLeft => 100 - PercentUsed;
}