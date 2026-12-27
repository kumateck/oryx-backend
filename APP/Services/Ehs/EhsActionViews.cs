using System.Linq.Expressions;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What each person may read of the actions.</summary>
public sealed class EhsActionViews(ApplicationDbContext db)
{
    private const int LargestPage = 100;
    private static DateTime Today => DateTime.UtcNow.Date;

    public async Task<Result<Paginateable<IEnumerable<EhsActionLineDto>>>> List(EhsActionQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var actions = db.EhsActions.AsNoTracking();
        if (!access.Holds(PermissionKeys.CanViewAllEhsActions))
        {
            if (!access.Holds(PermissionKeys.CanViewTeamEhsActions)) return EhsWork.Refused(PermissionKeys.CanViewAllEhsActions);
            var team = await EhsAccess.Below(db, actor);
            actions = actions.Where(item => team.Contains(item.ResponsibleId));
        }
        var today = Today;
        if (query.Status is { } status) actions = actions.Where(item => item.Status == status);
        if (query.Overdue) actions = actions.Where(item => item.DueDate < today && (item.Status == EhsActionStatus.Open || item.Status == EhsActionStatus.InProgress));
        if (query.ResponsibleId is { } responsible) actions = actions.Where(item => item.ResponsibleId == responsible);
        if (query.SiteId is { } site) actions = actions.Where(item => item.Report != null && (item.Report.SiteId == site || item.Report.OtherSites.Any(link => link.SiteId == site)) || item.Inspection != null && item.Inspection.Sites.Any(link => link.SiteId == site)
            || item.Regulation != null && (item.Regulation.Sites.Count == 0 || item.Regulation.Sites.Any(link => link.SiteId == site)) || item.Licence != null && (item.Licence.Sites.Count == 0 || item.Licence.Sites.Any(link => link.SiteId == site)));
        if (query.From is { } from) actions = actions.Where(item => item.DueDate >= from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (query.To is { } to) actions = actions.Where(item => item.DueDate <= to.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var words = query.Search.Trim().ToLower();
            actions = actions.Where(item => item.Number.ToLower().Contains(words) || item.Title.ToLower().Contains(words) || item.Report != null && item.Report.Number.ToLower().Contains(words)
                || item.Inspection != null && item.Inspection.Number.ToLower().Contains(words)
                || item.Regulation != null && item.Regulation.Reference.ToLower().Contains(words) || item.Licence != null && item.Licence.Name.ToLower().Contains(words));
        }
        return await Page(actions, query.Page, query.PageSize);
    }

    /// <summary>What a person must do themselves, the most urgent first; or what they finished, or no longer have to do.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsActionLineDto>>>> Own(bool finished, int page, int pageSize, Guid actor) =>
        await Page(db.EhsActions.AsNoTracking().Where(item => item.ResponsibleId == actor && finished != (item.Status == EhsActionStatus.Open || item.Status == EhsActionStatus.InProgress)), page, pageSize);

    /// <summary>The actions of a report, for everybody who may see the whole report.</summary>
    public Task<Result<List<EhsActionLineDto>>> OfReport(Guid reportId, Guid actor) => Of(reportId, null, null, actor);

    public Task<Result<List<EhsActionLineDto>>> OfRegulation(Guid regulationId, Guid actor) => Of(null, null, null, actor, regulationId);

    public Task<Result<List<EhsActionLineDto>>> OfLicence(Guid licenceId, Guid actor) => Of(null, null, null, actor, null, licenceId);

    public Task<Result<List<EhsActionLineDto>>> OfInspection(Guid inspectionId, Guid actor, EhsInspectionKind kind = EhsInspectionKind.Inspection) => Of(null, inspectionId, kind, actor);

    private async Task<Result<List<EhsActionLineDto>>> Of(Guid? reportId, Guid? inspectionId, EhsInspectionKind? kind, Guid actor, Guid? regulationId = null, Guid? licenceId = null)
    {
        var access = await EhsAccess.For(db, actor);
        var record = await EhsRecord.Load(db, reportId, inspectionId, regulationId, licenceId);
        if (record is null || !record.Is(kind) || !await record.SeenBy(access)) return EhsReports.NoReport;
        return await db.EhsActions.AsNoTracking().Where(item => item.ReportId == reportId && item.InspectionId == inspectionId && item.RegulationId == regulationId && item.LicenceId == licenceId).OrderBy(item => item.Number).Select(Line(Today, true)).ToListAsync();
    }

    public async Task<Result<EhsActionDto>> Get(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var action = await EhsActions.WithRecord(db.EhsActions.AsNoTracking()).Include(item => item.Finding).Include(item => item.Responsible)
            .Include(item => item.CreatedBy).Include(item => item.ClosedBy).FirstOrDefaultAsync(item => item.Id == id);
        if (action is null || !await access.Sees(action)) return EhsActions.NoAction;
        var whole = await EhsRecord.Of(action).SeenBy(access);
        var files = access.Holds(PermissionKeys.CanViewEhsFile) ? await db.EhsFiles.AsNoTracking().Where(item => item.ActionId == id && (access.SeesInjuries || !item.ShowsInjury)).Select(item => new { item.Id, item.CommentId }).ToDictionaryAsync(item => item.Id, item => item.CommentId) : [];
        var shown = files.Count == 0 ? [] : await EhsReportViews.Files(db.EhsFiles.Where(item => files.Keys.Contains(item.Id)));
        var comments = await db.EhsComments.AsNoTracking().Where(item => item.ActionId == id).OrderBy(item => item.CreatedAt)
            .Select(item => new EhsCommentDto { Id = item.Id, Text = item.Text, By = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, At = item.CreatedAt }).ToListAsync();
        foreach (var comment in comments) comment.Files = shown.Where(file => files[file.Id] == comment.Id).ToList();
        return new EhsActionDto
        {
            Id = action.Id, Number = action.Number, Title = action.Title, Description = action.Description, Status = action.Status, DueDate = DateOnly.FromDateTime(action.DueDate),
            Overdue = action.DueDate < Today && EhsActions.Working(action), ResponsibleId = action.ResponsibleId, Responsible = NameOf(action.Responsible), FindingId = whole ? action.FindingId : null, Finding = whole ? action.Finding?.Title : null,
            ReportId = action.ReportId, ReportKind = action.Report?.Kind, ReportNumber = action.Report?.Number, ReportTitle = action.Report?.Title, ReportStatus = action.Report?.Status, Site = EhsRecord.Of(action).Site,
            InspectionId = action.InspectionId, InspectionKind = action.Inspection?.Kind, InspectionNumber = action.Inspection?.Number, InspectionTitle = action.Inspection?.Title, InspectionStatus = action.Inspection?.Status,
            RegulationId = action.RegulationId, RegulationReference = action.Regulation?.Reference, RegulationTitle = action.Regulation?.Title, LicenceId = action.LicenceId, LicenceName = action.Licence?.Name, RecordEnded = (action.Regulation?.EndedAt ?? action.Licence?.EndedAt) is not null,
            GivenBy = NameOf(action.CreatedBy), GivenAt = action.CreatedAt, DoneAt = action.DoneAt, ClosedAt = action.ClosedAt, ClosedBy = NameOf(action.ClosedBy), Version = action.Version,
            IsMine = action.ResponsibleId == actor, SeesRecord = whole, MayCheck = whole && EhsActions.MayCheck(action, await EhsSetup.Rules(db), actor),
            Comments = comments, Files = shown.Where(file => files[file.Id] is null).ToList(),
            // The finding is a part of the record, so its name stays with the people who may see that.
            History = await EhsReportViews.Lines(db, db.EhsHistory.Where(item => item.PartId == id && (access.SeesInjuries || !item.Private) && (whole || item.Change != EhsActions.FindingChange))),
        };
    }

    /// <summary>Who can be given an action, with only what a picker needs.</summary>
    public async Task<Result<List<EhsPersonChoiceDto>>> People() => await EhsActions.CanBeResponsible(db).AsNoTracking().OrderBy(item => item.FirstName).ThenBy(item => item.LastName)
        .Select(item => new EhsPersonChoiceDto { Id = item.Id, Name = item.FirstName + " " + item.LastName, Department = item.Department.Name }).ToListAsync();

    private static async Task<Paginateable<IEnumerable<EhsActionLineDto>>> Page(IQueryable<EhsAction> actions, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, LargestPage);
        var total = await actions.CountAsync();
        // Finished work goes below what still has to be done.
        var rows = await actions.OrderBy(item => item.Status == EhsActionStatus.Closed || item.Status == EhsActionStatus.Cancelled).ThenBy(item => item.DueDate).ThenBy(item => item.Number)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(Line(Today, false)).ToListAsync();
        return PaginationHelper.Page(rows, page, pageSize, total);
    }

    private static Expression<Func<EhsAction, EhsActionLineDto>> Line(DateTime today, bool whole) => item => new EhsActionLineDto
    {
        Id = item.Id, Number = item.Number, Title = item.Title, Status = item.Status, DueDate = DateOnly.FromDateTime(item.DueDate),
        Overdue = item.DueDate < today && (item.Status == EhsActionStatus.Open || item.Status == EhsActionStatus.InProgress),
        ResponsibleId = item.ResponsibleId, Responsible = item.Responsible.FirstName + " " + item.Responsible.LastName,
        FindingId = whole ? item.FindingId : null, ReportId = item.ReportId, ReportKind = (EhsReportKind?)item.Report.Kind, ReportNumber = item.Report.Number, ReportTitle = item.Report.Title, ReportStatus = (EhsReportStatus?)item.Report.Status,
        InspectionId = item.InspectionId, InspectionKind = (EhsInspectionKind?)item.Inspection.Kind, InspectionNumber = item.Inspection.Number, InspectionTitle = item.Inspection.Title, InspectionStatus = (EhsInspectionStatus?)item.Inspection.Status,
        RegulationId = item.RegulationId, RegulationReference = item.Regulation.Reference, RegulationTitle = item.Regulation.Title, LicenceId = item.LicenceId, LicenceName = item.Licence.Name,
        RecordEnded = item.Regulation != null && item.Regulation.EndedAt != null || item.Licence != null && item.Licence.EndedAt != null,
        Site = item.Report != null ? item.Report.Site.Name
            : item.Regulation != null ? item.Regulation.Sites.Count == 0 ? "all sites" : string.Join(", ", item.Regulation.Sites.OrderBy(link => link.Site.Name).Select(link => link.Site.Name).ToList())
            : item.Licence != null ? item.Licence.Sites.Count == 0 ? "all sites" : string.Join(", ", item.Licence.Sites.OrderBy(link => link.Site.Name).Select(link => link.Site.Name).ToList())
            : string.Join(", ", item.Inspection.Sites.OrderBy(link => link.Site.Name).Select(link => link.Site.Name).ToList()),
    };

    private static string NameOf(DOMAIN.Entities.Users.User user) => user is null ? null : $"{user.FirstName} {user.LastName}".Trim();
}
