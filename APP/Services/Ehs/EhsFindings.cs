using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What the EHS team found wrong. A finding is a part of its report, so it is locked, checked and counted with the report's version.</summary>
public sealed class EhsFindings(ApplicationDbContext db)
{
    private static readonly Error NoFinding = Error.NotFound("Ehs.Finding", "The finding was not found.");

    public Task<Result<Guid>> Add(CreateEhsFindingRequest request, Guid actor) => Change(request.ReportId, PermissionKeys.CanCreateEhsFinding, request.Version, actor, async report =>
    {
        var finding = new EhsFinding { Id = Guid.NewGuid(), ReportId = report.Id };
        if (await Fill(finding, request) is { } problem) return problem;
        db.EhsFindings.Add(finding);
        Note(finding, "Finding added", null, finding.Title);
        return finding.Id;
    });

    public async Task<Result<Guid>> Save(Guid id, SaveEhsFindingRequest request, Guid actor) => await Change(await ReportOf(id), PermissionKeys.CanEditEhsFinding, request.Version, actor, async report =>
    {
        var finding = await Load(id, report);
        if (finding is null) return NoFinding;
        var before = await Values(finding);
        if (await Fill(finding, request) is { } problem) return problem;
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(finding)))
            if (was != now) Note(finding, field, was, now);
        return id;
    });

    public async Task<Result<Guid>> Remove(Guid id, int version, Guid actor) => await Change(await ReportOf(id), PermissionKeys.CanDeleteEhsFinding, version, actor, async report =>
    {
        var finding = await Load(id, report);
        if (finding is null) return NoFinding;
        if (await db.EhsActions.AnyAsync(item => item.FindingId == id)) return Error.Conflict("Ehs.FindingUsed", "This finding has actions, so it stays in the report.");
        Note(finding, "Finding removed", finding.Title, null);
        db.EhsFindingSites.RemoveRange(finding.Sites);
        db.EhsFindingItems.RemoveRange(finding.Items);
        db.EhsFindings.Remove(finding);
        return id;
    });

    /// <summary>The findings of a report, for everybody who may see the whole report.</summary>
    public async Task<Result<List<EhsFindingDto>>> List(Guid reportId, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var report = await db.EhsReports.AsNoTracking().FirstOrDefaultAsync(item => item.Id == reportId);
        if (report is null || !await access.SeesAllOf(report)) return EhsReports.NoReport;
        var findings = await db.EhsFindings.AsNoTracking().Where(item => item.ReportId == reportId).Include(item => item.Type).Include(item => item.Sites).ThenInclude(item => item.Site)
            .Include(item => item.Items).ThenInclude(item => item.Item).AsSplitQuery().OrderBy(item => item.CreatedAt).ToListAsync();
        var actions = (await db.EhsActions.AsNoTracking().Where(item => item.ReportId == reportId && item.FindingId != null).Select(item => item.FindingId.Value).ToListAsync()).ToLookup(item => item);
        var answer = new List<EhsFindingDto>();
        foreach (var finding in findings)
            answer.Add(new EhsFindingDto
            {
                Id = finding.Id, Title = finding.Title, Description = finding.Description, Type = new() { Id = finding.TypeId, Name = finding.Type?.Name },
                Sites = finding.Sites.Where(item => item.Site is not null).OrderBy(item => item.Site.Name).Select(item => new EhsChoiceDto { Id = item.SiteId, Name = item.Site.Name }).ToList(),
                Cause = finding.Cause, CauseTypes = Of(finding, EhsListKind.CauseType), Effect = finding.Effect, EffectTypes = Of(finding, EhsListKind.EffectType),
                Criteria = finding.Criteria, Recommendation = finding.Recommendation, ActionCount = actions[finding.Id].Count(),
                Files = access.Holds(PermissionKeys.CanViewEhsFile) ? await EhsReportViews.Files(db.EhsFiles.Where(item => item.FindingId == finding.Id && (access.SeesInjuries || !item.ShowsInjury))) : [],
            });
        return answer;
    }

    private static List<EhsChoiceDto> Of(EhsFinding finding, EhsListKind kind) =>
        finding.Items.Where(item => item.Item?.Kind == kind).OrderBy(item => item.Item.Order).Select(item => new EhsChoiceDto { Id = item.ItemId, Name = item.Item.Name }).ToList();

    private async Task<Result<Guid>> Change(Guid reportId, string key, int version, Guid actor, Func<EhsReport, Task<Result<Guid>>> change) => await EhsWork.Write<Guid>(db, reportId.ToString(), key, actor, async grants =>
    {
        var report = await db.EhsReports.FirstOrDefaultAsync(item => item.Id == reportId);
        if (report is null || !await new EhsAccess(db, actor, grants).SeesAllOf(report)) return EhsReports.NoReport;
        if (EhsReports.Closed(report) is { } closed) return closed;
        if (report.Version != version) return EhsWork.Changed;
        // A choice must not be deleted while it is given to this finding.
        await EhsWork.Lock(db, "lists");
        var changed = await change(report);
        if (changed.IsFailure) return changed;
        report.Version++;
        await db.SaveChangesAsync();
        return changed;
    });

    /// <summary>A finding never moves to another report, so this may be read before the lock.</summary>
    private async Task<Guid> ReportOf(Guid id) => await db.EhsFindings.Where(item => item.Id == id).Select(item => item.ReportId).FirstOrDefaultAsync() ?? Guid.Empty;

    private Task<EhsFinding> Load(Guid id, EhsReport report) => db.EhsFindings.Include(item => item.Sites).Include(item => item.Items).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id && item.ReportId == report.Id);

    private async Task<Error> Fill(EhsFinding finding, SaveEhsFindingRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || EhsReports.TooLong(request.Title, 200)) return Error.Validation("Ehs.Title", "Give the finding a title of 200 characters or fewer.");
        if (string.IsNullOrWhiteSpace(request.Description) || EhsReports.TooLong(request.Description, 4000)) return Error.Validation("Ehs.Details", "Describe the finding, in 4000 characters or fewer.");
        if (new[] { request.Cause, request.Effect, request.Criteria, request.Recommendation }.Any(text => EhsReports.TooLong(text, 2000)))
            return Error.Validation("Ehs.TooLong", "Keep the cause, effect, criteria and recommendation to 2000 characters each.");
        if (!await EhsReports.Chosen(db, EhsListKind.FindingType, [request.TypeId], [finding.TypeId])) return Error.Validation("Ehs.Type", "Choose the type of finding from the list.");
        var already = finding.Items.Select(item => item.ItemId).ToList();
        var causes = (request.CauseTypeIds ?? []).Distinct().ToList();
        if (!await EhsReports.Chosen(db, EhsListKind.CauseType, causes, already)) return Error.Validation("Ehs.Cause", "Choose the causes from the list.");
        var effects = (request.EffectTypeIds ?? []).Distinct().ToList();
        if (!await EhsReports.Chosen(db, EhsListKind.EffectType, effects, already)) return Error.Validation("Ehs.Effect", "Choose the effects from the list.");
        var sites = (request.SiteIds ?? []).Distinct().ToList();
        var added = sites.Where(site => finding.Sites.All(item => item.SiteId != site)).ToList();
        if (await db.Sites.CountAsync(item => added.Contains(item.Id)) != added.Count) return Error.Validation("Ehs.Site", "Choose the sites from the list.");

        finding.Title = request.Title.Trim();
        finding.Description = request.Description.Trim();
        finding.TypeId = request.TypeId;
        finding.Cause = EhsReports.Clean(request.Cause);
        finding.Effect = EhsReports.Clean(request.Effect);
        finding.Criteria = EhsReports.Clean(request.Criteria);
        finding.Recommendation = EhsReports.Clean(request.Recommendation);
        var goneSites = finding.Sites.Where(item => !sites.Contains(item.SiteId)).ToList();
        db.EhsFindingSites.RemoveRange(goneSites);
        finding.Sites.RemoveAll(goneSites.Contains);
        var newSites = added.Select(site => new EhsFindingSite { Id = Guid.NewGuid(), FindingId = finding.Id, SiteId = site }).ToList();
        db.EhsFindingSites.AddRange(newSites);
        List<Guid> items = [.. causes, .. effects];
        var goneItems = finding.Items.Where(item => !items.Contains(item.ItemId)).ToList();
        db.EhsFindingItems.RemoveRange(goneItems);
        finding.Items.RemoveAll(goneItems.Contains);
        db.EhsFindingItems.AddRange(items.Where(id => finding.Items.All(item => item.ItemId != id)).ToList().Select(id => new EhsFindingItem { Id = Guid.NewGuid(), FindingId = finding.Id, ItemId = id }));
        return null;
    }

    private async Task<List<(string Field, string Value)>> Values(EhsFinding finding)
    {
        // Links that were just added are not in the lists of a new finding yet, so both are read from what the context holds.
        var items = db.EhsFindingItems.Local.Where(item => item.FindingId == finding.Id).Select(item => item.ItemId).ToList();
        var sites = db.EhsFindingSites.Local.Where(item => item.FindingId == finding.Id).Select(item => item.SiteId).ToList();
        async Task<string> Named(EhsListKind kind) => await EhsReports.Names(db, await db.EhsListItems.IgnoreQueryFilters().Where(item => item.Kind == kind && items.Contains(item.Id)).Select(item => item.Id).ToListAsync());
        return
        [
            ("Finding title", finding.Title), ("Finding description", finding.Description), ("Finding type", await EhsReports.Names(db, [finding.TypeId])),
            ("Finding sites", sites.Count == 0 ? null : string.Join(", ", await db.Sites.IgnoreQueryFilters().Where(item => sites.Contains(item.Id)).OrderBy(item => item.Name).Select(item => item.Name).ToListAsync())),
            ("Finding cause", finding.Cause), ("Finding cause types", await Named(EhsListKind.CauseType)), ("Finding effect", finding.Effect), ("Finding effect types", await Named(EhsListKind.EffectType)),
            ("Finding criteria", finding.Criteria), ("Finding recommendation", finding.Recommendation),
        ];
    }

    private void Note(EhsFinding finding, string change, string was, string now) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ReportId = finding.ReportId, PartId = finding.Id, Change = change, OldValue = was, NewValue = now });
}
