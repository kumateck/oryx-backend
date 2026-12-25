using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Children;
using DOMAIN.Entities.EmergencyContacts;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Persons;
using DOMAIN.Entities.Reports.HumanResource;
using DOMAIN.Entities.Siblings;

namespace APP.Services.Employees;

/// <summary>The groups of private details. Each is seen and changed with its own permission.</summary>
[Flags]
public enum PrivateDetails
{
    None = 0,
    /// <summary>Birth date, address, marital status, religion and family.</summary>
    Personal = 1,
    Bank = 2,
    /// <summary>SSNIT and Ghana Card numbers.</summary>
    Identity = 4,
    All = Personal | Bank | Identity,
}

/// <summary>
/// The employee details only some people need. They are left out of every employee response unless the mapping asks for a
/// group, so a screen that only needs a name never receives them. People always see their own.
/// </summary>
public static class EmployeePrivacy
{
    private const string Include = "IncludeEmployeePrivateDetails";

    private static readonly (PrivateDetails Group, string View, string Edit)[] Keys =
    [
        (PrivateDetails.Personal, PermissionKeys.CanViewEmployeePrivateDetails, PermissionKeys.CanUpdateEmployeeInfo),
        (PrivateDetails.Bank, PermissionKeys.CanViewEmployeeBankDetails, PermissionKeys.CanEditEmployeeBankDetails),
        (PrivateDetails.Identity, PermissionKeys.CanViewEmployeeIdentityNumbers, PermissionKeys.CanEditEmployeeIdentityNumbers),
    ];

    public static PrivateDetails Visible(IReadOnlySet<string> grants) =>
        Keys.Where(key => grants.Contains(key.View)).Aggregate(PrivateDetails.None, (all, key) => all | key.Group);

    /// <summary>What an employee form may save. Without sight of a group its fields were empty, so they are not taken from it.</summary>
    public static PrivateDetails Editable(IReadOnlySet<string> grants) =>
        Keys.Where(key => grants.Contains(key.View) && grants.Contains(key.Edit)).Aggregate(PrivateDetails.None, (all, key) => all | key.Group);

    public static void IncludePrivateDetails(this IMappingOperationOptions options, PrivateDetails shown) => options.Items[Include] = shown;

    public static PrivateDetails ShownPrivateDetails(this ResolutionContext context) =>
        context.TryGetItems(out var items) && items.TryGetValue(Include, out var shown) && shown is PrivateDetails groups ? groups : PrivateDetails.None;

    public static void Hide(EmployeeDto employee, PrivateDetails shown)
    {
        if (!shown.HasFlag(PrivateDetails.Bank)) employee.BankAccountNumber = null;
        if (!shown.HasFlag(PrivateDetails.Identity)) (employee.SsnitNumber, employee.GhanaCardNumber) = (null, null);
        if (shown.HasFlag(PrivateDetails.Personal)) return;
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

    public static void Hide(EmployeeMasterListReportDto row, PrivateDetails shown)
    {
        if (!shown.HasFlag(PrivateDetails.Bank)) row.BankAccountNumber = null;
        if (!shown.HasFlag(PrivateDetails.Identity)) (row.SsnitNumber, row.GhanaCardNumber) = (null, null);
        if (shown.HasFlag(PrivateDetails.Personal)) return;
        row.DateOfBirth = null;
        row.MaritalStatus = null;
        row.Religion = null;
    }

    /// <summary>Puts the stored details back into an update for every group the editor may not change.</summary>
    public static void KeepStored(UpdateEmployeeRequest request, Employee stored, IMapper mapper, PrivateDetails editable)
    {
        if (!editable.HasFlag(PrivateDetails.Bank)) request.BankAccountNumber = stored.BankAccountNumber;
        if (!editable.HasFlag(PrivateDetails.Identity)) (request.SsnitNumber, request.GhanaCardNumber) = (stored.SsnitNumber, stored.GhanaCardNumber);
        if (editable.HasFlag(PrivateDetails.Personal)) return;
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
