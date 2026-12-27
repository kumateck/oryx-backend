using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>The open records and their actions, counted only over what this person may see. Nothing about injuries is in it.</summary>
public sealed class EhsOverview(ApplicationDbContext db)
{
    private const int LargestPage = 100;
    private static DateTime Today => DateTime.UtcNow.Date;

    public async Task<Result<EhsOverviewDto>> Get(Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!Kinds(access).Any() && !access.SeesSome(EhsInspectionKind.Inspection)) return EhsWork.Refused(EhsAccess.AllKey(EhsReportKind.Incident));
        var open = Open(await access.Visible());
        var inspections = (await access.VisibleInspections(EhsInspectionKind.Inspection)).Where(item => item.Status != EhsInspectionStatus.Closed && item.Status != EhsInspectionStatus.Cancelled);
        var counts = await open.GroupBy(item => new { item.Kind, item.Status }).Select(group => new { group.Key.Kind, group.Key.Status, Count = group.Count() }).ToListAsync();
        int Of(EhsReportKind kind, EhsReportStatus status) => counts.Where(item => item.Kind == kind && item.Status == status).Sum(item => item.Count);
        var today = Today;
        var actions = db.EhsActions.AsNoTracking().Where(item => (open.Any(report => report.Id == item.ReportId) || inspections.Any(inspection => inspection.Id == item.InspectionId)) && item.Status != EhsActionStatus.Closed && item.Status != EhsActionStatus.Cancelled);
        return new EhsOverviewDto
        {
            Kinds = Kinds(access).Select(kind => new EhsOverviewKindDto
            {
                Kind = kind, Reported = Of(kind, EhsReportStatus.Reported), InProgress = Of(kind, EhsReportStatus.InProgress), AwaitingClosure = Of(kind, EhsReportStatus.AwaitingClosure),
            }).ToList(),
            Inspections = !access.SeesSome(EhsInspectionKind.Inspection) ? null : new EhsOverviewInspectionsDto
            {
                ToDo = await inspections.CountAsync(item => item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress),
                Overdue = await inspections.CountAsync(item => (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress) && item.DueDate < today),
                Submitted = await inspections.CountAsync(item => item.Status == EhsInspectionStatus.Submitted), AwaitingClosure = await inspections.CountAsync(item => item.Status == EhsInspectionStatus.AwaitingClosure),
            },
            OpenActions = await actions.CountAsync(), OverdueActions = await actions.CountAsync(item => item.Status != EhsActionStatus.Done && item.DueDate < today),
            ActionsToCheck = await actions.CountAsync(item => item.Status == EhsActionStatus.Done),
        };
    }

    /// <summary>The open records: first those with overdue work, then the oldest.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsOverviewLineDto>>>> Records(EhsOverviewQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!Kinds(access).Any()) return EhsWork.Refused(EhsAccess.AllKey(EhsReportKind.Incident));
        var today = Today;
        var records = Open(await access.Visible());
        if (query.Kind is { } kind) records = records.Where(item => item.Kind == kind);
        if (query.Status is { } status) records = records.Where(item => item.Status == status);
        if (query.Overdue) records = records.Where(item => item.Actions.Any(action => action.DueDate < today && (action.Status == EhsActionStatus.Open || action.Status == EhsActionStatus.InProgress)));
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, LargestPage);
        var total = await records.CountAsync();
        var rows = await records.OrderByDescending(item => item.Actions.Any(action => action.DueDate < today && (action.Status == EhsActionStatus.Open || action.Status == EhsActionStatus.InProgress)))
            .ThenBy(item => item.HappenedAt).ThenBy(item => item.Number).Skip((page - 1) * pageSize).Take(pageSize).Select(item => new EhsOverviewLineDto
            {
                Id = item.Id, Kind = item.Kind, Number = item.Number, Title = item.Title, Site = item.Site.Name, HappenedAt = item.HappenedAt, Status = item.Status, StillDangerous = item.StillDangerous,
                OpenActions = item.Actions.Count(action => action.Status != EhsActionStatus.Closed && action.Status != EhsActionStatus.Cancelled),
                ClosedActions = item.Actions.Count(action => action.Status == EhsActionStatus.Closed),
                OverdueActions = item.Actions.Count(action => action.DueDate < today && (action.Status == EhsActionStatus.Open || action.Status == EhsActionStatus.InProgress)),
            }).ToListAsync();
        return PaginationHelper.Page(rows, page, pageSize, total);
    }

    private static IEnumerable<EhsReportKind> Kinds(EhsAccess access) => Enum.GetValues<EhsReportKind>().Where(kind => access.SeesEvery(kind) || access.SeesTeam(kind));

    private static IQueryable<EhsReport> Open(IQueryable<EhsReport> reports) =>
        reports.Where(item => item.Status == EhsReportStatus.Reported || item.Status == EhsReportStatus.InProgress || item.Status == EhsReportStatus.AwaitingClosure);
}
