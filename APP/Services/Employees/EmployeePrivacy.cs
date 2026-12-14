using AutoMapper;
using DOMAIN.Entities.Children;
using DOMAIN.Entities.EmergencyContacts;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Persons;
using DOMAIN.Entities.Reports.HumanResource;
using DOMAIN.Entities.Siblings;

namespace APP.Services.Employees;

/// <summary>
/// The employee details only HR needs: bank account, identity numbers, birth date, address, marital status, religion and
/// family. They are left out of every employee response unless the mapping asks for them, so a screen that only needs a
/// name never receives them. Viewing them takes <c>CanViewEmployeePrivateDetails</c>; people always see their own.
/// </summary>
public static class EmployeePrivacy
{
    private const string Include = "IncludeEmployeePrivateDetails";

    public static void IncludePrivateDetails(this IMappingOperationOptions options) => options.Items[Include] = true;

    public static bool IncludesPrivateDetails(this ResolutionContext context) =>
        context.TryGetItems(out var items) && items.ContainsKey(Include);

    public static void Hide(EmployeeDto employee)
    {
        employee.BankAccountNumber = null;
        employee.SsnitNumber = null;
        employee.GhanaCardNumber = null;
        employee.DateOfBirth = null;
        employee.ResidentialAddress = null;
        employee.MaritalStatus = null;
        employee.Religion = null;
        employee.Mother = null;
        employee.Father = null;
        employee.Spouse = null;
        employee.EmergencyContact = null;
        employee.NextOfKin = null;
        employee.Children = [];
        employee.Siblings = [];
    }

    public static void Hide(EmployeeMasterListReportDto row)
    {
        row.BankAccountNumber = null;
        row.SsnitNumber = null;
        row.GhanaCardNumber = null;
        row.DateOfBirth = null;
        row.MaritalStatus = null;
        row.Religion = null;
    }

    /// <summary>
    /// Puts the stored private details back into an update from someone who cannot see them. Their form was empty there,
    /// so saving it as sent would erase the details.
    /// </summary>
    public static void KeepStored(UpdateEmployeeRequest request, Employee stored, IMapper mapper)
    {
        request.BankAccountNumber = stored.BankAccountNumber;
        request.SsnitNumber = stored.SsnitNumber;
        request.GhanaCardNumber = stored.GhanaCardNumber;
        request.DateOfBirth = stored.DateOfBirth;
        request.ResidentialAddress = stored.ResidentialAddress;
        request.MaritalStatus = stored.MaritalStatus;
        request.Religion = stored.Religion;
        request.Mother = mapper.Map<PersonDto>(stored.Mother);
        request.Father = mapper.Map<PersonDto>(stored.Father);
        request.Spouse = mapper.Map<PersonDto>(stored.Spouse);
        request.EmergencyContact = mapper.Map<EmergencyContactDto>(stored.EmergencyContact);
        request.NextOfKin = mapper.Map<EmergencyContactDto>(stored.NextOfKin);
        request.Children = mapper.Map<List<ChildDto>>(stored.Children);
        request.Siblings = mapper.Map<List<SiblingDto>>(stored.Siblings);
    }
}
