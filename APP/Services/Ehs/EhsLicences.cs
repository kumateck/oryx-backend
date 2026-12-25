using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>The licences and permits the company holds, with each time they were granted or renewed. They are not permits to work.</summary>
public sealed class EhsLicences(ApplicationDbContext db)
{
    // One answer for "does not exist" and "not yours", so nobody can find out which licences exist.
    internal static readonly Error NoLicence = Error.NotFound("Ehs.Licence", "The licence was not found.");

    public Task<Result<Guid>> Add(SaveEhsLicenceRequest request, Guid actor) => EhsWork.Write<Guid>(db, "lists", PermissionKeys.CanCreateEhsLicence, actor, async _ =>
    {
        var licence = new EhsLicence { Id = Guid.NewGuid() };
        if (await Problem(licence, request) is { } problem) return problem;
        Fill(licence, request);
        db.EhsLicences.Add(licence);
        Note(licence, "Licence added", null, licence.Name);
        await db.SaveChangesAsync();
        return licence.Id;
    });

    public Task<Result<Guid>> Save(Guid id, UpdateEhsLicenceRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsLicence, request.Version, actor, async licence =>
    {
        // Its regulation and the choices may not go until this is saved.
        await EhsWork.Lock(db, "lists");
        if (await Problem(licence, request) is { } problem) return problem;
        var (moved, elsewhere) = (request.ResponsibleId != licence.ResponsibleId, request.RegulationId != licence.RegulationId);
        var before = await Values(licence, licence.Sites.Select(item => item.SiteId).ToList());
        Fill(licence, request);
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(licence, request.SiteIds)))
            // Two people can have the same name.
            if (was != now || moved && field == EhsRegulations.PersonChange || elsewhere && field == "Regulation") Note(licence, field, was, now);
        return null;
    });

    /// <summary>The company no longer needs it. It stays readable, nobody is warned of it, and it no longer counts for its regulation.</summary>
    public Task<Result<Guid>> End(Guid id, EhsReasonRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsLicence, request.Version, actor, async licence =>
    {
        if (EhsRegulations.Reason(request.Reason) is not { } reason) return EhsRegulations.NeedsReason;
        licence.EndedAt = DateTime.UtcNow;
        Note(licence, "Ended", null, null, reason);
        await EhsActions.CancelWith(db, db.EhsActions.Where(item => item.LicenceId == id));
        return null;
    });

    /// <summary>It is needed again. Actions that were cancelled with it stay cancelled.</summary>
    public Task<Result<Guid>> Resume(Guid id, EhsReasonRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsLicence, request.Version, actor, licence =>
    {
        if (EhsRegulations.Reason(request.Reason) is not { } reason) return Task.FromResult(EhsRegulations.NeedsReason);
        licence.EndedAt = null;
        Note(licence, "Needed again", null, null, reason);
        return Task.FromResult<Error>(null);
    }, ended: true);

    /// <summary>Records that it was granted or renewed. Terms may leave a gap, but never overlap.</summary>
    public Task<Result<Guid>> AddTerm(Guid id, CreateEhsLicenceTermRequest request, Guid actor)
    {
        var term = new EhsLicenceTerm { Id = Guid.NewGuid(), LicenceId = id };
        return Change(id, PermissionKeys.CanRenewEhsLicence, request.Version, actor, licence =>
        {
            if (string.IsNullOrWhiteSpace(request.DocumentNumber) || EhsReports.TooLong(request.DocumentNumber, 100)) return Task.FromResult(Error.Validation("Ehs.DocumentNumber", "Enter the number of the document, in 100 characters or fewer."));
            if (request.FirstDay == default) return Task.FromResult(Error.Validation("Ehs.FirstDay", "Choose the first day it counts."));
            if (request.LastDay < request.FirstDay) return Task.FromResult(Error.Validation("Ehs.LastDay", "The last day cannot be before the first."));
            (term.DocumentNumber, term.FirstDay, term.LastDay) = (request.DocumentNumber.Trim(), EhsRegulations.Date(request.FirstDay), request.LastDay is { } last ? EhsRegulations.Date(last) : null);
            if (EhsTerms.Standing(licence.Terms).FirstOrDefault(item => (item.LastDay is null || item.LastDay >= term.FirstDay) && (term.LastDay is null || term.LastDay >= item.FirstDay)) is { } other)
                return Task.FromResult(Error.Conflict("Ehs.TermOverlap", $"It overlaps with {other.DocumentNumber}, {Days(other)}. Correct the days, or withdraw that term first when it is wrong."));
            db.EhsLicenceTerms.Add(term);
            Note(licence, "Term added", null, Days(term), part: term.Id);
            if (licence.RenewalAppliedOn is not null) NoteRenewal(licence, null, null);
            return Task.FromResult<Error>(null);
        }, made: term.Id);
    }

    /// <summary>Takes back a term that was recorded by mistake. It stays visible with the reason, and its days are free again.</summary>
    public Task<Result<Guid>> Withdraw(Guid id, Guid termId, EhsReasonRequest request, Guid actor) => Change(id, PermissionKeys.CanWithdrawEhsLicenceTerm, request.Version, actor, licence =>
    {
        if (licence.Terms.FirstOrDefault(item => item.Id == termId) is not { } term) return Task.FromResult(Error.NotFound("Ehs.Term", "The term was not found."));
        if (term.WithdrawnAt is not null) return Task.FromResult(Error.Conflict("Ehs.Withdrawn", "This term was already withdrawn."));
        if (EhsRegulations.Reason(request.Reason) is not { } reason) return Task.FromResult(EhsRegulations.NeedsReason);
        (term.WithdrawnAt, term.WithdrawnById, term.WithdrawReason) = (DateTime.UtcNow, actor, reason);
        Note(licence, "Term withdrawn", Days(term), null, reason, term.Id);
        return Task.FromResult<Error>(null);
    });

    /// <summary>Notes that the renewal was asked for, or takes that back. The next term clears it.</summary>
    public Task<Result<Guid>> RenewalApplied(Guid id, EhsRenewalAppliedRequest request, Guid actor) => Change(id, PermissionKeys.CanRenewEhsLicence, request.Version, actor, licence =>
    {
        if (request.Day is { } day && (day == default || EhsRegulations.Date(day) > DateTime.UtcNow.Date)) return Task.FromResult(Error.Validation("Ehs.Day", "Choose the day it was applied for, today or earlier."));
        if (EhsReports.TooLong(request.Note, 1000)) return Task.FromResult(Error.Validation("Ehs.TooLong", "Keep the note to 1000 characters or fewer."));
        NoteRenewal(licence, request.Day is { } asked ? EhsRegulations.Date(asked) : null, request.Day is null ? null : EhsReports.Clean(request.Note));
        return Task.FromResult<Error>(null);
    });

    /// <summary>Deletes a licence entered by mistake. One with terms, also withdrawn ones, or actions can only be ended.</summary>
    public Task<Result<Guid>> Remove(Guid id, int version, Guid actor) => EhsWork.Write<Guid>(db, id.ToString(), PermissionKeys.CanDeleteEhsLicence, actor, async grants =>
    {
        var licence = await Load(id);
        if (licence is null || !grants.Contains(PermissionKeys.CanViewEhsLicences)) return NoLicence;
        if (licence.Version != version) return EhsWork.Changed;
        if (await Used(db, id)) return Error.Conflict("Ehs.LicenceUsed", "Terms or actions belong to this licence. End it instead.");
        db.EhsLicenceSites.RemoveRange(licence.Sites);
        db.EhsLicences.Remove(licence);
        await db.SaveChangesAsync();
        // Afterwards, because removing a record takes it out of the new lines that name it.
        Note(licence, "Licence deleted", licence.Name, null);
        await db.SaveChangesAsync();
        return id;
    });

    internal static async Task<bool> Used(ApplicationDbContext db, Guid id) => await db.EhsLicenceTerms.AnyAsync(item => item.LicenceId == id) || await db.EhsActions.AnyAsync(item => item.LicenceId == id);

    /// <param name="ended">Whether the step is for a licence that ended. Every other step is for one that is still needed.</param>
    private async Task<Result<Guid>> Change(Guid id, string key, int version, Guid actor, Func<EhsLicence, Task<Error>> step, Guid? made = null, bool ended = false) => await EhsWork.Write<Guid>(db, id.ToString(), key, actor, async grants =>
    {
        var licence = await Load(id);
        if (licence is null || !grants.Contains(PermissionKeys.CanViewEhsLicences)) return NoLicence;
        if (licence.Version != version) return EhsWork.Changed;
        if (licence.EndedAt is not null != ended) return ended ? EhsRegulations.NotEnded : EhsRegulations.Ended;
        if (await step(licence) is { } problem) return problem;
        licence.Version++;
        await db.SaveChangesAsync();
        return made ?? id;
    });

    private Task<EhsLicence> Load(Guid id) => db.EhsLicences.Include(item => item.Sites).Include(item => item.Terms).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id);

    private async Task<Error> Problem(EhsLicence licence, SaveEhsLicenceRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || EhsReports.TooLong(request.Name, 200)) return Error.Validation("Ehs.LicenceName", "Give the licence a name of 200 characters or fewer.");
        if (EhsReports.TooLong(request.Notes, 4000)) return Error.Validation("Ehs.TooLong", "Keep the notes to 4000 characters or fewer.");
        if (request.RegulationId is { } regulation && regulation != licence.RegulationId && !await db.EhsRegulations.AnyAsync(item => item.Id == regulation && item.EndedAt == null)) return Error.Validation("Ehs.Regulation", "Choose a regulation in force from the list.");
        if (await EhsRegulations.BodyProblem(db, request.IssuedById, licence.IssuedById) is { } body) return body;
        request.SiteIds = (request.SiteIds ?? []).Distinct().ToList();
        if (await EhsRegulations.SiteProblem(db, request.SiteIds, licence.Sites.Select(item => item.SiteId)) is { } site) return site;
        return await EhsRegulations.PersonProblem(db, request.ResponsibleId, licence.ResponsibleId, PermissionKeys.CanViewEhsLicences);
    }

    private void Fill(EhsLicence licence, SaveEhsLicenceRequest request)
    {
        licence.Name = request.Name.Trim();
        licence.RegulationId = request.RegulationId;
        licence.IssuedById = request.IssuedById;
        licence.ResponsibleId = request.ResponsibleId;
        licence.Notes = EhsReports.Clean(request.Notes);
        var sites = licence.Sites.ToList();
        db.EhsLicenceSites.RemoveRange(sites.Where(item => !request.SiteIds.Contains(item.SiteId)));
        db.EhsLicenceSites.AddRange(request.SiteIds.Except(sites.Select(item => item.SiteId)).Select(site => new EhsLicenceSite { Id = Guid.NewGuid(), LicenceId = licence.Id, SiteId = site }));
    }

    private async Task<List<(string Field, string Value)>> Values(EhsLicence licence, List<Guid> sites) =>
    [
        ("Name", licence.Name), ("Regulation", licence.RegulationId is null ? null : await db.EhsRegulations.IgnoreQueryFilters().Where(item => item.Id == licence.RegulationId).Select(item => item.Reference).FirstOrDefaultAsync()),
        ("Issued by", await EhsRegulations.NameOfItem(db, licence.IssuedById)), ("Sites", await EhsRegulations.SiteNames(db, sites)), (EhsRegulations.PersonChange, await EhsRegulations.NameOf(db, licence.ResponsibleId)), ("Notes", licence.Notes),
    ];

    private void NoteRenewal(EhsLicence licence, DateTime? day, string note)
    {
        var (was, now) = (Applied(licence.RenewalAppliedOn, licence.RenewalNote), Applied(day, note));
        (licence.RenewalAppliedOn, licence.RenewalNote) = (day, note);
        if (was != now) Note(licence, "Renewal applied for", was, now);
    }

    private static string Applied(DateTime? day, string note) => day is not { } asked ? null : ShiftRules.Day(asked) + (note is null ? "" : $"; {note}");
    private static string Days(EhsLicenceTerm term) => term.LastDay is { } last ? $"{ShiftRules.Day(term.FirstDay)} to {ShiftRules.Day(last)}" : $"from {ShiftRules.Day(term.FirstDay)}, without an end";

    private void Note(EhsLicence licence, string change, string was, string now, string reason = null, Guid? part = null) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), LicenceId = licence.Id, PartId = part, Change = change, OldValue = was, NewValue = now, Reason = reason });
}
