using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What each person may read of the incidents and observations.</summary>
public sealed class EhsReportViews(ApplicationDbContext db)
{
    private const int LargestPage = 100;

    public async Task<Result<Paginateable<IEnumerable<EhsReportLineDto>>>> List(EhsReportKind kind, EhsReportQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.SeesEvery(kind) && !access.SeesTeam(kind)) return EhsWork.Refused(EhsAccess.AllKey(kind));
        var reports = (await access.Visible()).Where(item => item.Kind == kind);
        if (query.Status is { } status) reports = reports.Where(item => item.Status == status);
        if (query.TypeId is { } type) reports = reports.Where(item => item.Types.Any(link => link.TypeId == type));
        if (query.SeverityId is { } severity) reports = reports.Where(item => item.SeverityId == severity);
        if (query.SiteId is { } site) reports = reports.Where(item => item.SiteId == site || item.OtherSites.Any(link => link.SiteId == site));
        if (query.From is { } from) reports = reports.Where(item => item.HappenedAt >= EhsReports.Utc(from));
        if (query.Before is { } before) reports = reports.Where(item => item.HappenedAt < EhsReports.Utc(before));
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var words = query.Search.Trim().ToLower();
            reports = reports.Where(item => item.Number.ToLower().Contains(words) || item.Title.ToLower().Contains(words));
        }
        return await Page(reports, query.Page, query.PageSize);
    }

    /// <summary>A person's own reports, like the page of one: with the title they sent, and without what the EHS team added.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsReportLineDto>>>> Own(int page, int pageSize, Guid actor)
    {
        var found = await Page(db.EhsReports.AsNoTracking().Where(item => item.ReportedById == actor), page, pageSize);
        var rows = found.Data.ToList();
        var ids = rows.Where(row => row.Status != EhsReportStatus.Reported).Select(row => row.Id).ToList();
        var lines = await db.EhsHistory.AsNoTracking().Where(item => item.ReportId != null && ids.Contains(item.ReportId.Value) && (item.Change == EhsReports.StartedChange || item.Change == EhsReports.RecordedChange || item.Change == "Title"))
            .OrderBy(item => item.CreatedAt).Select(item => new { item.ReportId, item.Change, item.OldValue, item.CreatedAt }).ToListAsync();
        foreach (var row in rows)
        {
            row.Types = [];
            row.Severity = null;
            row.OtherSites = [];
            var ofRow = lines.Where(line => line.ReportId == row.Id).ToList();
            if (ofRow.FirstOrDefault(line => line.Change is EhsReports.StartedChange or EhsReports.RecordedChange) is { } started && ofRow.FirstOrDefault(line => line.Change == "Title" && line.CreatedAt > started.CreatedAt) is { } first) row.Title = first.OldValue;
        }
        found.Data = rows;
        return found;
    }

    private static async Task<Paginateable<IEnumerable<EhsReportLineDto>>> Page(IQueryable<EhsReport> reports, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, LargestPage);
        var total = await reports.CountAsync();
        var rows = await reports.OrderByDescending(item => item.HappenedAt).ThenByDescending(item => item.Number).Skip((page - 1) * pageSize).Take(pageSize).Select(item => new EhsReportLineDto
        {
            Id = item.Id, Kind = item.Kind, Number = item.Number, Title = item.Title, HappenedAt = item.HappenedAt, ReportedAt = item.CreatedAt,
            ReportedBy = item.ReportedBy.FirstName + " " + item.ReportedBy.LastName, Site = item.Site.Name, OtherSites = item.OtherSites.OrderBy(link => link.Site.Name).Select(link => link.Site.Name).ToList(),
            Types = item.Types.OrderBy(link => link.Type.Order).Select(link => link.Type.Name).ToList(), Severity = item.Severity.Name,
            SomebodyHurt = item.SomebodyHurt, StillDangerous = item.StillDangerous, Status = item.Status,
        }).ToListAsync();
        return PaginationHelper.Page(rows, page, pageSize, total);
    }

    public async Task<Result<EhsReportDto>> Get(EhsReportKind kind, Guid id, Guid actor) => await Get(kind, id, await EhsAccess.For(db, actor));

    internal async Task<Result<EhsReportDto>> Get(EhsReportKind kind, Guid id, EhsAccess access)
    {
        var report = await db.EhsReports.AsNoTracking().Include(item => item.Site).Include(item => item.Department).Include(item => item.ReportedBy).Include(item => item.ReportedFor)
            .Include(item => item.ClosureRequestedBy).Include(item => item.ClosedBy).Include(item => item.Severity).Include(item => item.Types).ThenInclude(item => item.Type).Include(item => item.OtherSites).ThenInclude(item => item.Site).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id && item.Kind == kind);
        if (report is null || !await access.SeesAllOf(report)) return EhsReports.NoReport;

        var hidden = kind == EhsReportKind.Incident && !access.SeesInjuries;
        // Names that must stay private are never read from the database here, so they cannot slip into the answer.
        var people = await db.EhsPeople.AsNoTracking().Where(item => item.ReportId == id && (!hidden || item.Role == EhsPersonRole.Witness))
            .Include(item => item.Employee).Include(item => item.Injuries).ThenInclude(item => item.InjuryType).AsSplitQuery().OrderBy(item => item.CreatedAt).ToListAsync();
        return new EhsReportDto
        {
            Id = report.Id, Kind = report.Kind, Number = report.Number, Title = report.Title, Details = report.Details, HappenedAt = report.HappenedAt, Site = Choice(report.Site?.Id, report.Site?.Name),
            OtherSites = report.OtherSites.Where(item => item.Site is not null).OrderBy(item => item.Site.Name).Select(item => Choice(item.SiteId, item.Site.Name)).ToList(),
            ExactPlace = report.ExactPlace, Department = Choice(report.Department?.Id, report.Department?.Name), ReportedBy = NameOf(report.ReportedBy?.FirstName, report.ReportedBy?.LastName),
            ReportedAt = report.CreatedAt, ReportedFor = ReportedFor(report), SomebodyHurt = report.SomebodyHurt, StillDangerous = report.StillDangerous,
            Types = report.Types.Where(item => item.Type is not null).OrderBy(item => item.Type.Order).Select(item => Choice(item.TypeId, item.Type.Name)).ToList(),
            Severity = Choice(report.Severity?.Id, report.Severity?.Name), WorkRelated = report.WorkRelated, RootCause = report.RootCause, Notes = report.Notes, Status = report.Status, Version = report.Version,
            InvolvedCount = await db.EhsPeople.CountAsync(item => item.ReportId == id && item.Role == EhsPersonRole.Involved), InjuryDetailsHidden = hidden,
            People = people.Select(item => new EhsPersonDto
            {
                Id = item.Id, Role = item.Role, EmployeeId = item.EmployeeId, Name = item.EmployeeId is null ? item.Name : NameOf(item.Employee?.FirstName, item.Employee?.LastName), Company = item.Company,
                Fatal = item.Fatal, Contractor = item.Contractor, Outcome = item.Outcome, DaysAway = item.DaysAway, DaysRestricted = item.DaysRestricted, Injuries = item.Injuries.Where(link => link.InjuryType is not null).OrderBy(link => link.InjuryType.Order).Select(link => Choice(link.InjuryTypeId, link.InjuryType.Name)).ToList(),
            }).ToList(),
            Files = access.Holds(PermissionKeys.CanViewEhsFile) ? await Files(db.EhsFiles.Where(item => item.ReportId == id && (access.SeesInjuries || !item.ShowsInjury))) : [],
            MissingToClose = report.Status is EhsReportStatus.InProgress or EhsReportStatus.AwaitingClosure ? await EhsReports.Missing(db, report) : [],
            ClosureRequestedAt = report.ClosureRequestedAt, ClosureRequestedBy = NameOf(report.ClosureRequestedBy), ClosedAt = report.ClosedAt, ClosedBy = NameOf(report.ClosedBy),
            MayDecideClosure = report.Status == EhsReportStatus.AwaitingClosure && access.Holds(EhsReports.CloseKey(kind)) && await DirectApprovals.MayDecide(db, DirectApprovalTypes.EhsClosureType(kind), id, access.Actor),
            StatusReason = await EhsReports.StatusReason(db, report),
        };
    }

    public async Task<Result<List<EhsHistoryDto>>> History(EhsReportKind kind, Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var report = await db.EhsReports.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.Kind == kind);
        if (report is null || !await access.SeesAllOf(report)) return EhsReports.NoReport;
        var costs = access.Holds(PermissionKeys.CanViewIncidentCosts);
        return await Lines(db, db.EhsHistory.Where(item => item.ReportId == id && (access.SeesInjuries || !item.Private) && (costs || !item.AboutCosts)));
    }

    /// <summary>History lines, the newest first, each with the finding, action or question it is about. A person's name is never looked up here.</summary>
    internal static async Task<List<EhsHistoryDto>> Lines(ApplicationDbContext db, IQueryable<EhsHistory> history)
    {
        var lines = await history.AsNoTracking().OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Change)
            .Select(item => new { item.PartId, Line = new EhsHistoryDto { Id = item.Id, Change = item.Change, OldValue = item.OldValue, NewValue = item.NewValue, Reason = item.Reason, By = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, At = item.CreatedAt } }).ToListAsync();
        var parts = lines.Select(item => item.PartId).OfType<Guid>().Distinct().ToList();
        var names = await db.EhsActions.IgnoreQueryFilters().Where(item => parts.Contains(item.Id)).Select(item => new { item.Id, item.Number }).ToDictionaryAsync(item => item.Id, item => item.Number);
        foreach (var finding in await db.EhsFindings.IgnoreQueryFilters().Where(item => parts.Contains(item.Id)).Select(item => new { item.Id, item.Title }).ToListAsync()) names[finding.Id] = finding.Title;
        foreach (var question in await db.EhsInspectionQuestions.IgnoreQueryFilters().Where(item => parts.Contains(item.Id)).Select(item => new { item.Id, item.Text }).ToListAsync()) names[question.Id] = question.Text;
        foreach (var term in await db.EhsLicenceTerms.IgnoreQueryFilters().Where(item => parts.Contains(item.Id)).Select(item => new { item.Id, item.DocumentNumber }).ToListAsync()) names[term.Id] = term.DocumentNumber;
        foreach (var cost in await db.EhsIncidentCosts.IgnoreQueryFilters().Where(item => parts.Contains(item.Id)).Select(item => new { item.Id, item.Title }).ToListAsync()) names[cost.Id] = cost.Title;
        foreach (var item in lines) if (item.PartId is { } part) item.Line.Part = names.GetValueOrDefault(part);
        return lines.Select(item => item.Line).ToList();
    }

    /// <summary>
    /// The reporter's own report. What the EHS team wrote into it later stays with the team: the reporter keeps seeing their own words.
    /// </summary>
    public async Task<Result<EhsOwnReportDto>> GetOwn(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var report = await db.EhsReports.AsNoTracking().Include(item => item.Site).Include(item => item.ReportedFor).FirstOrDefaultAsync(item => item.Id == id && item.ReportedById == actor);
        if (report is null) return EhsReports.NoReport;
        var lines = await db.EhsHistory.AsNoTracking().Where(item => item.ReportId == id && !item.Private && !item.AboutCosts).OrderBy(item => item.CreatedAt).Select(item => new { item.Change, item.OldValue, item.CreatedAt }).ToListAsync();
        var started = lines.FirstOrDefault(item => item.Change is EhsReports.StartedChange or EhsReports.RecordedChange)?.CreatedAt;
        string Sent(string field, string now) => started is null ? now : lines.Where(item => item.Change == field && item.CreatedAt > started).Select(item => new { item.OldValue }).FirstOrDefault() is { } first ? first.OldValue : now;
        return new EhsOwnReportDto
        {
            Id = report.Id, Kind = report.Kind, Number = report.Number, Title = Sent("Title", report.Title), Details = Sent("Details", report.Details), ExactPlace = Sent("Exact place", report.ExactPlace),
            HappenedAt = report.HappenedAt, Site = Choice(report.Site?.Id, report.Site?.Name), ReportedAt = report.CreatedAt, ReportedForId = report.ReportedForId, ReportedFor = ReportedFor(report),
            SomebodyHurt = report.SomebodyHurt, StillDangerous = report.StillDangerous, Status = report.Status, Version = report.Version,
            Files = access.Holds(PermissionKeys.CanViewEhsFile) ? await Files(db.EhsFiles.Where(item => item.ReportId == id && item.CreatedById == actor && (access.SeesInjuries || !item.ShowsInjury))) : [],
        };
    }

    /// <summary>What an incident cost, for somebody who may see the incident and its costs.</summary>
    public async Task<Result<EhsIncidentCostsDto>> Costs(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.Holds(PermissionKeys.CanViewIncidentCosts)) return EhsWork.Refused(PermissionKeys.CanViewIncidentCosts);
        var report = await db.EhsReports.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.Kind == EhsReportKind.Incident);
        return report is null || !await access.SeesAllOf(report) ? EhsReports.NoReport : await CostsOf(id);
    }

    /// <summary>For somebody of whom is known that they may see the costs.</summary>
    internal async Task<EhsIncidentCostsDto> CostsOf(Guid id)
    {
        var costs = await db.EhsIncidentCosts.AsNoTracking().Where(item => item.ReportId == id).OrderBy(item => item.Date).ThenBy(item => item.CreatedAt).ToListAsync();
        // Read apart from the costs: one whose currency was deleted since must stay in the list and in the total.
        var (types, currencies, actions) = (costs.Select(item => item.TypeId).ToList(), costs.Select(item => item.CurrencyId).ToList(), costs.Select(item => item.ActionId).OfType<Guid>().ToList());
        var typeNames = await db.EhsListItems.IgnoreQueryFilters().Where(item => types.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name);
        var currencyNames = await db.Currencies.IgnoreQueryFilters().Where(item => currencies.Contains(item.Id)).Select(item => new EhsCurrencyChoiceDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToDictionaryAsync(item => item.Id);
        var actionNumbers = await db.EhsActions.IgnoreQueryFilters().Where(item => actions.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Number);
        return new EhsIncidentCostsDto
        {
            Costs = costs.Select(item => new EhsIncidentCostDto
            {
                Id = item.Id, Title = item.Title, Type = Choice(item.TypeId, typeNames.GetValueOrDefault(item.TypeId)), Currency = currencyNames.GetValueOrDefault(item.CurrencyId), Date = item.Date,
                Rate = item.Rate, Quantity = item.Quantity, Total = item.Total, Notes = item.Notes, ActionId = item.ActionId, Action = item.ActionId is { } action ? actionNumbers.GetValueOrDefault(action) : null,
            }).ToList(),
            Totals = costs.GroupBy(item => item.CurrencyId).Select(group => new EhsCostTotalDto { Currency = currencyNames.GetValueOrDefault(group.Key), Total = group.Sum(item => item.Total) }).OrderBy(item => item.Currency?.Name).ToList(),
        };
    }

    public async Task<Result<EhsOptionsDto>> Options()
    {
        var items = await db.EhsListItems.AsNoTracking().OrderBy(item => item.Order).ThenBy(item => item.Name).Select(item => new { item.Kind, item.Id, item.Name, item.Active }).ToListAsync();
        List<EhsTypeChoiceDto> Of(EhsListKind kind) => items.Where(item => item.Kind == kind).Select(item => new EhsTypeChoiceDto { Id = item.Id, Name = item.Name, Active = item.Active }).ToList();
        return new EhsOptionsDto
        {
            Sites = await db.Sites.AsNoTracking().OrderBy(item => item.Name).Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            Departments = await db.Departments.AsNoTracking().OrderBy(item => item.Name).Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            IncidentTypes = Of(EhsListKind.IncidentType), ObservationTypes = Of(EhsListKind.ObservationType), Severities = Of(EhsListKind.Severity), InjuryTypes = Of(EhsListKind.InjuryType),
            FindingTypes = Of(EhsListKind.FindingType), CauseTypes = Of(EhsListKind.CauseType), EffectTypes = Of(EhsListKind.EffectType), CostTypes = Of(EhsListKind.CostType),
            Currencies = await db.Currencies.AsNoTracking().OrderByDescending(item => item.IsBaseCurrency).ThenBy(item => item.Name).Select(item => new EhsCurrencyChoiceDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToListAsync(),
        };
    }

    /// <summary>Everybody who works here, with only what a picker needs: never the employee record.</summary>
    public async Task<Result<List<EhsPersonChoiceDto>>> People() => await db.Employees.AsNoTracking().Where(item => item.Status == EmployeeStatus.Active)
        .OrderBy(item => item.FirstName).ThenBy(item => item.LastName).Select(item => new EhsPersonChoiceDto { Id = item.Id, Name = item.FirstName + " " + item.LastName, Department = item.Department.Name }).ToListAsync();

    internal static Task<List<EhsReportFileDto>> Files(IQueryable<EhsFile> files) => files.AsNoTracking().OrderBy(item => item.CreatedAt).Select(item => new EhsReportFileDto
    {
        Id = item.Id, Name = item.Name, ContentType = item.ContentType, Size = item.Size, ShowsInjury = item.ShowsInjury, AddedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, AddedAt = item.CreatedAt,
    }).ToListAsync();

    private static EhsChoiceDto Choice(Guid? id, string name) => id is { } value ? new EhsChoiceDto { Id = value, Name = name } : null;
    private static string NameOf(DOMAIN.Entities.Users.User user) => user is null ? null : NameOf(user.FirstName, user.LastName);
    private static string NameOf(string first, string last) => $"{first} {last}".Trim();
    private static string ReportedFor(EhsReport report) => report.ReportedFor is { } person ? NameOf(person.FirstName, person.LastName) : report.ReportedForName;
}
