using System.Linq.Expressions;
using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What each person may read of the inspections.</summary>
public sealed class EhsInspectionViews(ApplicationDbContext db)
{
    private const int LargestPage = 100;
    private static DateTime Today => DateTime.UtcNow.Date;

    public async Task<Result<Paginateable<IEnumerable<EhsInspectionLineDto>>>> List(EhsInspectionQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.SeesInspections) return EhsWork.Refused(PermissionKeys.CanViewAllEhsInspections);
        var inspections = await access.VisibleInspections();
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
            inspections = inspections.Where(item => item.Number.ToLower().Contains(words) || item.Title.ToLower().Contains(words) || item.ChecklistName.ToLower().Contains(words));
        }
        return await Page(inspections, query.Page, query.PageSize);
    }

    /// <summary>What a person must still carry out, the most urgent first; or what they submitted, or no longer have to do.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsInspectionLineDto>>>> Own(bool finished, int page, int pageSize, Guid actor) => await Page(db.EhsInspections.AsNoTracking()
        .Where(item => item.InspectorId == actor && finished != (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress)), page, pageSize);

    /// <summary>For people who may see the whole inspection.</summary>
    public async Task<Result<EhsInspectionDto>> Get(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var inspection = await Load(id);
        return inspection is null || !await access.SeesAllOf(inspection) ? EhsInspections.NoInspection : await WithClosing(await Dto(inspection, access), inspection, access);
    }

    /// <summary>For the inspector, without what the EHS team wrote about the closing.</summary>
    public async Task<Result<EhsInspectionDto>> GetOwn(Guid id, Guid actor)
    {
        var inspection = await Load(id);
        return inspection is null || inspection.InspectorId != actor ? EhsInspections.NoInspection : await Dto(inspection, await EhsAccess.For(db, actor));
    }

    public async Task<Result<List<EhsHistoryDto>>> History(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var inspection = await db.EhsInspections.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        if (inspection is null || !await access.SeesAllOf(inspection)) return EhsInspections.NoInspection;
        return await EhsReportViews.Lines(db, db.EhsHistory.Where(item => item.InspectionId == id && (access.SeesInjuries || !item.Private)));
    }

    private Task<EhsInspection> Load(Guid id) => db.EhsInspections.AsNoTracking().Include(item => item.Inspector).Include(item => item.CreatedBy).Include(item => item.ClosureRequestedBy).Include(item => item.ClosedBy).Include(item => item.Sites).ThenInclude(item => item.Site)
        .Include(item => item.Questions).ThenInclude(item => item.AnsweredBy).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id);

    private async Task<EhsInspectionDto> Dto(EhsInspection inspection, EhsAccess access)
    {
        var id = inspection.Id;
        var visible = access.Holds(PermissionKeys.CanViewEhsFile) ? db.EhsFiles.Where(item => item.InspectionId == id && (access.SeesInjuries || !item.ShowsInjury)) : db.EhsFiles.Where(item => false);
        var question = await visible.Select(item => new { item.Id, item.QuestionId }).ToDictionaryAsync(item => item.Id, item => item.QuestionId);
        var files = await EhsReportViews.Files(visible);
        var working = EhsInspections.Working(inspection);
        return new EhsInspectionDto
        {
            Id = id, Number = inspection.Number, Title = inspection.Title, ChecklistName = inspection.ChecklistName, InspectorId = inspection.InspectorId, Inspector = NameOf(inspection.Inspector),
            Sites = inspection.Sites.Where(item => item.Site is not null).OrderBy(item => item.Site.Name).Select(item => new EhsChoiceDto { Id = item.SiteId, Name = item.Site.Name }).ToList(),
            DueDate = DateOnly.FromDateTime(inspection.DueDate), Overdue = working && inspection.DueDate < Today, Status = inspection.Status, Notes = inspection.Notes, CreatedBy = NameOf(inspection.CreatedBy), CreatedAt = inspection.CreatedAt,
            SubmittedAt = inspection.SubmittedAt, Version = inspection.Version, IsMine = inspection.InspectorId == access.Actor, HasFollowUp = await EhsInspections.FollowedUp(db, id),
            ReturnReason = !working ? null : await db.EhsHistory.Where(item => item.InspectionId == id && item.Change == EhsInspections.ReturnedChange && item.PartId == null).OrderByDescending(item => item.CreatedAt).Select(item => item.Reason).FirstOrDefaultAsync(),
            Questions = inspection.Questions.OrderBy(item => item.Order).Select(item => new EhsInspectionAnswerDto
            {
                Id = item.Id, Section = item.Section, Text = item.Text, Type = item.Type, Options = item.Options, Required = item.Required, Answer = item.Type == EhsQuestionType.Checkbox ? null : item.Answer,
                Choices = item.Type == EhsQuestionType.Checkbox ? EhsChecklists.Apart(item.Answer) : [], Comment = item.Comment, AnsweredBy = NameOf(item.AnsweredBy), AnsweredAt = item.AnsweredAt,
                Files = files.Where(file => question.GetValueOrDefault(file.Id) == item.Id).ToList(),
            }).ToList(),
            Files = files.Where(file => question.GetValueOrDefault(file.Id) is null).ToList(),
        };
    }

    private async Task<EhsInspectionDto> WithClosing(EhsInspectionDto shown, EhsInspection inspection, EhsAccess access)
    {
        shown.MissingToClose = inspection.Status is EhsInspectionStatus.Submitted or EhsInspectionStatus.AwaitingClosure ? await EhsInspections.MissingToClose(db, inspection.Id) : [];
        (shown.ClosureRequestedAt, shown.ClosureRequestedBy, shown.ClosedAt, shown.ClosedBy) = (inspection.ClosureRequestedAt, NameOf(inspection.ClosureRequestedBy), inspection.ClosedAt, NameOf(inspection.ClosedBy));
        shown.MayDecideClosure = inspection.Status == EhsInspectionStatus.AwaitingClosure && access.Holds(PermissionKeys.CanCloseEhsInspection) && await DirectApprovals.MayDecide(db, DirectApprovalTypes.EhsInspection, inspection.Id, access.Actor);
        shown.StatusReason = await EhsInspections.StatusReason(db, inspection);
        return shown;
    }

    private static async Task<Paginateable<IEnumerable<EhsInspectionLineDto>>> Page(IQueryable<EhsInspection> inspections, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, LargestPage);
        var total = await inspections.CountAsync();
        // Finished work goes below what still has to be done.
        var rows = await inspections.OrderBy(item => item.Status == EhsInspectionStatus.Closed || item.Status == EhsInspectionStatus.Cancelled).ThenBy(item => item.DueDate).ThenBy(item => item.Number)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(Line(Today)).ToListAsync();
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
