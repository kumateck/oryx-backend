using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What this area shares: who asked, who decided, and what a person may still decide.</summary>
internal static class FinanceCreditWork
{
    public static void Add(IServiceCollection services) => services.AddScoped<IFinanceSettingSource, FinanceCreditSecondPerson>()
        .AddScoped<FinanceCreditSetup>().AddScoped<FinanceCredit>().AddScoped<FinanceCreditChecks>().AddScoped<FinanceCollections>().AddScoped<FinanceDisputes>().AddScoped<FinanceLosses>().AddSingleton<IDeliveryCredit, FinanceDeliveryCredit>();

    public const string Release = "approval.credit-release";
    public static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
    public static readonly Error NoCustomer = Error.NotFound("FinanceLedger.Party", "The customer was not found.");
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public static T Signed<T>(this T dto, FinanceCreditRequest item) where T : FinanceCreditRequestDto
    {
        (dto.Id, dto.Status, dto.CreatedById, dto.CreatedBy, dto.CreatedAt) = (item.Id, item.Status, item.CreatedById, Name(item.CreatedBy), item.CreatedAt);
        (dto.DecidedBy, dto.DecidedAt, dto.DecisionReason) = (Name(item.DecidedBy), item.DecidedAt, item.DecisionReason);
        return dto;
    }

    public static string Name(DOMAIN.Entities.Users.User user) => user is null ? null : $"{user.FirstName} {user.LastName}";
    public static FinanceOptionDto Option(DOMAIN.Entities.Currencies.Currency currency) => currency is null ? null : new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol };
    public static string Money(decimal amount) => amount.ToString("#,##0.00");

    public static Paginateable<List<TOut>> Page<TIn, TOut>(Paginateable<List<TIn>> rows, Func<TIn, TOut> shown) => new()
    {
        Data = rows.Data.Select(shown).ToList(), PageIndex = rows.PageIndex, PageCount = rows.PageCount, TotalRecordCount = rows.TotalRecordCount, NumberOfPagesToShow = rows.NumberOfPagesToShow, StartPageIndex = rows.StartPageIndex, StopPageIndex = rows.StopPageIndex,
    };

    public static T Asked<T>(T item, Guid companyId, Guid actor) where T : FinanceCreditRequest
    {
        (item.Id, item.CompanyId, item.CreatedAt, item.CreatedById) = (Guid.NewGuid(), companyId, DateTime.UtcNow, actor);
        return item;
    }

    public static void Decided(FinanceCreditRequest item, FinanceDecision decision, string reason, Guid actor) =>
        (item.Status, item.DecidedAt, item.DecidedById, item.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);

    public static Error Text(string value, int most, string code, string message) =>
        string.IsNullOrEmpty(value) ? Error.Validation(code, message) : value.Length > most ? Error.Validation(code, $"Keep the text within {most:#,##0} characters.") : null;

    public static Error Amount(decimal amount, bool zeroToo = false) => amount < 0 || amount == 0 && !zeroToo || amount > 1_000_000_000_000m || decimal.Round(amount, 2) != amount
        ? Error.Validation("FinanceLedger.Amount", $"Enter an amount {(zeroToo ? "of zero or more" : "above zero")}, with at most 2 decimals.") : null;
}

public sealed class FinanceCreditSecondPerson : IFinanceSettingSource
{
    public IEnumerable<FinanceSetting> All()
    {
        yield return FinanceSecondPersonSettings.Of(FinanceCreditWork.Release, "Letting goods leave for a customer on hold");
    }
}

/// <summary>What a company chooses about credit: when a customer is on hold, how much it expects to lose by age, and its reminder texts.</summary>
public sealed class FinanceCreditSetup(ApplicationDbContext db)
{
    private static readonly FinanceCreditRule Default = new();

    /// <summary>The rule that counts for a company on a day, or the defaults: nothing is checked.</summary>
    internal static async Task<FinanceCreditRule> Rule(ApplicationDbContext db, Guid companyId, DateOnly day) =>
        await db.FinanceCreditRules.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.FromDate <= day)
            .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt).FirstOrDefaultAsync() ?? Default;

    internal static Task<FinanceLossRates> Rates(ApplicationDbContext db, Guid companyId, DateOnly day) =>
        db.FinanceLossRates.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.FromDate <= day)
            .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt).FirstOrDefaultAsync();

    // ---- Holds ----

    public async Task<Result<FinanceCreditRulesDto>> Rules(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return new FinanceCreditRulesDto
        {
            Now = Shown(await Rule(db, companyId, FinanceCreditWork.Today)),
            History = (await db.FinanceCreditRules.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId)
                .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(100).ToListAsync()).Select(Shown).ToList(),
        };
    }

    private static FinanceCreditRuleDto Shown(FinanceCreditRule item) => new FinanceCreditRuleDto
    {
        FromDate = item.FromDate, Action = item.Action, LateDays = item.LateDays, CountDelivered = item.CountDelivered, CountOrders = item.CountOrders, NeedsLimit = item.NeedsLimit,
        DisputedOutOfHolds = item.DisputedOutOfHolds, DisputedOutOfReminders = item.DisputedOutOfReminders, Reason = item.Reason,
    }.Signed(item);

    public Task<Result<Guid>> AskRule(Guid companyId, AskFinanceCreditRuleRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceCreditRule, actor, companyId, async () =>
        {
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (!Enum.IsDefined(request.Action)) return Error.Validation("FinanceLedger.CreditAction", "Choose what happens when goods leave.");
            if (request.LateDays is < 0 or > 365) return Error.Validation("FinanceLedger.LateDays", "Enter days late from 0 to 365.");
            if (request.FromDate < FinanceCreditWork.Today) return Error.Validation("FinanceLedger.FromDate", "Choose today or a later day.");
            if (await db.FinanceCreditRules.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval)) return Waits;
            if (request.Action != FinanceDeliveryAction.Off && await Elsewhere(companyId) is { } other) return other;
            var made = FinanceCreditWork.Asked(new FinanceCreditRule
            {
                FromDate = request.FromDate, Action = request.Action, LateDays = request.LateDays, CountDelivered = request.CountDelivered, CountOrders = request.CountOrders, NeedsLimit = request.NeedsLimit,
                DisputedOutOfHolds = request.DisputedOutOfHolds, DisputedOutOfReminders = request.DisputedOutOfReminders, Reason = reason,
            }, companyId, actor);
            db.FinanceCreditRules.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> DecideRule(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceCreditRule : PermissionKeys.CanRejectFinanceCreditRule, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            var item = await db.FinanceCreditRules.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.CreditRule", "The rule was not found.");
            if (FinancePaymentSetup.Undecidable(item.Status, item.CreatedById, decision, reason, actor) is { } refused) return refused;
            if (decision == FinanceDecision.Approved && item.Action != FinanceDeliveryAction.Off && await Elsewhere(companyId) is { } other) return other;
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    /// <summary>Deliveries name no company, so only one company can check them.</summary>
    private async Task<Error> Elsewhere(Guid companyId)
    {
        var last = (await db.FinanceCreditRules.AsNoTracking().Where(item => item.CompanyId != companyId && item.Status == FinanceDecision.Approved)
            .Select(item => new { item.CompanyId, item.Company.LegalName, item.FromDate, item.DecidedAt, item.Action }).ToListAsync())
            .GroupBy(item => item.CompanyId).Select(group => group.OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt).First());
        return last.Any(item => item.Action != FinanceDeliveryAction.Off)
            ? Error.Conflict("FinanceLedger.CreditElsewhere", "Another company already checks deliveries. A delivery does not say which company it belongs to, so only one company can check them.") : null;
    }

    private static readonly Error Waits = Error.Conflict("FinanceLedger.ChangeWaits", "Another change already waits for approval. Decide it first.");

    // ---- Loss rates ----

    public async Task<Result<List<FinanceLossRatesDto>>> LossRates(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var now = (await Rates(db, companyId, FinanceCreditWork.Today))?.Id;
        return (await db.FinanceLossRates.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId)
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(100).ToListAsync()).Select(item => Shown(item, now)).ToList();
    }

    internal static FinanceLossRatesDto Shown(FinanceLossRates item, Guid? now) => new FinanceLossRatesDto
    {
        FromDate = item.FromDate, NotDue = item.NotDue, Days1To30 = item.Days1To30, Days31To60 = item.Days31To60, Days61To90 = item.Days61To90, Over90 = item.Over90, Basis = item.Basis, InUse = item.Id == now,
    }.Signed(item);

    public Task<Result<Guid>> AskRates(Guid companyId, AskFinanceLossRatesRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceLossRates, actor, companyId, async () =>
        {
            var basis = request.Basis?.Trim();
            if (FinanceCreditWork.Text(basis, 1000, "FinanceLedger.LossBasis", "Say what the rates are based on, such as past losses and what is expected ahead.") is { } refused) return refused;
            decimal[] rates = [request.NotDue, request.Days1To30, request.Days31To60, request.Days61To90, request.Over90];
            if (rates.Any(rate => rate is < 0 or > 100 || decimal.Round(rate, 4) != rate)) return Error.Validation("FinanceLedger.LossRate", "Enter each rate as a percent from 0 to 100, with at most 4 decimals.");
            if (rates.Zip(rates.Skip(1)).Any(pair => pair.First > pair.Second)) return Error.Validation("FinanceLedger.LossRate", "An older amount cannot have a lower rate than a newer one.");
            if (request.FromDate.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.FromDate", "Choose the first day of these rates.");
            if (await db.FinanceLossRates.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval)) return Waits;
            var made = FinanceCreditWork.Asked(new FinanceLossRates
            {
                FromDate = request.FromDate, NotDue = request.NotDue, Days1To30 = request.Days1To30, Days31To60 = request.Days31To60, Days61To90 = request.Days61To90, Over90 = request.Over90, Basis = basis,
            }, companyId, actor);
            db.FinanceLossRates.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> DecideRates(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceLossRates : PermissionKeys.CanRejectFinanceLossRates, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            var item = await db.FinanceLossRates.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.LossRates", "The rates were not found.");
            if (FinancePaymentSetup.Undecidable(item.Status, item.CreatedById, decision, reason, actor) is { } refused) return refused;
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    // ---- Reminder levels ----

    /// <summary>What a text may name. The preparation of a reminder fills them in.</summary>
    internal static readonly string[] Marks = ["{customer}", "{company}", "{date}", "{invoices}", "{total}"];

    public async Task<Result<List<FinanceReminderLevelDto>>> Levels(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceReminderLevels.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Level).Select(item => new FinanceReminderLevelDto
        {
            Id = item.Id, Level = item.Level, Name = item.Name, DaysLate = item.DaysLate, Subject = item.Subject, Body = item.Body, InUse = item.InUse, Version = item.Version,
            UpdatedBy = item.UpdatedBy.FirstName + " " + item.UpdatedBy.LastName, UpdatedAt = item.UpdatedAt,
        }).ToListAsync();
    }

    public Task<Result<Guid>> SaveLevel(Guid companyId, SaveFinanceReminderLevelRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceReminderLevels, actor, companyId, async () =>
        {
            var (name, subject, body) = (request.Name?.Trim(), request.Subject?.Trim(), request.Body?.Trim());
            if (request.Level is < 1 or > 9) return Error.Validation("FinanceLedger.ReminderLevel", "Choose a level from 1 to 9.");
            if (request.DaysLate is < 0 or > 365) return Error.Validation("FinanceLedger.LateDays", "Enter days late from 0 to 365.");
            if ((FinanceCreditWork.Text(name, 100, "FinanceLedger.ReminderName", "Give the level a name.") ?? FinanceCreditWork.Text(subject, 200, "FinanceLedger.ReminderSubject", "Enter the subject.")
                ?? FinanceCreditWork.Text(body, 4000, "FinanceLedger.ReminderBody", "Enter the text.")) is { } refused) return refused;
            var others = await db.FinanceReminderLevels.AsNoTracking().Where(item => item.CompanyId == companyId && item.Id != request.Id).ToListAsync();
            if (others.Any(item => item.Level == request.Level)) return Error.Conflict("FinanceLedger.ReminderLevel", $"Level {request.Level} already exists. Change that one.");
            if (request.InUse && others.Where(item => item.InUse).Any(item => item.Level < request.Level ? item.DaysLate >= request.DaysLate : item.DaysLate <= request.DaysLate))
                return Error.Validation("FinanceLedger.LateDays", "A higher level must start after more days than a lower one.");
            var level = request.Id is { } id ? await db.FinanceReminderLevels.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId) : null;
            if (request.Id is not null && level is null) return Error.NotFound("FinanceLedger.ReminderLevel", "The level was not found.");
            if (level is not null && level.Version != request.Version) return Error.Conflict("FinanceLedger.Changed", "Someone changed this level. Refresh and try again.");
            if (level is null) db.FinanceReminderLevels.Add(level = new() { Id = Guid.NewGuid(), CompanyId = companyId });
            else level.Version++;
            (level.Level, level.Name, level.DaysLate, level.Subject, level.Body, level.InUse, level.UpdatedAt, level.UpdatedById) = (request.Level, name, request.DaysLate, subject, body, request.InUse, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return level.Id;
        });

    /// <summary>Three levels with plain texts, for a company that has none yet.</summary>
    public Task<Result<Guid>> AddUsualLevels(Guid companyId, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceReminderLevels, actor, companyId, async () =>
        {
            if (await db.FinanceReminderLevels.AnyAsync(item => item.CompanyId == companyId)) return Error.Conflict("FinanceLedger.ReminderLevel", "This company already has reminder levels.");
            const string list = "\n\n{invoices}\n\nTotal: {total}\n\n";
            (int Days, string Name, string Subject, string Body)[] usual =
            [
                (7, "Friendly reminder", "Reminder of open invoices", $"Dear {{customer}},\n\nOn {{date}} these invoices were past their due date:{list}If you have paid already, please tell us when and how. Otherwise please pay them soon.\n\nKind regards,\n{{company}}"),
                (30, "Second reminder", "Second reminder of open invoices", $"Dear {{customer}},\n\nWe have not received payment for these invoices:{list}Please pay them, or tell us within 7 days when we can expect the money.\n\nKind regards,\n{{company}}"),
                (60, "Final reminder", "Final reminder of open invoices", $"Dear {{customer}},\n\nThese invoices are still open after our earlier reminders:{list}Please pay them within 7 days. Until then we may hold further deliveries.\n\nKind regards,\n{{company}}"),
            ];
            foreach (var (item, index) in usual.Select((item, index) => (item, index)))
                db.FinanceReminderLevels.Add(new() { Id = Guid.NewGuid(), CompanyId = companyId, Level = index + 1, Name = item.Name, DaysLate = item.Days, Subject = item.Subject, Body = item.Body, UpdatedAt = DateTime.UtcNow, UpdatedById = actor });
            await db.SaveChangesAsync();
            return companyId;
        });

    /// <summary>What is not set up yet, for the readiness list. Neither stops a company from starting.</summary>
    internal static async Task<List<FinanceCheckDto>> Checks(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        var rule = await Rule(db, companyId, today);
        var limits = await db.FinanceCreditLimits.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.FromDate <= today && item.Amount != null).Select(item => item.PartyId).Distinct().CountAsync();
        var rates = await Rates(db, companyId, today) is not null;
        return
        [
            rule.Action == FinanceDeliveryAction.Off ? new() { Code = FinanceCheckCode.CreditRule, State = FinanceCheckState.Attention, Detail = "Deliveries are not checked against credit limits. Leave it so, or set the rule for customers on hold." }
                : limits == 0 ? new() { Code = FinanceCheckCode.CreditRule, State = FinanceCheckState.Attention, Detail = "Deliveries are checked, but no customer has a credit limit yet." }
                : new() { Code = FinanceCheckCode.CreditRule, State = FinanceCheckState.Ready, Detail = $"Deliveries are checked. {limits} {(limits == 1 ? "customer has" : "customers have")} a credit limit." },
            rates ? new() { Code = FinanceCheckCode.LossRates, State = FinanceCheckState.Ready, Detail = "There are approved rates for expected losses on customers." }
                : new() { Code = FinanceCheckCode.LossRates, State = FinanceCheckState.Attention, Detail = "There are no approved rates for expected losses on customers. They are needed to close a month in which customers owe money." },
        ];
    }
}
