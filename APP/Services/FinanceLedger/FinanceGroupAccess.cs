using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Who may do what in a group. Belonging to a group shows combined figures and nothing of a company; belonging to a company
/// shows that company and nothing of the group.
/// </summary>
internal static class FinanceGroupAccess
{
    public static readonly Error NoGroup = Error.NotFound("FinanceLedger.Group", "The group was not found, or you have no access to it.");
    public static readonly Error NotInGroup = Error.Conflict("FinanceLedger.NotInGroup", "This company does not belong to a group yet.");
    public static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "This record changed while you were working. Refresh and try again.");
    public const string Hidden = "A company you cannot open";

    /// <summary>The uses whose accounts hold balances with companies of the group.</summary>
    public static bool Holds(FinanceAccountRole? role) => role is FinanceAccountRole.GroupInvestments or FinanceAccountRole.OwedByGroup or FinanceAccountRole.OwedToGroup;

    public static Task<bool> IsMember(ApplicationDbContext db, Guid groupId, Guid actor) => db.FinanceGroupMembers.AnyAsync(item => item.GroupId == groupId && item.UserId == actor);

    /// <summary>The companies whose books this person may open.</summary>
    public static async Task<HashSet<Guid>> Companies(ApplicationDbContext db, Guid actor) =>
        (await db.FinanceCompanyMembers.AsNoTracking().Where(item => item.UserId == actor).Select(item => item.CompanyId).ToListAsync()).ToHashSet();

    /// <summary>One change to a group at a time, after reloading the person's rights.</summary>
    public static Task<Result<T>> Write<T>(ApplicationDbContext db, string key, Guid actor, Guid groupId, Func<Task<Result<T>>> action) =>
        FinanceLedgerWork.Locked<T>(db, groupId, async () =>
        {
            if (!(await CurrentPermissionSet.Load(db, actor)).Contains(key)) return Error.Forbidden("FinanceLedger.Permission", $"You need {key} for this action.");
            return await IsMember(db, groupId, actor) ? await action() : NoGroup;
        });

    /// <summary>A change a company makes in its group. It holds the group's lock, because a dealing always concerns two companies.</summary>
    public static async Task<Result<T>> WriteForCompany<T>(ApplicationDbContext db, string key, Guid actor, Guid companyId, Func<Guid, Task<Result<T>>> action)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (await GroupOf(db, companyId) is not { } groupId) return NotInGroup;
        return await FinanceLedgerWork.Locked<T>(db, groupId, async () =>
        {
            if (!(await CurrentPermissionSet.Load(db, actor)).Contains(key)) return Error.Forbidden("FinanceLedger.Permission", $"You need {key} for this action.");
            return await FinanceLedgerWork.IsMember(db, companyId, actor) ? await action(groupId) : FinanceLedgerWork.NoCompany;
        });
    }

    public static Task<Guid?> GroupOf(ApplicationDbContext db, Guid companyId) =>
        db.FinanceGroupCompanies.Where(item => item.CompanyId == companyId).Select(item => (Guid?)item.GroupId).FirstOrDefaultAsync();

    /// <summary>Takes the locks of companies in one fixed order, after the group's, so two dealings cannot wait for each other.</summary>
    public static async Task Lock(ApplicationDbContext db, params Guid[] companies)
    {
        if (!db.Database.IsRelational()) return;
        foreach (var id in companies.Distinct().Order())
        {
            var name = $"finance-ledger:{id}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))");
        }
    }

    public static FinanceOptionDto Option(DOMAIN.Entities.Currencies.Currency currency) => new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol };

    public static string Name(DOMAIN.Entities.Users.User person) => person is null ? null : $"{person.FirstName} {person.LastName}";

    /// <summary>The share in force on a day, in percent. Zero when the company is not in the group on that day.</summary>
    public static decimal ShareOn(IEnumerable<FinanceOwnershipChange> changes, DateOnly day) =>
        changes.Where(item => item.Status == FinanceDecision.Approved && item.Date <= day).MaxBy(item => item.Date)?.Share ?? 0;
}
