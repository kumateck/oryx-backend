using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>The EHS lists, such as incident types, and the company's EHS rules.</summary>
public sealed class EhsSetup(ApplicationDbContext db)
{
    private const int LongestName = 100;
    private static readonly Error NoItem = Error.NotFound("Ehs.ListItem", "This choice was not found.");
    private static readonly Error SameName = Error.Conflict("Ehs.ListName", "This list already has a choice with that name.");

    internal static string KeyOf(string name) => name.Trim().ToUpperInvariant();

    public async Task<Result<List<EhsListItemDto>>> GetList(EhsListKind kind)
    {
        if (!Enum.IsDefined(kind)) return Error.Validation("Ehs.ListKind", "Choose a list.");
        var items = await db.EhsListItems.AsNoTracking().Where(item => item.Kind == kind).OrderBy(item => item.Order).ThenBy(item => item.Name).ToListAsync();
        var used = await UsedAmong(items.Select(item => item.Id).ToList());
        return items.Select(item => new EhsListItemDto { Id = item.Id, Kind = item.Kind, Name = item.Name, Order = item.Order, Active = item.Active, Used = used.Contains(item.Id) }).ToList();
    }

    public Task<Result<Guid>> AddItem(CreateEhsListItemRequest request, Guid actor) => ChangeList<Guid>(PermissionKeys.CanCreateEhsListItem, actor, async () =>
    {
        if (!Enum.IsDefined(request.Kind)) return Error.Validation("Ehs.ListKind", "Choose a list.");
        if (NameProblem(request.Name) is { } problem) return problem;
        var others = await db.EhsListItems.Where(item => item.Kind == request.Kind).Select(item => new { item.NameKey, item.Order }).ToListAsync();
        if (others.Any(item => item.NameKey == KeyOf(request.Name))) return SameName;
        var added = new EhsListItem
        {
            Id = Guid.NewGuid(), Kind = request.Kind, Name = request.Name.Trim(), NameKey = KeyOf(request.Name), Order = others.Select(item => item.Order).DefaultIfEmpty(0).Max() + 1,
        };
        db.EhsListItems.Add(added);
        await db.SaveChangesAsync();
        return added.Id;
    });

    public Task<Result<Guid>> UpdateItem(Guid id, UpdateEhsListItemRequest request, Guid actor) => ChangeList<Guid>(PermissionKeys.CanEditEhsListItem, actor, async () =>
    {
        if (NameProblem(request.Name) is { } problem) return problem;
        var kind = await db.EhsListItems.Where(item => item.Id == id).Select(item => (EhsListKind?)item.Kind).FirstOrDefaultAsync();
        if (kind is null) return NoItem;
        var list = await db.EhsListItems.Where(item => item.Kind == kind).OrderBy(item => item.Order).ThenBy(item => item.Name).ToListAsync();
        if (request.Order < 1 || request.Order > list.Count) return Error.Validation("Ehs.ListOrder", $"Choose a place from 1 to {list.Count}.");
        var changed = list.Single(item => item.Id == id);
        if (list.Any(item => item.Id != id && item.NameKey == KeyOf(request.Name))) return SameName;
        if (Needed(changed.Kind) && !request.Active && changed.Active && list.Count(item => item.Active) == 1)
            return Error.Validation("Ehs.ListEmpty", "Keep at least one choice switched on, otherwise nobody can fill in this field.");
        changed.Name = request.Name.Trim();
        changed.NameKey = KeyOf(request.Name);
        changed.Active = request.Active;
        list.Remove(changed);
        list.Insert(request.Order - 1, changed);
        Number(list);
        await db.SaveChangesAsync();
        return id;
    });

    public Task<Result<Guid>> DeleteItem(Guid id, Guid actor) => ChangeList<Guid>(PermissionKeys.CanDeleteEhsListItem, actor, async () =>
    {
        var removed = await db.EhsListItems.FirstOrDefaultAsync(item => item.Id == id);
        if (removed is null) return NoItem;
        if ((await UsedAmong([id])).Count > 0) return Error.Conflict("Ehs.ListUsed", "Records use this choice. Switch it off instead; it then stays on those records only.");
        var others = await db.EhsListItems.Where(item => item.Kind == removed.Kind && item.Id != id).OrderBy(item => item.Order).ThenBy(item => item.Name).ToListAsync();
        if (Needed(removed.Kind) && removed.Active && !others.Any(item => item.Active))
            return Error.Validation("Ehs.ListEmpty", "Keep at least one choice switched on, otherwise nobody can fill in this field.");
        db.EhsListItems.Remove(removed);
        Number(others);
        await db.SaveChangesAsync();
        return id;
    });

    /// <summary>Whether a form asks for a choice from this list. A governing body may always be left open.</summary>
    private static bool Needed(EhsListKind kind) => kind != EhsListKind.GoverningBody;

    /// <summary>The rules that count now: the saved ones, or the starting values.</summary>
    internal static async Task<EhsRules> Rules(ApplicationDbContext db) =>
        await db.EhsRules.AsNoTracking().FirstOrDefaultAsync(item => item.Id == EhsRules.OnlyId) ?? new EhsRules { Id = EhsRules.OnlyId };

    public async Task<Result<EhsRulesDto>> GetRules() => Dto(await Rules(db));

    public Task<Result<EhsRulesDto>> UpdateRules(EhsRulesDto request, Guid actor) => EhsWork.Write<EhsRulesDto>(db, "rules", PermissionKeys.CanEditEhsRules, actor, async _ =>
    {
        if (request.RemindDaysBefore is < 0 or > 60) return Error.Validation("Ehs.RemindDays", "The reminder can be sent 0 to 60 days before the due date.");
        if (request.RepeatOverdueDays is < 1 or > 60) return Error.Validation("Ehs.RepeatDays", "The reminder can be repeated every 1 to 60 days.");
        if (request.WarnLicenceDaysBefore is < 0 or > 365) return Error.Validation("Ehs.WarnDays", "The warning can be sent 0 to 365 days before a licence ends.");
        if (request.RemindCheckDaysBefore is < 0 or > 365) return Error.Validation("Ehs.CheckDays", "The reminder can be sent 0 to 365 days before the next check.");
        if (request.InjuryRateHours is not (null or 200_000 or 1_000_000)) return Error.Validation("Ehs.RateHours", "Injury rates are given for 200,000 or 1,000,000 hours.");
        var rules = await db.EhsRules.FirstOrDefaultAsync(item => item.Id == EhsRules.OnlyId);
        if ((rules?.Version ?? 0) != request.Version) return EhsWork.Changed;
        if (rules is null) db.EhsRules.Add(rules = new EhsRules { Id = EhsRules.OnlyId });
        rules.ActionsAreChecked = request.ActionsAreChecked;
        rules.RootCauseNeeded = request.RootCauseNeeded;
        rules.RemindDaysBefore = request.RemindDaysBefore;
        rules.RepeatOverdueDays = request.RepeatOverdueDays;
        rules.TellManagerWhenOverdue = request.TellManagerWhenOverdue;
        rules.AuditorsNotResponsible = request.AuditorsNotResponsible ?? rules.AuditorsNotResponsible;
        rules.WarnLicenceDaysBefore = request.WarnLicenceDaysBefore ?? rules.WarnLicenceDaysBefore;
        rules.RemindCheckDaysBefore = request.RemindCheckDaysBefore ?? rules.RemindCheckDaysBefore;
        rules.InjuryRateHours = request.InjuryRateHours ?? rules.InjuryRateHours;
        rules.Version++;
        await db.SaveChangesAsync();
        return Dto(rules);
    });

    private static EhsRulesDto Dto(EhsRules rules) => new()
    {
        ActionsAreChecked = rules.ActionsAreChecked, RootCauseNeeded = rules.RootCauseNeeded, RemindDaysBefore = rules.RemindDaysBefore,
        RepeatOverdueDays = rules.RepeatOverdueDays, TellManagerWhenOverdue = rules.TellManagerWhenOverdue, AuditorsNotResponsible = rules.AuditorsNotResponsible,
        WarnLicenceDaysBefore = rules.WarnLicenceDaysBefore, RemindCheckDaysBefore = rules.RemindCheckDaysBefore, InjuryRateHours = rules.InjuryRateHours, Version = rules.Version,
    };

    private Task<Result<T>> ChangeList<T>(string key, Guid actor, Func<Task<Result<T>>> change) => EhsWork.Write(db, "lists", key, actor, _ => change());

    /// <summary>Counts deleted rows too: a deleted finding still points at its choice.</summary>
    private async Task<HashSet<Guid>> UsedAmong(List<Guid> ids) =>
    [
        .. await db.EhsReportTypes.IgnoreQueryFilters().Where(row => ids.Contains(row.TypeId)).Select(row => row.TypeId).Distinct().ToListAsync(),
        .. await db.EhsReports.IgnoreQueryFilters().Where(row => row.SeverityId != null && ids.Contains(row.SeverityId.Value)).Select(row => row.SeverityId.Value).Distinct().ToListAsync(),
        .. await db.EhsIncidentCosts.IgnoreQueryFilters().Where(row => ids.Contains(row.TypeId)).Select(row => row.TypeId).Distinct().ToListAsync(),
        .. await db.EhsPersonInjuries.IgnoreQueryFilters().Where(row => ids.Contains(row.InjuryTypeId)).Select(row => row.InjuryTypeId).Distinct().ToListAsync(),
        .. await db.EhsFindings.IgnoreQueryFilters().Where(row => ids.Contains(row.TypeId)).Select(row => row.TypeId).Distinct().ToListAsync(),
        .. await db.EhsRegulationTypes.IgnoreQueryFilters().Where(row => ids.Contains(row.TypeId)).Select(row => row.TypeId).Distinct().ToListAsync(),
        .. await db.EhsRegulations.IgnoreQueryFilters().Where(row => row.GoverningBodyId != null && ids.Contains(row.GoverningBodyId.Value)).Select(row => row.GoverningBodyId.Value).Distinct().ToListAsync(),
        .. await db.EhsLicences.IgnoreQueryFilters().Where(row => row.IssuedById != null && ids.Contains(row.IssuedById.Value)).Select(row => row.IssuedById.Value).Distinct().ToListAsync(),
        .. await db.EhsFindingItems.IgnoreQueryFilters().Where(row => ids.Contains(row.ItemId)).Select(row => row.ItemId).Distinct().ToListAsync(),
    ];

    private static Error NameProblem(string name) => string.IsNullOrWhiteSpace(name) ? Error.Validation("Ehs.ListName", "Enter a name.")
        : name.Trim().Length > LongestName ? Error.Validation("Ehs.ListName", $"Keep the name to {LongestName} characters or fewer.") : null;

    private static void Number(List<EhsListItem> list)
    {
        for (var place = 0; place < list.Count; place++) list[place].Order = place + 1;
    }
}
