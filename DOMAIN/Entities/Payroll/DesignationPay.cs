using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using DOMAIN.Entities.Designations;

namespace DOMAIN.Entities.Payroll;

public class DesignationPay
{
    [Key, ForeignKey(nameof(Designation))] public Guid DesignationId { get; set; }
    public Designation Designation { get; set; }
    public Guid SetBy { get; set; }
    [ConcurrencyCheck] public Guid Revision { get; set; }
    public string DefaultsJson { get; set; }
}

public record PayDefaults(decimal BasicSalary, DateTime EffectiveFrom, List<CreateCompensationAllowanceRequest> Allowances, Guid? Revision);
public record DesignationPayRow(Guid Id, string Name, PayDefaults Defaults);
