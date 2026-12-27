using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// The people in a report. Who was involved in an incident, and how they were hurt, is private: it needs the injury details keys
/// to see and to change, and its history lines are private too. Witnesses, and people in an observation, are not.
/// </summary>
public sealed partial class EhsReports
{
    private static readonly Error NoPerson = Error.NotFound("Ehs.Person", "This person was not found in the report.");

    public Task<Result<Guid>> SaveInvolved(Guid id, Guid? personId, SaveEhsInvolvedRequest request, Guid actor) => ChangeInvolved(id, request.Version, actor, async report =>
    {
        await EhsWork.Lock(db, "lists");
        var injuries = (request.InjuryTypeIds ?? []).Distinct().ToList();
        var (person, problem) = await Named(report, personId, EhsPersonRole.Involved, request);
        if (problem is not null) return problem;
        if (!await Chosen(EhsListKind.InjuryType, injuries, person.Injuries.Select(item => item.InjuryTypeId))) return Error.Validation("Ehs.Injury", "Choose the injuries from the list.");
        var outcome = request.Outcome ?? person.Outcome;
        var (away, restricted) = (request.DaysAway ?? person.DaysAway, request.DaysRestricted ?? person.DaysRestricted);
        if (Wrong(outcome, away, restricted) is { } wrong) return wrong;
        var was = personId is null ? null : await Describe(person, person.Injuries.Select(item => item.InjuryTypeId).ToList());
        Name(person, request);
        person.Fatal = request.Fatal;
        person.Contractor = person.EmployeeId is null && (request.Contractor ?? person.Contractor);
        (person.Outcome, person.DaysAway, person.DaysRestricted) = (outcome, away, restricted);
        db.EhsPersonInjuries.RemoveRange(person.Injuries.Where(item => !injuries.Contains(item.InjuryTypeId)));
        db.EhsPersonInjuries.AddRange(injuries.Where(injury => person.Injuries.All(item => item.InjuryTypeId != injury)).ToList().Select(injury => new EhsPersonInjury { Id = Guid.NewGuid(), PersonId = person.Id, InjuryTypeId = injury }));
        Note(report, personId is null ? "Person involved added" : "Person involved changed", was, await Describe(person, injuries), person.Id, true);
        if ((injuries.Count > 0 || request.Fatal || outcome != EhsInjuryOutcome.NotClassified) && !report.SomebodyHurt)
        {
            report.SomebodyHurt = true;
            Note(report, "Somebody hurt", "No", "Yes");
        }
        return null;
    });

    public Task<Result<Guid>> RemoveInvolved(Guid id, Guid personId, int version, Guid actor) =>
        ChangeInvolved(id, version, actor, report => Remove(report, personId, [EhsPersonRole.Involved], true));

    public Task<Result<Guid>> SaveWitness(Guid id, Guid? personId, SaveEhsWitnessRequest request, Guid actor) =>
        Change(EhsReportKind.Incident, id, PermissionKeys.CanEditIncident, request.Version, actor, (report, _) => SaveOpen(report, personId, EhsPersonRole.Witness, request));

    public Task<Result<Guid>> RemoveWitness(Guid id, Guid personId, int version, Guid actor) =>
        Change(EhsReportKind.Incident, id, PermissionKeys.CanEditIncident, version, actor, (report, _) => Remove(report, personId, [EhsPersonRole.Witness], false));

    public Task<Result<Guid>> SaveObservationPerson(Guid id, Guid? personId, SaveEhsObservationPersonRequest request, Guid actor) =>
        Change(EhsReportKind.Observation, id, PermissionKeys.CanEditObservation, request.Version, actor, (report, _) =>
            Enum.IsDefined(request.Role) ? SaveOpen(report, personId, request.Role, request) : Fails(Error.Validation("Ehs.Role", "Choose whether this person was involved or a witness.")));

    public Task<Result<Guid>> RemoveObservationPerson(Guid id, Guid personId, int version, Guid actor) =>
        Change(EhsReportKind.Observation, id, PermissionKeys.CanEditObservation, version, actor, (report, _) => Remove(report, personId, [EhsPersonRole.Involved, EhsPersonRole.Witness], false));

    private Task<Result<Guid>> ChangeInvolved(Guid id, int version, Guid actor, Func<EhsReport, Task<Error>> change) =>
        Change(EhsReportKind.Incident, id, PermissionKeys.CanEditInjuryDetails, version, actor, async (report, access) =>
            // Somebody who cannot see these details would overwrite them without knowing.
            !access.SeesInjuries ? EhsWork.Refused(PermissionKeys.CanViewInjuryDetails) : Closed(report) ?? await change(report));

    private async Task<Error> SaveOpen(EhsReport report, Guid? personId, EhsPersonRole role, SaveEhsWitnessRequest request)
    {
        if (Closed(report) is { } closed) return closed;
        var (person, problem) = await Named(report, personId, role, request);
        if (problem is not null) return problem;
        var was = personId is null ? null : $"{RoleName(person.Role)}: {await Describe(person, [])}";
        Name(person, request);
        person.Role = role;
        Note(report, personId is null ? "Person added" : "Person changed", was, $"{RoleName(role)}: {await Describe(person, [])}", person.Id);
        return null;
    }

    private async Task<Error> Remove(EhsReport report, Guid personId, EhsPersonRole[] roles, bool hidden)
    {
        if (Closed(report) is { } closed) return closed;
        var person = await db.EhsPeople.Include(item => item.Injuries).FirstOrDefaultAsync(item => item.Id == personId && item.ReportId == report.Id && roles.Contains(item.Role));
        if (person is null) return NoPerson;
        Note(report, hidden ? "Person involved removed" : "Person removed", await Describe(person, person.Injuries.Select(item => item.InjuryTypeId).ToList()), null, person.Id, hidden);
        db.EhsPersonInjuries.RemoveRange(person.Injuries);
        db.EhsPeople.Remove(person);
        return null;
    }

    /// <summary>The person to change, or a new one, after checking who is named.</summary>
    private async Task<(EhsPerson Person, Error Problem)> Named(EhsReport report, Guid? personId, EhsPersonRole role, SaveEhsWitnessRequest request)
    {
        EhsPerson person = null;
        if (personId is not null)
        {
            person = await db.EhsPeople.Include(item => item.Injuries).FirstOrDefaultAsync(item => item.Id == personId && item.ReportId == report.Id);
            // In an incident the two roles have different keys, so one is never turned into the other.
            if (person is null || report.Kind == EhsReportKind.Incident && person.Role != role) return (null, NoPerson);
        }
        if (request.EmployeeId is { } employee)
        {
            if (employee != person?.EmployeeId && !await WorksHere(employee)) return (null, Error.Validation("Ehs.Person", "Choose somebody from the list, or type the name."));
            if (await db.EhsPeople.AnyAsync(item => item.ReportId == report.Id && item.EmployeeId == employee && item.Id != personId && item.Role == role))
                return (null, Error.Conflict("Ehs.PersonTwice", "This person is already in the list."));
        }
        else if (string.IsNullOrWhiteSpace(request.Name) || TooLong(request.Name, 200) || TooLong(request.Company, 200)) return (null, Error.Validation("Ehs.Person", "Choose somebody from the list, or type the name, in 200 characters or fewer."));
        if (person is null) db.EhsPeople.Add(person = new EhsPerson { Id = Guid.NewGuid(), ReportId = report.Id, Role = role });
        return (person, null);
    }

    private static void Name(EhsPerson person, SaveEhsWitnessRequest request)
    {
        person.EmployeeId = request.EmployeeId;
        person.Name = request.EmployeeId is null ? Clean(request.Name) : null;
        person.Company = request.EmployeeId is null ? Clean(request.Company) : null;
    }

    /// <summary>Days belong to the class that has them: days away make it lost time, restricted days at least restricted work.</summary>
    private static Error Wrong(EhsInjuryOutcome outcome, int away, int restricted)
    {
        if (!Enum.IsDefined(outcome)) return Error.Validation("Ehs.Outcome", "Choose the outcome from the list.");
        if (away is < 0 or > 3650 || restricted is < 0 or > 3650) return Error.Validation("Ehs.Days", "Enter 0 to 3650 days.");
        if (away > 0 && outcome != EhsInjuryOutcome.LostTime) return Error.Validation("Ehs.DaysAway", "Days away from work make this a lost-time injury. Choose that outcome, or remove the days.");
        if (restricted > 0 && outcome is not (EhsInjuryOutcome.LostTime or EhsInjuryOutcome.RestrictedWork))
            return Error.Validation("Ehs.DaysRestricted", "Days of restricted work need the outcome restricted work or lost time.");
        return null;
    }

    private static string OutcomeName(EhsInjuryOutcome outcome) => outcome switch
    {
        EhsInjuryOutcome.FirstAid => "First aid", EhsInjuryOutcome.MedicalTreatment => "Medical treatment",
        EhsInjuryOutcome.RestrictedWork => "Restricted work", EhsInjuryOutcome.LostTime => "Lost time", _ => null,
    };

    private async Task<string> Describe(EhsPerson person, List<Guid> injuries)
    {
        var name = person.EmployeeId is { } employee ? await NameOf(employee) : person.Company is null ? person.Name : $"{person.Name} ({person.Company})";
        return string.Join("; ", new[] { name, await Names(injuries), person.Fatal ? "Fatal" : null, person.Contractor ? "Contractor" : null,
            OutcomeName(person.Outcome), person.DaysAway > 0 ? $"{person.DaysAway} days away" : null, person.DaysRestricted > 0 ? $"{person.DaysRestricted} days restricted" : null }.Where(part => part is not null));
    }

    private static string RoleName(EhsPersonRole role) => role == EhsPersonRole.Witness ? "Witness" : "Involved";
}
