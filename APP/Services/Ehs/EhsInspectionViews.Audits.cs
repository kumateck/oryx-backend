using System.Linq.Expressions;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

public sealed partial class EhsInspectionViews
{
    public async Task<Result<Paginateable<IEnumerable<EhsAuditLineDto>>>> Audits(EhsAuditQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.SeesSome(EhsInspectionKind.Audit)) return EhsWork.Refused(EhsInspectionKeys.Of(EhsInspectionKind.Audit).All);
        var audits = Matching(await access.VisibleInspections(EhsInspectionKind.Audit), query);
        if (query.Type is { } type) audits = audits.Where(item => item.Audit.Type == type);
        return await Page(audits, query.Page, query.PageSize, AuditLine(Today, actor));
    }

    /// <summary>The audits a person leads or is in the team of: those still to answer, or those submitted or no longer to be done.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsAuditLineDto>>>> OwnAudits(bool finished, int page, int pageSize, Guid actor) => await Page(db.EhsInspections.AsNoTracking()
        .Where(item => item.Kind == EhsInspectionKind.Audit && (item.InspectorId == actor || item.Audit.Members.Any(member => member.UserId == actor))
            && finished != (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress)), page, pageSize, AuditLine(Today, actor));

    /// <summary>For people who may see the whole audit.</summary>
    public async Task<Result<EhsAuditDto>> GetAudit(Guid id, Guid actor) => await GetAudit(id, await EhsAccess.For(db, actor));

    internal async Task<Result<EhsAuditDto>> GetAudit(Guid id, EhsAccess access)
    {
        var audit = await Load(id, EhsInspectionKind.Audit);
        return audit is null || !await access.SeesAllOf(audit) ? EhsInspections.NoAudit : await WithClosing(await Audit(audit, access), audit, access);
    }

    /// <summary>For the lead auditor and the team, without what the EHS team wrote about the closing.</summary>
    public async Task<Result<EhsAuditDto>> GetOwnAudit(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var audit = await Load(id, EhsInspectionKind.Audit);
        return audit is null || !await access.CarriesOut(audit) ? EhsInspections.NoAudit : await Audit(audit, access);
    }

    private async Task<EhsAuditDto> Audit(EhsInspection inspection, EhsAccess access)
    {
        var audit = inspection.Audit;
        return await Fill(new EhsAuditDto
        {
            Type = audit.Type, PlannedFrom = DateOnly.FromDateTime(audit.PlannedFrom), IsLead = inspection.InspectorId == access.Actor, Scope = audit.Scope, Standard = audit.Standard, ClosingNotes = audit.ClosingNotes,
            // Somebody whose account was deleted stays in the team, without a name.
            Team = audit.Members.Select(item => new EhsChoiceDto { Id = item.UserId, Name = NameOf(item.User) }).OrderBy(item => item.Name).ToList(),
            Outsiders = audit.Outsiders.OrderBy(item => item.Order).Select(item => new EhsOutsiderDto { Name = item.Name, Organisation = item.Organisation }).ToList(),
            NotResponsible = await EhsInspections.NotResponsible(db, inspection),
        }, inspection, access);
    }

    private static Expression<Func<EhsInspection, EhsAuditLineDto>> AuditLine(DateTime today, Guid actor) => item => new EhsAuditLineDto
    {
        Id = item.Id, Number = item.Number, Title = item.Title, ChecklistName = item.ChecklistName, InspectorId = item.InspectorId, Inspector = item.Inspector == null ? null : item.Inspector.FirstName + " " + item.Inspector.LastName,
        Sites = item.Sites.OrderBy(link => link.Site.Name).Select(link => new EhsChoiceDto { Id = link.SiteId, Name = link.Site.Name }).ToList(), DueDate = DateOnly.FromDateTime(item.DueDate),
        Overdue = item.DueDate < today && (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress), Status = item.Status,
        Type = item.Audit.Type, PlannedFrom = DateOnly.FromDateTime(item.Audit.PlannedFrom), IsLead = item.InspectorId == actor,
    };
}
