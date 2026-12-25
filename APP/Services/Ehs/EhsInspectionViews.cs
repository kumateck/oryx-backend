using System.Linq.Expressions;
using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What each person may read of the inspections, and in the part for audits of those. No list or page of one kind shows the other.</summary>
public sealed partial class EhsInspectionViews(ApplicationDbContext db)
{
    private const int LargestPage = 100;
    private static DateTime Today => DateTime.UtcNow.Date;

    public async Task<Result<Paginateable<IEnumerable<EhsInspectionLineDto>>>> List(EhsInspectionQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.SeesSome(EhsInspectionKind.Inspection)) return EhsWork.Refused(EhsInspectionKeys.Of(EhsInspectionKind.Inspection).All);
        return await Page(Matching(await access.VisibleInspections(EhsInspectionKind.Inspection), query), query.Page, query.PageSize, Line(Today));
    }

    private static IQueryable<EhsInspection> Matching(IQueryable<EhsInspection> inspections, EhsInspectionQuery query)
    {
        var today = Today;
        if (query.Status is { } status) inspections = inspections.Where(item => item.Status == status);
        if (query.Overdue) inspections = inspections.Where(item => item.DueDate < today && (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress));
        if (query.InspectorId is { } inspector) inspections = inspections.Where(item => item.InspectorId == inspector);
        if (query.SiteId is { } site) inspections = inspections.Where(item => item.Sites.Any(link => link.SiteId == site));
        if (query.From is { } from) inspections = inspections.Where(item => item.DueDate >= from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (query.To is { } to) inspections = inspections.Where(item => item.DueDate <= to.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var words = query.Search.Trim().ToLower();
            inspections = inspections.Where(item => item.Number.ToLower().Contains(words) || item.Title.ToLower().Contains(words) || item.ChecklistName != null && item.ChecklistName.ToLower().Contains(words));
        }
        return inspections;
    }

    /// <summary>What a person must still carry out, the most urgent first; or what they submitted, or no longer have to do.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsInspectionLineDto>>>> Own(bool finished, int page, int pageSize, Guid actor) => await Page(db.EhsInspections.AsNoTracking()
        .Where(item => item.Kind == EhsInspectionKind.Inspection && item.InspectorId == actor && finished != (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress)), page, pageSize, Line(Today));

    /// <summary>For people who may see the whole inspection.</summary>
    public async Task<Result<EhsInspectionDto>> Get(Guid id, Guid actor) => await Get(id, await EhsAccess.For(db, actor));

    internal async Task<Result<EhsInspectionDto>> Get(Guid id, EhsAccess access)
    {
        var inspection = await Load(id, EhsInspectionKind.Inspection);
        return inspection is null || !await access.SeesAllOf(inspection) ? EhsInspections.NoInspection : await WithClosing(await Fill(new EhsInspectionDto(), inspection, access), inspection, access);
    }

    /// <summary>For the inspector, without what the EHS team wrote about the closing.</summary>
    public async Task<Result<EhsInspectionDto>> GetOwn(Guid id, Guid actor)
    {
        var inspection = await Load(id, EhsInspectionKind.Inspection);
        return inspection is null || inspection.InspectorId != actor ? EhsInspections.NoInspection : await Fill(new EhsInspectionDto(), inspection, await EhsAccess.For(db, actor));
    }

    public async Task<Result<List<EhsHistoryDto>>> History(Guid id, Guid actor, EhsInspectionKind kind = EhsInspectionKind.Inspection)
    {
        var access = await EhsAccess.For(db, actor);
        var inspection = await db.EhsInspections.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.Kind == kind);
        if (inspection is null || !await access.SeesAllOf(inspection)) return EhsInspections.None(kind);
        return await EhsReportViews.Lines(db, db.EhsHistory.Where(item => item.InspectionId == id && (access.SeesInjuries || !item.Private)));
    }

    private Task<EhsInspection> Load(Guid id, EhsInspectionKind kind) => db.EhsInspections.AsNoTracking().Include(item => item.Inspector).Include(item => item.CreatedBy).Include(item => item.ClosureRequestedBy).Include(item => item.ClosedBy).Include(item => item.Sites).ThenInclude(item => item.Site)
        .Include(item => item.Questions).ThenInclude(item => item.AnsweredBy).Include(item => item.Audit).ThenInclude(item => item.Members).ThenInclude(item => item.User).Include(item => item.Audit).ThenInclude(item => item.Outsiders)
        .AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id && item.Kind == kind);

    private async Task<T> Fill<T>(T shown, EhsInspection inspection, EhsAccess access) where T : EhsInspectionDto
    {
        var id = inspection.Id;
        var visible = access.Holds(PermissionKeys.CanViewEhsFile) ? db.EhsFiles.Where(item => item.InspectionId == id && (access.SeesInjuries || !item.ShowsInjury)) : db.EhsFiles.Where(item => false);
        var question = await visible.Select(item => new { item.Id, item.QuestionId }).ToDictionaryAsync(item => item.Id, item => item.QuestionId);
        var files = await EhsReportViews.Files(visible);
        var working = EhsInspections.Working(inspection);
        (shown.Id, shown.Number, shown.Title, shown.ChecklistName, shown.InspectorId, shown.Inspector) = (id, inspection.Number, inspection.Title, inspection.ChecklistName, inspection.InspectorId, NameOf(inspection.Inspector));
        shown.Sites = inspection.Sites.Where(item => item.Site is not null).OrderBy(item => item.Site.Name).Select(item => new EhsChoiceDto { Id = item.SiteId, Name = item.Site.Name }).ToList();
        (shown.DueDate, shown.Overdue, shown.Status, shown.Notes, shown.CreatedBy, shown.CreatedAt) = (DateOnly.FromDateTime(inspection.DueDate), working && inspection.DueDate < Today, inspection.Status, inspection.Notes, NameOf(inspection.CreatedBy), inspection.CreatedAt);
        (shown.SubmittedAt, shown.Version, shown.IsMine, shown.HasFollowUp) = (inspection.SubmittedAt, inspection.Version, await access.CarriesOut(inspection), await EhsInspections.FollowedUp(db, id));
        shown.ReturnReason = !working ? null : await db.EhsHistory.Where(item => item.InspectionId == id && item.Change == EhsInspections.ReturnedChange && item.PartId == null).OrderByDescending(item => item.CreatedAt).Select(item => item.Reason).FirstOrDefaultAsync();
        shown.Questions = inspection.Questions.OrderBy(item => item.Order).Select(item => new EhsInspectionAnswerDto
        {
            Id = item.Id, Section = item.Section, Text = item.Text, Type = item.Type, Options = item.Options, Required = item.Required, Answer = item.Type == EhsQuestionType.Checkbox ? null : item.Answer,
            Choices = item.Type == EhsQuestionType.Checkbox ? EhsChecklists.Apart(item.Answer) : [], Comment = item.Comment, AnsweredBy = NameOf(item.AnsweredBy), AnsweredAt = item.AnsweredAt, Version = item.Version,
            Files = files.Where(file => question.GetValueOrDefault(file.Id) == item.Id).ToList(),
        }).ToList();
        shown.Files = files.Where(file => question.GetValueOrDefault(file.Id) is null).ToList();
        return shown;
    }

    private async Task<T> WithClosing<T>(T shown, EhsInspection inspection, EhsAccess access) where T : EhsInspectionDto
    {
        shown.MissingToClose = inspection.Status is EhsInspectionStatus.Submitted or EhsInspectionStatus.AwaitingClosure ? await EhsInspections.MissingToClose(db, inspection.Id) : [];
        (shown.ClosureRequestedAt, shown.ClosureRequestedBy, shown.ClosedAt, shown.ClosedBy) = (inspection.ClosureRequestedAt, NameOf(inspection.ClosureRequestedBy), inspection.ClosedAt, NameOf(inspection.ClosedBy));
        shown.MayDecideClosure = inspection.Status == EhsInspectionStatus.AwaitingClosure && access.Holds(EhsInspectionKeys.Of(inspection.Kind).Close) && await DirectApprovals.MayDecide(db, DirectApprovalTypes.EhsClosureType(inspection.Kind), inspection.Id, access.Actor);
        shown.StatusReason = await EhsInspections.StatusReason(db, inspection);
        return shown;
    }

    private static async Task<Paginateable<IEnumerable<T>>> Page<T>(IQueryable<EhsInspection> inspections, int page, int pageSize, Expression<Func<EhsInspection, T>> line)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, LargestPage);
        var total = await inspections.CountAsync();
        // Finished work goes below what still has to be done.
        var rows = await inspections.OrderBy(item => item.Status == EhsInspectionStatus.Closed || item.Status == EhsInspectionStatus.Cancelled).ThenBy(item => item.DueDate).ThenBy(item => item.Number)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(line).ToListAsync();
        return PaginationHelper.Page(rows, page, pageSize, total);
    }

    private static Expression<Func<EhsInspection, EhsInspectionLineDto>> Line(DateTime today) => item => new EhsInspectionLineDto
    {
        Id = item.Id, Number = item.Number, Title = item.Title, ChecklistName = item.ChecklistName, InspectorId = item.InspectorId, Inspector = item.Inspector == null ? null : item.Inspector.FirstName + " " + item.Inspector.LastName,
        Sites = item.Sites.OrderBy(link => link.Site.Name).Select(link => new EhsChoiceDto { Id = link.SiteId, Name = link.Site.Name }).ToList(), DueDate = DateOnly.FromDateTime(item.DueDate),
        Overdue = item.DueDate < today && (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress), Status = item.Status,
    };

    private static string NameOf(DOMAIN.Entities.Users.User user) => user is null ? null : $"{user.FirstName} {user.LastName}".Trim();
}
