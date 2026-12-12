namespace DOMAIN.Entities.Employees;

/// <summary>Somebody who works here now, with only what is needed to pick the right person in a form.</summary>
public class PersonChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
}
