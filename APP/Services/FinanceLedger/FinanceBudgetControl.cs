using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>One line of a request or an order that will cost money.</summary>
public sealed class FinanceBudgetAsk
{
    /// <summary>Names the source line for good, such as "order:{id}:line:{id}".</summary>
    public string SourceKey { get; init; }
    /// <summary>The cost account. Empty when the source does not know it; the answer is then "cannot check".</summary>
    public Guid? AccountId { get; init; }
    /// <summary>Name the cost centre, or only the department and ORYX finds its cost centre.</summary>
    public Guid? CostCentreId { get; init; }
    public Guid? DepartmentId { get; init; }
    public Guid? CurrencyId { get; init; }
    /// <summary>Empty when there is no price yet; the answer is then "cannot check".</summary>
    public decimal? Amount { get; init; }
    /// <summary>When the money is expected to be spent.</summary>
    public DateOnly Date { get; init; }
    public string Reference { get; init; }
    public string Description { get; init; }
}

/// <summary>Part or all of what was held for an earlier source, such as the request an order comes from.</summary>
public sealed record FinanceBudgetRelease(string SourceKey, decimal? CurrencyAmount = null);

public sealed class FinanceBudgetStep
{
    /// <summary>Names this action for good, such as "order:{id}:submitted:2". Sent twice, it counts once.</summary>
    public string StepKey { get; init; }
    public FinanceCommitmentStage Stage { get; init; }
    public List<FinanceBudgetAsk> Lines { get; init; } = [];
    /// <summary>Released first, so money is never counted twice when a request becomes an order.</summary>
    public List<FinanceBudgetRelease> Replaces { get; init; } = [];
    /// <summary>Why the person goes on although it is over budget. Without it, a warning holds nothing.</summary>
    public string Reason { get; init; }
    public Guid RequestedById { get; init; }
    /// <summary>The person who let it go over a stop. Never the requester, and never empty for an automatic approval.</summary>
    public Guid? ApprovedOverById { get; init; }
}

public sealed class FinanceBudgetAnswer
{
    /// <summary>The worst answer of all lines.</summary>
    public FinanceBudgetOutcome Outcome { get; set; }
    /// <summary>The money is held. False after a stop, or a warning without a reason: ask the person, then send the step again.</summary>
    public bool Held { get; set; }
    public List<FinanceBudgetLineAnswer> Lines { get; } = [];
}

public sealed class FinanceBudgetLineAnswer
{
    public string SourceKey { get; init; }
    public FinanceBudgetOutcome Outcome { get; set; }
    /// <summary>The answer in words for the person.</summary>
    public string Message { get; set; }
    /// <summary>The first and last day of the months that were compared.</summary>
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public decimal Budget { get; set; }
    public decimal Spent { get; set; }
    public decimal Ordered { get; set; }
    public decimal Requested { get; set; }
    /// <summary>What was free before this line: budget less spent, ordered and requested.</summary>
    public decimal Available { get; set; }
    /// <summary>This line in the ledger currency.</summary>
    public decimal Amount { get; set; }
    public decimal Over { get; set; }
    /// <summary>What was free in the whole year before this line.</summary>
    public decimal AvailableYear { get; set; }
}

/// <summary>
/// The budget check other parts of ORYX can call, and the money it holds for requests and orders. No screen of daily work
/// calls it yet. It never throws for a missing setup: it answers "cannot check". See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceBudgetControl(ApplicationDbContext db, FinanceLedgerService ledger, IOptions<FinanceLedgerOptions> options)
{
    /// <summary>Answers without holding anything.</summary>
    public Task<Result<FinanceBudgetAnswer>> Check(Guid companyId, FinanceBudgetStep step) => Run(companyId, step, hold: false);

    /// <summary>
    /// Checks and holds in one go, so two people cannot use the same money. Inside a transaction of the caller it is saved or
    /// lost with the caller's work, together with whatever else is waiting to be saved in the same context.
    /// </summary>
    public Task<Result<FinanceBudgetAnswer>> Hold(Guid companyId, FinanceBudgetStep step) => Run(companyId, step, hold: true);

    /// <summary>
    /// Gives money back: the source was rejected, cancelled or closed, or its cost went to the ledger. Without an amount it is
    /// all that is open. More than is open releases only what is open.
    /// </summary>
    public async Task<Result<bool>> Release(Guid companyId, string stepKey, List<FinanceBudgetRelease> releases, Guid actor)
    {
        if (!options.Value.Enabled) return false;
        if (!Key(stepKey) || releases.Any(item => !Key(item.SourceKey) || item.CurrencyAmount <= 0)) return NoKey;
        return await InLock<bool>(companyId, async () =>
        {
            if (!await db.FinanceCompanies.AnyAsync(item => item.Id == companyId)) return FinanceLedgerWork.NoCompany;
            if (await db.FinanceCommitments.AnyAsync(item => item.CompanyId == companyId && item.StepKey == stepKey)) return false;
            var rows = await Released(companyId, stepKey, releases, actor);
            if (rows.Count == 0) return false;
            db.FinanceCommitments.AddRange(rows);
            await db.SaveChangesAsync();
            return true;
        });
    }

    private static readonly Error NoKey = Error.Validation("FinanceLedger.BudgetStep", "A budget step needs keys within 200 characters, and amounts above zero.");
    private static bool Key(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;

    private async Task<Result<FinanceBudgetAnswer>> Run(Guid companyId, FinanceBudgetStep step, bool hold)
    {
        if (!options.Value.Enabled) return new FinanceBudgetAnswer();
        if (!Key(step.StepKey) || step.Lines.Count is 0 or > 500 || step.Lines.Any(line => !Key(line.SourceKey) || line.Amount < 0 || line.Amount > 1_000_000_000_000_000m || line.Reference?.Length > 100 || line.Description?.Length > 500)
            || step.Lines.DistinctBy(line => line.SourceKey).Count() != step.Lines.Count || step.Replaces.Any(item => !Key(item.SourceKey) || item.CurrencyAmount <= 0)) return NoKey;
        var reason = string.IsNullOrWhiteSpace(step.Reason) ? null : step.Reason.Trim();
        if (FinanceLedgerService.ReasonRefused(false, reason) is { } refused) return refused;
        return await InLock<FinanceBudgetAnswer>(companyId, async () =>
        {
            var company = await db.FinanceCompanies.AsNoTracking().FirstOrDefaultAsync(item => item.Id == companyId);
            if (company is null) return FinanceLedgerWork.NoCompany;
            var answer = new FinanceBudgetAnswer();
            var before = await db.FinanceCommitments.AsNoTracking().Where(item => item.CompanyId == companyId && item.StepKey == step.StepKey && !item.IsRelease).OrderBy(item => item.Order).ToListAsync();
            if (hold && before.Count > 0)
            {
                answer.Lines.AddRange(before.Select(item => new FinanceBudgetLineAnswer { SourceKey = item.SourceKey, Outcome = item.Outcome, Message = item.Message, Amount = item.Amount }));
                (answer.Held, answer.Outcome) = (true, answer.Lines.Max(line => line.Outcome));
                return answer;
            }
            var rows = await Released(companyId, step.StepKey, step.Replaces, step.RequestedById);
            var years = await FinanceBudgetYears.Of(db, companyId);
            var plans = new Dictionary<int, Plan>();
            foreach (var ask in step.Lines)
            {
                var line = new FinanceBudgetLineAnswer { SourceKey = ask.SourceKey };
                var row = await Judge(company, years, plans, rows, ask, step.Stage, line);
                (row.StepKey, row.Order, row.CreatedById, row.Outcome, row.Message, row.Reason) = (step.StepKey, rows.Count + 1, step.RequestedById, line.Outcome, line.Message, reason);
                rows.Add(row); answer.Lines.Add(line);
            }
            answer.Outcome = answer.Lines.Max(line => line.Outcome);
            if (!hold) return answer;
            if (answer.Outcome == FinanceBudgetOutcome.Stopped)
            {
                if (step.ApprovedOverById is not { } approver || !await MayLetOver(companyId, approver, step.RequestedById)) return answer;
                foreach (var row in rows.Where(row => row.Outcome == FinanceBudgetOutcome.Stopped)) row.ApprovedOverById = approver;
            }
            if (answer.Outcome >= FinanceBudgetOutcome.Warning && reason is null) return answer;
            db.FinanceCommitments.AddRange(rows);
            await db.SaveChangesAsync();
            answer.Held = true;
            return answer;
        });
    }

    /// <summary>A budget with what is used of it, read once for all lines of a step.</summary>
    private sealed class Plan
    {
        public DateOnly Start;
        public Dictionary<(Guid Account, Guid? Centre), List<decimal>> Budget;
        public Dictionary<(Guid Account, Guid? Centre), decimal[]> Actuals;
        public List<FinanceCommitment> Held;
        public List<FinanceBudgetRule> Rules;
    }

    private async Task<FinanceCommitment> Judge(FinanceCompany company, FinanceBudgetYears years, Dictionary<int, Plan> plans, List<FinanceCommitment> rows, FinanceBudgetAsk ask, FinanceCommitmentStage stage, FinanceBudgetLineAnswer line)
    {
        FinanceCommitment Row(Guid? account = null, Guid? centre = null) => new()
        {
            Id = Guid.NewGuid(), CompanyId = company.Id, SourceKey = ask.SourceKey, Stage = stage, AccountId = account, CostCentreId = centre, Date = ask.Date, Amount = line.Amount, CurrencyId = ask.CurrencyId,
            CurrencyAmount = ask.Amount ?? 0, Reference = ask.Reference, Description = ask.Description, CreatedAt = DateTime.UtcNow,
        };
        void Cannot(string why) => (line.Outcome, line.Message) = (FinanceBudgetOutcome.CannotCheck, "Cannot check: " + why);

        var account = ask.AccountId is null ? null : await db.FinanceAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == ask.AccountId && item.CompanyId == company.Id);
        var centre = ask.CostCentreId is { } named ? await db.FinanceCostCentres.Where(item => item.Id == named && item.CompanyId == company.Id).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() : await FinanceCostCentres.OfDepartment(db, company.Id, ask.DepartmentId);
        if (account is null || account.Type != FinanceAccountType.Expense) { Cannot("no cost account is known."); return Row(); }
        if (ask.Amount is not { } amount || ask.CurrencyId is not { } currency) { Cannot("there is no price yet."); return Row(account.Id, centre); }
        var rate = await ledger.RateOn(company, currency, ask.Date > DateOnly.FromDateTime(DateTime.UtcNow) ? DateOnly.FromDateTime(DateTime.UtcNow) : ask.Date);
        if (rate.IsFailure) { Cannot(rate.Errors[0].Description); return Row(account.Id, centre); }
        line.Amount = FinanceLedgerService.InLedger(amount, currency, rate.Value.Rate, company.LedgerDecimals);
        if (years.Month(ask.Date) is not { } when) { Cannot("the date is before the books begin."); return Row(account.Id, centre); }
        if (!plans.TryGetValue(when.Year, out var plan))
        {
            var budget = await FinanceBudgets.Current(db, company.Id, when.Year);
            var start = years.Start(when.Year);
            plans[when.Year] = plan = new()
            {
                Start = start, Actuals = await FinanceBudgetFigures.Actuals(db, company.Id, start),
                Budget = budget is null ? null : (await db.FinanceBudgetLines.AsNoTracking().Where(item => item.BudgetId == budget.Id).ToListAsync()).ToDictionary(item => (item.AccountId, item.CostCentreId), item => item.Months),
                Held = await db.FinanceCommitments.AsNoTracking().Where(item => item.CompanyId == company.Id && item.AccountId != null && item.Date >= start && item.Date < start.AddYears(1))
                    .GroupBy(item => new { item.AccountId, item.CostCentreId, item.Stage, item.Date }).Select(group => new FinanceCommitment { AccountId = group.Key.AccountId, CostCentreId = group.Key.CostCentreId, Stage = group.Key.Stage, Date = group.Key.Date, Amount = group.Sum(item => item.Amount) }).ToListAsync(),
                Rules = await db.FinanceBudgetRules.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Status == FinanceDecision.Approved).ToListAsync(),
            };
        }
        var rule = RuleOn(plan.Rules, account.Id, ask.Date);
        if (rule.Action == FinanceBudgetAction.Nothing) { line.Message = "Budgets are not checked for this account."; return Row(account.Id, centre); }
        if (plan.Budget is null) { Cannot($"no budget is approved for {when.Year}."); return Row(account.Id, centre); }

        // A line for this cost centre counts first. A budget for the whole company counts only when no cost centre has its own.
        var places = plan.Budget.Keys.Where(key => key.Account == account.Id).ToList();
        var whole = places.Count == 1 && places[0].Centre is null;
        if (places.Count == 0) { Cannot("the budget has no line for this account."); return Row(account.Id, centre); }
        if (!whole && centre is null) { Cannot("this account is budgeted by cost centre, and none is known."); return Row(account.Id); }
        if (!whole && !places.Contains((account.Id, centre))) { Cannot("the budget has no line for this cost centre."); return Row(account.Id, centre); }

        var (from, to) = Range(rule.Basis, when.Month);
        bool Counts((Guid Account, Guid? Centre) key) => key.Account == account.Id && (whole || key.Centre == centre);
        decimal Months(IReadOnlyList<decimal> months, int first, int last) => months.Skip(first - 1).Take(last - first + 1).Sum();
        decimal Held(FinanceCommitmentStage of, int first, int last) => plan.Held.Concat(rows.Where(row => row.AccountId is not null)).Where(row => row.Stage == of && Counts((row.AccountId!.Value, row.CostCentreId))
            && years.Month(row.Date) is { } month && month.Year == when.Year && month.Month >= first && month.Month <= last).Sum(row => row.Amount);
        var planned = plan.Budget[whole ? places[0] : (account.Id, centre)];
        decimal Free(int first, int last) => Months(planned, first, last) - plan.Actuals.Where(item => Counts(item.Key)).Sum(item => Months(item.Value, first, last)) - Held(FinanceCommitmentStage.Ordered, first, last) - Held(FinanceCommitmentStage.Requested, first, last);

        (line.From, line.To) = (plan.Start.AddMonths(from - 1), plan.Start.AddMonths(to).AddDays(-1));
        (line.Budget, line.Spent) = (Months(planned, from, to), plan.Actuals.Where(item => Counts(item.Key)).Sum(item => Months(item.Value, from, to)));
        (line.Ordered, line.Requested) = (Held(FinanceCommitmentStage.Ordered, from, to), Held(FinanceCommitmentStage.Requested, from, to));
        (line.Available, line.AvailableYear) = (Free(from, to), Free(1, 12));
        line.Over = Math.Max(0, line.Amount - line.Available);
        var accepted = line.Over <= Math.Max(0, line.Budget) * rule.TolerancePercent / 100;
        line.Outcome = line.Over == 0 ? FinanceBudgetOutcome.Within : rule.Action == FinanceBudgetAction.Stop
            ? accepted ? FinanceBudgetOutcome.Warning : FinanceBudgetOutcome.Stopped : accepted ? FinanceBudgetOutcome.Within : FinanceBudgetOutcome.Warning;
        line.Message = line.Over == 0 ? $"Within budget to {line.To:d MMMM yyyy}." : $"{line.Over:#,##0.00} over the budget to {line.To:d MMMM yyyy}. The whole year has {line.AvailableYear:#,##0.00} free.";
        return Row(account.Id, centre);
    }

    /// <summary>The approved rule for an account on a day. Without any, going over gives a warning on the figures of the year so far.</summary>
    internal static FinanceBudgetRule RuleOn(IEnumerable<FinanceBudgetRule> rules, Guid accountId, DateOnly date) =>
        rules.Where(item => item.FromDate <= date && (item.AccountId is null || item.AccountId == accountId))
            .OrderByDescending(item => item.AccountId is not null).ThenByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt).FirstOrDefault() ?? new() { Action = FinanceBudgetAction.Warn };

    private static (int From, int To) Range(FinanceBudgetBasis basis, int month) => basis switch
    {
        FinanceBudgetBasis.Month => (month, month),
        FinanceBudgetBasis.Quarter => ((month - 1) / 3 * 3 + 1, (month - 1) / 3 * 3 + 3),
        FinanceBudgetBasis.FullYear => (1, 12),
        _ => (1, month),
    };

    /// <summary>The rows that give back what is open of each source. The last part takes the rest, to the last cent.</summary>
    private async Task<List<FinanceCommitment>> Released(Guid companyId, string stepKey, List<FinanceBudgetRelease> releases, Guid actor)
    {
        var rows = new List<FinanceCommitment>();
        var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
        foreach (var release in releases)
        {
            var held = await db.FinanceCommitments.AsNoTracking().Where(item => item.CompanyId == companyId && item.SourceKey == release.SourceKey).OrderBy(item => item.CreatedAt).ThenBy(item => item.Order).ToListAsync();
            var left = release.CurrencyAmount;
            foreach (var open in held.Concat(rows.Where(row => row.SourceKey == release.SourceKey)).GroupBy(item => (item.Stage, item.AccountId, item.CostCentreId, item.Date, item.CurrencyId)).ToList())
            {
                var (first, currency, amount) = (open.First(), open.Sum(item => item.CurrencyAmount), open.Sum(item => item.Amount));
                if (left == 0 || currency <= 0 && (open.Any(item => item.IsRelease) || first.CurrencyAmount > 0)) continue;
                var take = Math.Min(left ?? currency, currency);
                if (left is not null) left -= take;
                rows.Add(new()
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, SourceKey = release.SourceKey, StepKey = stepKey, Order = rows.Count + 1, IsRelease = true, Stage = first.Stage, AccountId = first.AccountId,
                    CostCentreId = first.CostCentreId, Date = first.Date, CurrencyId = first.CurrencyId, CurrencyAmount = -take, Amount = take == currency ? -amount : -Math.Round(amount * take / currency, decimals, MidpointRounding.AwayFromZero),
                    Reference = first.Reference, Description = first.Description, CreatedAt = DateTime.UtcNow, CreatedById = actor,
                });
            }
        }
        return rows;
    }

    private async Task<bool> MayLetOver(Guid companyId, Guid approver, Guid requester) => approver != requester && await FinanceLedgerWork.IsMember(db, companyId, approver)
        && (await CurrentPermissionSet.Load(db, approver)).Contains(PermissionKeys.CanApproveFinanceOverBudget);

    /// <summary>One at a time for each company, in the caller's transaction when there is one.</summary>
    private async Task<Result<T>> InLock<T>(Guid companyId, Func<Task<Result<T>>> work)
    {
        if (db.Database.CurrentTransaction is null) return await FinanceLedgerWork.Locked(db, companyId, work);
        var name = $"finance-ledger:{companyId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))");
        return await work();
    }

    public async Task<Result<List<FinanceBudgetRuleDto>>> Rules(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceBudgetRules.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.FromDate).ThenByDescending(item => item.CreatedAt).Select(item => new FinanceBudgetRuleDto
        {
            Id = item.Id, AccountId = item.AccountId, Account = item.Account == null ? null : item.Account.Number + " " + item.Account.Name, FromDate = item.FromDate, Action = item.Action, Basis = item.Basis,
            TolerancePercent = item.TolerancePercent, Reason = item.Reason, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            OwnMayApprove = db.FinanceSettingChanges.Where(change => change.CompanyId == companyId && change.Key == FinanceBudgetSettings.Rule && change.Status == FinanceDecision.Approved && change.DecidedAt <= item.CreatedAt)
                .OrderByDescending(change => change.DecidedAt).Select(change => change.Value).FirstOrDefault() == FinanceSetting.Off,
            DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
        }).ToListAsync();
    }

    /// <summary>Asks for a rule from a day. It counts once another person approves it; earlier rules keep counting for earlier days.</summary>
    public Task<Result<Guid>> SetRule(Guid companyId, SetFinanceBudgetRuleRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceBudgetRules, actor, companyId, async () =>
        {
            if (!Enum.IsDefined(request.Action) || !Enum.IsDefined(request.Basis)) return Error.Validation("FinanceLedger.BudgetRule", "Choose what happens and which months are compared.");
            if (request.TolerancePercent is < 0 or > 100 || decimal.Round(request.TolerancePercent, 2) != request.TolerancePercent) return Error.Validation("FinanceLedger.BudgetRule", "Enter a tolerance from 0 to 100 percent.");
            if (request.FromDate.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.BudgetRule", "Choose the day the rule starts.");
            if (request.AccountId is { } account && !await db.FinanceAccounts.AnyAsync(item => item.Id == account && item.CompanyId == companyId && item.Type == FinanceAccountType.Expense))
                return Error.Validation("FinanceLedger.Account", "Choose a cost account of this company.");
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (await db.FinanceBudgetRules.AnyAsync(item => item.CompanyId == companyId && item.AccountId == request.AccountId && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.BudgetRuleWaits", "A rule for the same accounts already waits. Decide it first.");
            var rule = new FinanceBudgetRule
            {
                Id = Guid.NewGuid(), CompanyId = companyId, AccountId = request.AccountId, FromDate = request.FromDate, Action = request.Action, Basis = request.Basis, TolerancePercent = request.TolerancePercent, Reason = reason,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceBudgetRules.Add(rule);
            await db.SaveChangesAsync();
            return rule.Id;
        });

    public Task<Result<Guid>> DecideRule(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceBudgetRules : PermissionKeys.CanRejectFinanceBudgetRules, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var rule = await db.FinanceBudgetRules.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (rule is null) return Error.NotFound("FinanceLedger.BudgetRule", "The rule was not found.");
            if (rule.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This rule is already decided.");
            if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceBudgetSettings.Rule, rule.CreatedById, actor, rule.CreatedAt, "Another person must approve a rule you asked for.") is { } own) return own;
            (rule.Status, rule.DecidedAt, rule.DecidedById, rule.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return rule.Id;
        });

    /// <summary>What is still held, and what could not be checked with the reason.</summary>
    public async Task<Result<Paginateable<List<FinanceCommitmentDto>>>> Commitments(Guid companyId, FinanceBudgetOutcome? outcome, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var open = db.FinanceCommitments.AsNoTracking().Where(item => item.CompanyId == companyId)
            .GroupBy(item => new { item.SourceKey, item.Stage, item.AccountId, item.CostCentreId, item.Date })
            .Select(group => new
            {
                group.Key.SourceKey, group.Key.Stage, group.Key.AccountId, group.Key.CostCentreId, group.Key.Date, Open = group.Sum(item => item.Amount), Outcome = group.Max(item => (int)item.Outcome),
                Released = group.Sum(item => item.IsRelease ? 1 : 0), Reference = group.Max(item => item.Reference), Description = group.Max(item => item.Description), Message = group.Max(item => item.Message), Reason = group.Max(item => item.Reason),
            })
            .Where(item => (item.Open != 0 || item.Outcome == (int)FinanceBudgetOutcome.CannotCheck && item.Released == 0) && (outcome == null || item.Outcome == (int)outcome));
        var found = await FinanceLedgerPages.Of(open.OrderByDescending(item => item.Date).ThenBy(item => item.SourceKey).ThenBy(item => item.Stage), page, pageSize);
        var accounts = found.Data.Select(item => item.AccountId).OfType<Guid>().Distinct().ToList(); var centres = found.Data.Select(item => item.CostCentreId).OfType<Guid>().Distinct().ToList();
        var accountNames = await db.FinanceAccounts.Where(item => accounts.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Number + " " + item.Name);
        var centreNames = await db.FinanceCostCentres.Where(item => centres.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Code + " " + item.Name);
        return new Paginateable<List<FinanceCommitmentDto>>
        {
            PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
            Data = found.Data.Select(item => new FinanceCommitmentDto
            {
                SourceKey = item.SourceKey, Reference = item.Reference, Description = item.Description, Stage = item.Stage, Date = item.Date, Open = item.Open, Outcome = (FinanceBudgetOutcome)item.Outcome, Message = item.Message, Reason = item.Reason,
                Account = item.AccountId is { } account ? accountNames[account] : null, CostCentre = item.CostCentreId is { } centre ? centreNames[centre] : null,
            }).ToList(),
        };
    }
}
