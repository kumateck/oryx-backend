using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>A part of a company that costs and income are counted for, usually a department. Entry lines name it; it is optional.</summary>
public class FinanceCostCentre
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Short and fixed, so files and other programs can rely on it.</summary>
    [Required, StringLength(20)] public string Code { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    /// <summary>The department whose daily work counts here. A department has at most one cost centre in a company.</summary>
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }
    /// <summary>The person who answers for it, and may see its own budget.</summary>
    public Guid? ManagerId { get; set; }
    public User Manager { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
    public int Version { get; set; }
}

public class FinanceCostCentreDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Department { get; set; }
    public Guid? ManagerId { get; set; }
    public string Manager { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class CreateFinanceCostCentreRequest
{
    public string Code { get; set; }
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    /// <summary>Somebody with access to the company.</summary>
    public Guid? ManagerId { get; set; }
}

public class EditFinanceCostCentreRequest
{
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? ManagerId { get; set; }
    /// <summary>A closed cost centre takes no new entries. It can be opened again.</summary>
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

/// <summary>The people and departments a cost centre can be given to.</summary>
public class FinanceCostCentreChoicesDto
{
    public List<FinanceOptionDto> Departments { get; set; } = [];
    public List<FinanceOptionDto> People { get; set; } = [];
}
