using System.Text.RegularExpressions;
using APP.Utils;
using DOMAIN.Entities.EmergencyContacts;
using DOMAIN.Entities.EmployeeDetailChanges;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;

namespace APP.Services.Employees;

/// <summary>One detail an employee may ask to change: whose group it is in, how long it may be, and where it is kept.</summary>
/// <param name="Read">The value kept today. The pay record is null until HR sets up the person's pay.</param>
public sealed record DetailFieldRule(DetailField Field, DetailChangeKind Kind, string Label, int Longest,
    Func<Employee, EmployeeCompensation, string> Read, Func<RequestDetailChangeRequest, string> Asked, Action<Employee, string> Write);

public static partial class DetailFields
{
    public static readonly IReadOnlyList<DetailFieldRule> All =
    [
        Personal(DetailField.FirstName, "first name", 100, e => e.FirstName, r => r.FirstName, (e, value) => e.FirstName = value),
        Personal(DetailField.LastName, "last name", 100, e => e.LastName, r => r.LastName, (e, value) => e.LastName = value),
        Personal(DetailField.PhoneNumber, "phone number", 20, e => e.PhoneNumber, r => r.PhoneNumber, (e, value) => e.PhoneNumber = value),
        Personal(DetailField.ResidentialAddress, "home address", 150, e => e.ResidentialAddress, r => r.ResidentialAddress, (e, value) => e.ResidentialAddress = value),
        Personal(DetailField.Region, "region", 100, e => e.Region, r => r.Region, (e, value) => e.Region = value),
        // The entity only takes a marital status when it is created, so Apply writes it.
        Personal(DetailField.MaritalStatus, "marital status", 20, e => e.MaritalStatus.ToString(), r => r.MaritalStatus?.ToString(), (_, _) => { }),
        .. Contact("emergency contact", DetailField.EmergencyContactName, e => e.EmergencyContact, r => r.EmergencyContact, e => e.EmergencyContact ??= new EmergencyContact()),
        .. Contact("next of kin", DetailField.NextOfKinName, e => e.NextOfKin, r => r.NextOfKin, e => e.NextOfKin ??= new EmergencyContact()),
        new(DetailField.BankName, DetailChangeKind.Bank, "bank name", 200, (_, pay) => pay?.BankName, r => r.BankName, (_, _) => { }),
        new(DetailField.BankBranch, DetailChangeKind.Bank, "bank branch", 200, (_, pay) => pay?.BankBranch, r => r.BankBranch, (_, _) => { }),
        new(DetailField.BankAccountNumber, DetailChangeKind.Bank, "account number", 20, (e, pay) => pay is null ? e.BankAccountNumber : pay.BankAccountNumber,
            r => r.BankAccountNumber, (e, value) => e.BankAccountNumber = value),
        new(DetailField.SsnitNumber, DetailChangeKind.Identity, "SSNIT number", 13, (e, _) => e.SsnitNumber, r => r.SsnitNumber, (e, value) => e.SsnitNumber = value),
        new(DetailField.GhanaCardNumber, DetailChangeKind.Identity, "Ghana Card number", 15, (e, _) => e.GhanaCardNumber, r => r.GhanaCardNumber, (e, value) => e.GhanaCardNumber = value),
    ];

    public static DetailFieldRule Of(DetailField field) => All.First(rule => rule.Field == field);

    /// <summary>
    /// The keys someone needs besides the one to approve: to see the group, and to change it by hand. Bank details also
    /// change where the salary goes, which is kept with the pay.
    /// </summary>
    public static IReadOnlyList<string> KeysToApprove(DetailChangeKind kind) => kind switch
    {
        DetailChangeKind.Bank => [PermissionKeys.CanViewEmployeeBankDetails, PermissionKeys.CanEditEmployeeBankDetails, PermissionKeys.CanManageCompensation],
        DetailChangeKind.Identity => [PermissionKeys.CanViewEmployeeIdentityNumbers, PermissionKeys.CanEditEmployeeIdentityNumbers],
        _ => [PermissionKeys.CanViewEmployeePrivateDetails, PermissionKeys.CanUpdateEmployeeInfo],
    };

    /// <summary>The kinds of request whose values this person may see.</summary>
    public static List<DetailChangeKind> Visible(IReadOnlySet<string> grants) => Enum.GetValues<DetailChangeKind>().Where(kind => grants.Contains(KeysToApprove(kind)[0])).ToList();

    public static string Name(DetailChangeKind kind) => kind switch
    {
        DetailChangeKind.Bank => "bank details", DetailChangeKind.Identity => "identity numbers", _ => "contact and personal details",
    };

    public static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>What is wrong with a new value, or null.</summary>
    public static string Problem(DetailFieldRule rule, string value)
    {
        if (value.Length > rule.Longest) return $"Keep the {rule.Label} under {rule.Longest + 1} characters.";
        return rule.Field switch
        {
            DetailField.GhanaCardNumber when !GhanaCard().IsMatch(value) => "Enter the Ghana Card number as GHA-XXXXXXXXX-X.",
            DetailField.PhoneNumber or DetailField.EmergencyContactNumber or DetailField.NextOfKinNumber when !Phone().IsMatch(value) => $"Enter a valid {rule.Label}.",
            DetailField.BankAccountNumber when !Account().IsMatch(value) => "Enter the account number with digits only.",
            _ => null,
        };
    }

    public static void Apply(ApplicationDbContext context, Employee employee, IEnumerable<EmployeeDetailChangeLine> lines)
    {
        foreach (var line in lines)
        {
            Of(line.Field).Write(employee, line.NewValue);
            if (line.Field == DetailField.MaritalStatus)
                context.Entry(employee).Property(item => item.MaritalStatus).CurrentValue = Enum.Parse<MaritalStatus>(line.NewValue);
        }
    }

    public static void ApplyBank(EmployeeCompensation pay, IEnumerable<EmployeeDetailChangeLine> lines)
    {
        foreach (var line in lines)
            switch (line.Field)
            {
                case DetailField.BankName: pay.BankName = line.NewValue; break;
                case DetailField.BankBranch: pay.BankBranch = line.NewValue; break;
                case DetailField.BankAccountNumber: pay.BankAccountNumber = line.NewValue; break;
            }
    }

    private static DetailFieldRule Personal(DetailField field, string label, int longest, Func<Employee, string> read,
        Func<RequestDetailChangeRequest, string> asked, Action<Employee, string> write) =>
        new(field, DetailChangeKind.Personal, label, longest, (employee, _) => read(employee), asked, write);

    /// <summary>The four details of a contact. Their fields follow each other, starting with the name.</summary>
    private static IEnumerable<DetailFieldRule> Contact(string who, DetailField name, Func<Employee, EmergencyContact> stored,
        Func<RequestDetailChangeRequest, DetailContactRequest> asked, Func<Employee, EmergencyContact> kept) =>
    [
        Personal(name, $"{who}'s name", 100, e => stored(e)?.FullName, r => asked(r)?.FullName, (e, value) => kept(e).FullName = value),
        Personal(name + 1, $"{who}'s phone number", 15, e => stored(e)?.ContactNumber, r => asked(r)?.ContactNumber, (e, value) => kept(e).ContactNumber = value),
        Personal(name + 2, $"{who}'s relationship", 20, e => stored(e)?.Relationship, r => asked(r)?.Relationship, (e, value) => kept(e).Relationship = value),
        Personal(name + 3, $"{who}'s address", 50, e => stored(e)?.ResidentialAddress, r => asked(r)?.ResidentialAddress, (e, value) => kept(e).ResidentialAddress = value),
    ];

    [GeneratedRegex(@"^GHA-\d{9}-\d$")] private static partial Regex GhanaCard();
    [GeneratedRegex(@"^\+?[0-9 ()-]{7,20}$")] private static partial Regex Phone();
    [GeneratedRegex(@"^\d{6,20}$")] private static partial Regex Account();
}
