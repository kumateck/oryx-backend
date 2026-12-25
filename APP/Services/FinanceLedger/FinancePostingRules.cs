using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>How each kind of fact becomes an entry. A new version is prepared by one person and approved by another.</summary>
public sealed class FinancePostingRules(ApplicationDbContext db)
{
    public async Task<Result<List<FinancePostingRuleDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rules = await db.FinancePostingRules.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy)
            .Where(item => item.CompanyId == companyId).OrderBy(item => item.Type).ThenByDescending(item => item.Version).ToListAsync();
        var switches = await db.FinanceSettingChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.Key == FinanceSecondPerson.PostingRule && item.Status == FinanceDecision.Approved)
            .OrderByDescending(item => item.DecidedAt).Select(item => new { item.DecidedAt, item.Value }).ToListAsync();
        return rules.Select(item => new FinancePostingRuleDto
        {
            OwnMayApprove = switches.FirstOrDefault(change => change.DecidedAt <= item.CreatedAt)?.Value == FinanceSetting.Off,
            Id = item.Id, Type = item.Type, Version = item.Version, FromDate = item.FromDate, Lines = item.Lines, DifferenceRole = item.DifferenceRole, Pack = item.Pack,
            Status = item.Status, CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}",
            DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", DecisionReason = item.DecisionReason,
        }).ToList();
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinancePostingRuleRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinancePostingRule, actor, companyId, async () =>
        {
            if (Wrong(request.Type, request.Lines, request.DifferenceRole) is { } wrong) return Error.Validation("FinanceLedger.RuleLines", wrong);
            if (request.FromDate.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.RuleDate", "Choose the day the rule starts.");
            if (await db.FinancePostingRules.AnyAsync(item => item.CompanyId == companyId && item.Type == request.Type && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.RuleWaiting", "A version of this rule is already waiting for approval. Decide it first.");
            var last = await db.FinancePostingRules.Where(item => item.CompanyId == companyId && item.Type == request.Type).MaxAsync(item => (int?)item.Version) ?? 0;
            var rule = new FinancePostingRule
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Type = request.Type, Version = last + 1, FromDate = request.FromDate, Lines = request.Lines,
                DifferenceRole = request.DifferenceRole, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinancePostingRules.Add(rule);
            await db.SaveChangesAsync();
            return rule.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinancePostingRule : PermissionKeys.CanRejectFinancePostingRule,
            actor, companyId, async () =>
            {
                var reason = request?.Reason?.Trim();
                if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
                var rule = await db.FinancePostingRules.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
                if (rule is null) return Error.NotFound("FinanceLedger.Rule", "The posting rule was not found.");
                if (rule.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This rule is already decided.");
                if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.PostingRule, rule.CreatedById, actor, rule.CreatedAt, "Another person must approve a rule you prepared.") is { } own) return own;
                (rule.Status, rule.DecidedAt, rule.DecidedById, rule.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
                await db.SaveChangesAsync();
                if (decision == FinanceDecision.Approved) await FinanceEvents.TryWaitingNow(db, companyId);
                return rule.Id;
            });

    /// <summary>Why a rule could never write a balanced entry, or null when it can.</summary>
    public static string Wrong(FinanceEventType type, List<FinancePostingRuleLine> lines, FinanceAccountRole? difference)
    {
        if (!FinanceEventTypes.Amounts.TryGetValue(type, out var names)) return "Choose what the rule is for.";
        if (lines is null || lines.Count is < 2 or > 60) return "A rule has from 2 to 60 lines.";
        if (lines.Any(line => !Enum.IsDefined(line.Side) || !Enum.IsDefined(line.Role)) || difference is { } role && !Enum.IsDefined(role)) return "Choose the side and the account use on every line.";
        if (lines.FirstOrDefault(line => !names.Contains(line.Amount)) is { } unknown) return $"\"{unknown.Amount}\" is not an amount of {FinanceEventTypes.Words(type)}.";
        if (!FinanceEventTypes.BetweenCompanies(type) && (int)type is < 30 or > 39 && lines.Any(line => line.Role is FinanceAccountRole.OwedByGroup or FinanceAccountRole.OwedToGroup))
            return "Balances between group companies change only by a dealing both companies agreed.";
        if (difference is not null)
            return lines.Any(line => line.Side == FinanceSide.Debit) && lines.Any(line => line.Side == FinanceSide.Credit) ? null : "A rule needs a debit and a credit line.";
        var uneven = lines.GroupBy(line => line.Amount).FirstOrDefault(group => group.Count(line => line.Side == FinanceSide.Debit) != group.Count(line => line.Side == FinanceSide.Credit));
        return uneven is null ? null : $"The amount \"{FinanceEventTypes.Words(uneven.Key)}\" must be debited as often as it is credited, or the rule must say where a difference goes.";
    }

    /// <summary>The rules of a pack the company has no version of yet. They start with the company's first period and need no approver in a practice company.</summary>
    internal static async Task<List<FinancePostingRule>> Missing(ApplicationDbContext db, Guid companyId, FinancePackDto pack, DateOnly from, Guid actor)
    {
        var known = await db.FinancePostingRules.Where(item => item.CompanyId == companyId).Select(item => item.Type).Distinct().ToListAsync();
        return FromPack(companyId, pack, from, actor).Where(rule => !known.Contains(rule.Type)).ToList();
    }

    /// <summary>
    /// The next version of rules that came from an earlier version of this pack, where the pack changed them. A rule a person
    /// prepared, or one with a version waiting for approval, stays as it is. Entries already posted keep their rule.
    /// </summary>
    internal static async Task<List<FinancePostingRule>> Newer(ApplicationDbContext db, Guid companyId, FinancePackDto pack, DateOnly from, Guid actor)
    {
        var latest = (await db.FinancePostingRules.AsNoTracking().Where(item => item.CompanyId == companyId).ToListAsync()).GroupBy(item => item.Type).ToDictionary(group => group.Key, group => group.ToList());
        var newer = new List<FinancePostingRule>();
        foreach (var rule in FromPack(companyId, pack, from, actor))
        {
            if (!latest.TryGetValue(rule.Type, out var versions) || versions.Any(item => item.Status == FinanceDecision.AwaitingApproval)) continue;
            var used = versions.Where(item => item.Status == FinanceDecision.Approved).MaxBy(item => item.Version);
            if (used?.Pack is not { } source || source == rule.Pack || !source.StartsWith($"{pack.Key}-v") || used.DifferenceRole == rule.DifferenceRole
                && used.Lines.Select(line => (line.Side, line.Role, line.Amount)).SequenceEqual(rule.Lines.Select(line => (line.Side, line.Role, line.Amount)))) continue;
            rule.Version = versions.Max(item => item.Version) + 1;
            newer.Add(rule);
        }
        return newer;
    }

    internal static IEnumerable<FinancePostingRule> FromPack(Guid companyId, FinancePackDto pack, DateOnly from, Guid actor) => pack.Rules.Select(rule => new FinancePostingRule
    {
        Id = Guid.NewGuid(), CompanyId = companyId, Type = rule.Type, Version = 1, FromDate = from, Lines = rule.Lines, DifferenceRole = rule.Difference,
        Pack = $"{pack.Key}-v{pack.Version}", Status = FinanceDecision.Approved, CreatedAt = DateTime.UtcNow, CreatedById = actor, DecidedAt = DateTime.UtcNow,
    });
}
