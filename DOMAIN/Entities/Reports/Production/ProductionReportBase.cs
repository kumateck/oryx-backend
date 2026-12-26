namespace DOMAIN.Entities.Reports.Production;

/// <summary>What the production batch reports have in common: the days, one production department or all, and one product or all.</summary>
public class ProductionReportFilter
{
    /// <summary>First and last day (UTC), both included. Without them the report covers this month and the two before it.</summary>
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? ProductId { get; set; }
}

public abstract class ProductionReportDto
{
    public DateTime GeneratedAt { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    /// <summary>The department shown, or null for all. A production user always gets their own.</summary>
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public bool OwnDepartmentOnly { get; set; }
    public Guid? ProductId { get; set; }
    public string ProductName { get; set; }
    /// <summary>The departments and products that can be chosen.</summary>
    public List<ProductionReportChoiceDto> Departments { get; set; } = [];
    public List<ProductionReportChoiceDto> Products { get; set; } = [];
}

public class ProductionReportChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

/// <summary>A batch as every production report names it.</summary>
public abstract class ProductionReportBatchDto
{
    public Guid BatchId { get; set; }
    public string BatchNumber { get; set; }
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public string DepartmentName { get; set; }
    public bool HalfBatch { get; set; }
}
