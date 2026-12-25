using System.Linq.Expressions;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Types of expense, limits and travel allowances of one company, and what the forms can choose from.</summary>
public sealed class FinanceExpenseSetup(ApplicationDbContext db)
{
    /// <summary>
    /// Accounts a document can name: open, without open items, stock or a register of their own, and without a use that ORYX posts to by
    /// itself. The pools are allowed, because bills for the factory are what batches share.
    /// </summary>
    internal static Expression<Func<FinanceAccount, bool>> CanBeNamed(Guid companyId) => item => item.CompanyId == companyId && item.ClosedAt == null && item.Control == null
        && item.Stock == null && item.Register == null && (item.Role == null || item.Role == FinanceAccountRole.LabourPool || item.Role == FinanceAccountRole.OverheadPool
            || item.Role == FinanceAccountRole.StaffCosts || item.Role == FinanceAccountRole.BankCharges
            || item.Role == FinanceAccountRole.AssetCost || item.Role == FinanceAccountRole.IntangibleAssets);

    public async Task<Result<List<FinanceExpenseAccountDto>>> Accounts(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return (await db.FinanceAccounts.AsNoTracking().Where(CanBeNamed(companyId)).ToListAsync()).OrderBy(item => item.Number, StringComparer.Ordinal)
            .Select(item => new FinanceExpenseAccountDto { Id = item.Id, Name = $"{item.Number} {item.Name}", Type = item.Type }).ToList();
    }

    public async Task<Result<List<FinanceExpenseCategoryDto>>> Categories(Guid companyId, DateOnly today, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor) ? await Rows(companyId, await SettingsOf(db, companyId, today)) : FinanceLedgerWork.NoCompany;

    private async Task<List<FinanceExpenseCategoryDto>> Rows(Guid companyId, FinanceExpenseSettings rules)
    {
        var rows = await Rows(companyId).ToListAsync();
        foreach (var row in rows) (row.ItemLimit, row.MonthLimit) = (rules.LimitOf(row.Id)?.One, rules.LimitOf(row.Id)?.Month);
        return rows;
    }

    private IQueryable<FinanceExpenseCategoryDto> Rows(Guid companyId) => db.FinanceExpenseCategories.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Name)
        .Select(item => new FinanceExpenseCategoryDto
        {
            Id = item.Id, Name = item.Name, AccountId = item.AccountId, Account = item.Account.Number + " " + item.Account.Name,
            NeverCapitalise = item.NeverCapitalise, IsClosed = item.ClosedAt != null, Version = item.Version,
        });

    /// <param name="id">Empty for a new type.</param>
    public Task<Result<Guid>> SaveCategory(Guid companyId, Guid? id, SaveFinanceExpenseCategoryRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, id is null ? PermissionKeys.CanCreateFinanceExpenseCategory : PermissionKeys.CanEditFinanceExpenseCategory, actor, companyId, async () =>
        {
            var name = request.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100) return Error.Validation("FinanceLedger.ExpenseType", "Name the type of expense, within 100 characters.");
            if (await db.FinanceExpenseCategories.AnyAsync(item => item.CompanyId == companyId && item.Id != id && item.Name.ToLower() == name.ToLower()))
                return Error.Conflict("FinanceLedger.ExpenseType", $"{name} is already on the list.");
            var category = id is null ? new FinanceExpenseCategory { Id = Guid.NewGuid(), CompanyId = companyId, CreatedAt = DateTime.UtcNow, CreatedById = actor }
                : await db.FinanceExpenseCategories.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (category is null) return Error.NotFound("FinanceLedger.ExpenseType", "The type of expense was not found.");
            if (id is not null && category.Version != request.Version) return Changed;
            // A type that is closed may keep an account that is closed too.
            if ((!request.IsClosed || category.AccountId != request.AccountId) && !await db.FinanceAccounts.Where(CanBeNamed(companyId))
                    .AnyAsync(item => item.Id == request.AccountId && (item.Type == FinanceAccountType.Expense || item.Role == FinanceAccountRole.LabourPool || item.Role == FinanceAccountRole.OverheadPool)))
                return Error.Validation("FinanceLedger.Account", "Choose an open expense account that has no use of its own.");
            (category.Name, category.AccountId, category.NeverCapitalise) = (name, request.AccountId, request.NeverCapitalise);
            category.ClosedAt = request.IsClosed ? category.ClosedAt ?? DateTime.UtcNow : null;
            if (id is null) db.FinanceExpenseCategories.Add(category);
            else { category.Version++; (category.UpdatedAt, category.UpdatedById) = (DateTime.UtcNow, actor); }
            await db.SaveChangesAsync();
            return category.Id;
        });

    /// <summary>Common types with the account number of the industry packs. Training is never part of an asset (IAS 16, IAS 38); a company can change that for each type.</summary>
    private static readonly (string Name, string Account, bool NeverCapitalise)[] Usual =
    [
        ("Travel and transport", "6200", false), ("Hotel", "6200", false), ("Meals and hosting", "6200", false), ("Travel allowance", "6200", false), ("Fuel and vehicles", "6100", false),
        ("Postage and courier", "6100", false), ("Advertising and samples", "6100", false), ("Office supplies", "6200", false), ("Phone and internet", "6200", false),
        ("Software and subscriptions", "6200", false), ("Insurance", "6200", false), ("Rent", "6200", false), ("Repairs and maintenance", "6200", false), ("Professional fees", "6200", false),
        ("Training", "6000", true), ("Research materials and tests", "6300", false), ("Validation and qualification", "6300", false),
    ];

    /// <summary>Adds common types of expense that the company does not have yet, so it need not think them up.</summary>
    public Task<Result<int>> AddUsual(Guid companyId, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanCreateFinanceExpenseCategory, actor, companyId, async () =>
        {
            var accounts = await db.FinanceAccounts.AsNoTracking().Where(CanBeNamed(companyId)).Where(item => item.Type == FinanceAccountType.Expense).ToDictionaryAsync(item => item.Number, item => item.Id);
            var known = (await db.FinanceExpenseCategories.Where(item => item.CompanyId == companyId).Select(item => item.Name).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = Usual.Where(item => !known.Contains(item.Name) && accounts.ContainsKey(item.Account)).Select(item => new FinanceExpenseCategory
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Name = item.Name, AccountId = accounts[item.Account], NeverCapitalise = item.NeverCapitalise, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            }).ToList();
            if (added.Count == 0)
                return Error.Conflict("FinanceLedger.ExpenseType", "There is nothing to add: the company has these types, or not the accounts of an industry pack.");
            db.FinanceExpenseCategories.AddRange(added);
            await db.SaveChangesAsync();
            return added.Count;
        });

    private static IQueryable<FinanceExpenseSettings> Approved(ApplicationDbContext db, Guid companyId) => db.FinanceExpenseSettings.AsNoTracking()
        .Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt);

    /// <summary>The rules of a company on a day, or the usual ones when it had set none.</summary>
    internal static async Task<FinanceExpenseSettings> SettingsOf(ApplicationDbContext db, Guid companyId, DateOnly day) =>
        await Approved(db, companyId).FirstOrDefaultAsync(item => item.FromDate <= day) ?? new FinanceExpenseSettings { CompanyId = companyId };

    public async Task<Result<FinanceExpenseRulesDto>> Settings(Guid companyId, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var all = Changes(companyId);
        var approved = all.Where(item => item.Status == FinanceDecision.Approved).OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt);
        var inUse = await approved.FirstOrDefaultAsync(item => item.FromDate <= today);
        var newest = await approved.FirstOrDefaultAsync();
        return new FinanceExpenseRulesDto
        {
            InUse = Row(inUse ?? new() { CompanyId = companyId, Status = FinanceDecision.Approved }), Next = newest?.Id == inUse?.Id ? null : Row(newest),
            Waiting = await all.FirstOrDefaultAsync(item => item.Status == FinanceDecision.AwaitingApproval) is { } waiting ? Row(waiting) : null,
        };
    }

    /// <summary>Every change of the rules, newest first: who asked, who decided, when, and what the rules were.</summary>
    public async Task<Result<Paginateable<List<FinanceExpenseSettingsChangeDto>>>> SettingsHistory(Guid companyId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(Changes(companyId).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        return new Paginateable<List<FinanceExpenseSettingsChangeDto>>
        {
            Data = rows.Data.Select(Row).ToList(), PageIndex = rows.PageIndex, PageCount = rows.PageCount, TotalRecordCount = rows.TotalRecordCount, NumberOfPagesToShow = rows.NumberOfPagesToShow,
            StartPageIndex = rows.StartPageIndex, StopPageIndex = rows.StopPageIndex,
        };
    }

    private IQueryable<FinanceExpenseSettings> Changes(Guid companyId) => db.FinanceExpenseSettings.AsNoTracking().Where(item => item.CompanyId == companyId)
        .Include(item => item.CashDifferenceAccount).Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.BasedOn).ThenInclude(item => item.CashDifferenceAccount);

    private static FinanceExpenseSettingsChangeDto Row(FinanceExpenseSettings item)
    {
        var row = Rules(new FinanceExpenseSettingsChangeDto(), item);
        (row.Id, row.Status, row.CreatedById, row.CreatedAt, row.DecidedAt, row.DecisionReason, row.BasedOn) = (item.Id, item.Status, item.CreatedById, item.CreatedAt, item.DecidedAt, item.DecisionReason, item.BasedOnId);
        row.CreatedBy = item.CreatedBy is { } maker ? $"{maker.FirstName} {maker.LastName}" : null;
        row.DecidedBy = item.DecidedBy is { } decider ? $"{decider.FirstName} {decider.LastName}" : null;
        // The first change started from the usual rules.
        row.Before = item.Id == Guid.Empty ? null : Rules(new FinanceExpenseSettingsDto(), item.BasedOn ?? new());
        return row;
    }

    private static T Rules<T>(T row, FinanceExpenseSettings item) where T : FinanceExpenseSettingsDto
    {
        (row.FromDate, row.ReceiptFrom, row.OldestDays, row.AdvanceDays, row.LongestAdvanceDays, row.AdvanceLimit, row.ReminderDays) = (item.FromDate, item.ReceiptFrom, item.OldestDays, item.AdvanceDays, item.LongestAdvanceDays, item.AdvanceLimit, item.ReminderDays);
        (row.LongestTripDays, row.LongestBillDays, row.MostSpreadMonths, row.AdvanceRate, row.AssetFrom, row.Limits, row.Reason) = (item.LongestTripDays, item.LongestBillDays, item.MostSpreadMonths, item.AdvanceRate, item.AssetFrom, item.Limits, item.Reason);
        (row.CashDifferenceAccountId, row.CashDifferenceAccount) = (item.CashDifferenceAccountId, item.CashDifferenceAccount is { } account ? $"{account.Number} {account.Name}" : null);
        return row;
    }

    /// <summary>Asks for other rules from a day on. They count once another person approves them.</summary>
    public Task<Result<Guid>> AskForSettings(Guid companyId, FinanceExpenseSettingsDto request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceExpenseSettings, actor, companyId, async () =>
        {
            if (request.ReceiptFrom < 0 || request.ReceiptFrom > Largest || decimal.Round(request.ReceiptFrom, 2) != request.ReceiptFrom) return Error.Validation("FinanceLedger.Limit", "Enter from which amount a receipt is needed, zero or more.");
            if ((Limit(request.AdvanceLimit) ?? Limit(request.AssetFrom)) is { } wrong) return wrong;
            if (!Enum.IsDefined(request.AdvanceRate)) return Error.Validation("FinanceLedger.AdvanceRate", "Choose the exchange rate for costs paid from an advance.");
            foreach (var (days, most, what) in new[] { (request.OldestDays, Longest, "days for old costs"), (request.LongestAdvanceDays, Longest, "days as the longest time to account for an advance"), (request.AdvanceDays, request.LongestAdvanceDays, "days to account for an advance"),
                (request.ReminderDays, 366, "days between reminders"), (request.LongestTripDays, Longest, "days for the longest trip"), (request.LongestBillDays, Longest, "days until a bill is due at the latest") })
                if (days < 1 || days > most) return Error.Validation("FinanceLedger.Days", $"Enter 1 to {most} {what}.");
            if (request.MostSpreadMonths is < 2 or > 600) return Error.Validation("FinanceLedger.Days", "Enter 2 to 600 months for a cost paid ahead.");
            if (request.CashDifferenceAccountId is { } account && !await db.FinanceAccounts.Where(CanBeNamed(companyId))
                    .AnyAsync(item => item.Id == account && (item.Type == FinanceAccountType.Expense || item.Type == FinanceAccountType.Income)))
                return Error.Validation("FinanceLedger.Account", "Choose an open income or expense account that has no use of its own.");
            var limits = (request.Limits ?? []).Where(item => item.One is not null || item.Month is not null).ToList();
            if (limits.Select(item => Limit(item.One) ?? Limit(item.Month)).FirstOrDefault(item => item is not null) is { } bad) return bad;
            var types = await db.FinanceExpenseCategories.Where(item => item.CompanyId == companyId).Select(item => item.Id).ToListAsync();
            var boxes = await db.FinancePettyCashBoxes.Where(item => item.CompanyId == companyId).Select(item => item.Id).ToListAsync();
            var newest = await Approved(db, companyId).FirstOrDefaultAsync();
            // A practice company that was emptied has lost its boxes. Their limits go too.
            limits.RemoveAll(item => !types.Contains(item.Of) && !boxes.Contains(item.Of) && newest?.LimitOf(item.Of) is not null);
            if (limits.DistinctBy(item => item.Of).Count() != limits.Count || limits.Any(item => !types.Contains(item.Of) && (item.Month is not null || !boxes.Contains(item.Of))))
                return Error.Validation("FinanceLedger.Limit", "Each limit is for one type of expense or one petty cash box of this company.");
            var reason = request.Reason?.Trim();
            if (reason?.Length > 500) return Error.Validation("FinanceLedger.Reason", "Give the reason within 500 characters.");
            if (await db.FinanceExpenseSettings.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.Rules", "A change of these rules already waits for approval. It must be decided first.");
            if (newest?.Id != request.BasedOn) return Changed;
            // Only the first rules of a company may count from an earlier day: later ones would change what was already approved by.
            var first = newest is null ? new DateOnly(2000, 1, 1) : newest.FromDate > today ? newest.FromDate : today;
            if (request.FromDate < first || request.FromDate.Year > 2100) return Error.Validation("FinanceLedger.Date", $"Choose the day the rules start, from {first:d MMMM yyyy}.");
            var settings = new FinanceExpenseSettings
            {
                Id = Guid.NewGuid(), CompanyId = companyId, BasedOnId = newest?.Id, FromDate = request.FromDate, ReceiptFrom = request.ReceiptFrom, OldestDays = request.OldestDays, AdvanceDays = request.AdvanceDays, LongestAdvanceDays = request.LongestAdvanceDays,
                AdvanceLimit = request.AdvanceLimit, ReminderDays = request.ReminderDays, LongestTripDays = request.LongestTripDays, LongestBillDays = request.LongestBillDays, MostSpreadMonths = request.MostSpreadMonths,
                CashDifferenceAccountId = request.CashDifferenceAccountId, AdvanceRate = request.AdvanceRate, AssetFrom = request.AssetFrom, Limits = limits, Reason = string.IsNullOrEmpty(reason) ? null : reason, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceExpenseSettings.Add(settings);
            await db.SaveChangesAsync();
            return settings.Id;
        });

    public Task<Result<Guid>> DecideSettings(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceExpenseSettings : PermissionKeys.CanRejectFinanceExpenseSettings, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var settings = await db.FinanceExpenseSettings.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (settings is null) return Error.NotFound("FinanceLedger.Rules", "The change of the rules was not found.");
            if (settings.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This change is already decided.");
            if (decision == FinanceDecision.Approved && FinanceExpenseApproval.Refused(FinanceExpenseApproval.Settings, actor, settings.CreatedById) is { } own) return own;
            // A change that waited past its day counts from today, except the first rules, which change nothing that was decided before.
            if (decision == FinanceDecision.Approved && settings.FromDate < today && await Approved(db, companyId).AnyAsync()) settings.FromDate = today;
            (settings.Status, settings.DecidedAt, settings.DecidedById, settings.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return settings.Id;
        });

    public async Task<Result<Paginateable<List<FinanceTravelAllowanceDto>>>> Allowances(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(Rows(db.FinanceTravelAllowances.Where(item => item.CompanyId == companyId && (status == null || item.Status == status))
            .OrderBy(item => item.Place).ThenByDescending(item => item.FromDate).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id)), page, pageSize);
    }

    private static IQueryable<FinanceTravelAllowanceDto> Rows(IQueryable<FinanceTravelAllowance> items) => items.AsNoTracking().Select(item => new FinanceTravelAllowanceDto
    {
        Id = item.Id, Place = item.Place, Level = item.Level, Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, DailyAmount = item.DailyAmount,
        IsTaxed = item.IsTaxed, FromDate = item.FromDate, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
        DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
    });

    public Task<Result<Guid>> CreateAllowance(Guid companyId, CreateFinanceTravelAllowanceRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceTravelAllowance, actor, companyId, async () =>
        {
            var place = request.Place?.Trim();
            if (string.IsNullOrEmpty(place) || place.Length > 100) return Error.Validation("FinanceLedger.Place", "Name the place, within 100 characters.");
            if (request.DailyAmount <= 0 || request.DailyAmount > 1_000_000_000 || decimal.Round(request.DailyAmount, 2) != request.DailyAmount)
                return Error.Validation("FinanceLedger.Amount", "Enter the amount for a day, above zero with at most 2 decimals.");
            if (request.FromDate.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.Date", "Choose the day the allowance starts.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose a currency from the list.");
            if (request.Level is { } level && !Enum.IsDefined(level)) return Error.Validation("FinanceLedger.Place", "Choose the staff level from the list, or leave it empty for everybody.");
            // One spelling for each place, so a trip always finds the newest amount.
            var known = await db.FinanceTravelAllowances.Where(item => item.CompanyId == companyId && item.Place.ToLower() == place.ToLower()).Select(item => item.Place).FirstOrDefaultAsync() ?? place;
            if (await db.FinanceTravelAllowances.AnyAsync(item => item.CompanyId == companyId && item.Place == known && item.Level == request.Level && item.FromDate == request.FromDate && item.Status != FinanceDecision.Rejected))
                return Error.Conflict("FinanceLedger.Place", $"{known} already has an allowance from that day for the same staff.");
            var allowance = new FinanceTravelAllowance
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Place = known, Level = request.Level, CurrencyId = request.CurrencyId, DailyAmount = request.DailyAmount, IsTaxed = request.IsTaxed, FromDate = request.FromDate, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceTravelAllowances.Add(allowance);
            await db.SaveChangesAsync();
            return allowance.Id;
        });

    public Task<Result<Guid>> DecideAllowance(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceTravelAllowance : PermissionKeys.CanRejectFinanceTravelAllowance, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var allowance = await db.FinanceTravelAllowances.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (allowance is null) return Error.NotFound("FinanceLedger.Allowance", "The travel allowance was not found.");
            if (allowance.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This allowance is already decided.");
            if (decision == FinanceDecision.Approved && FinanceExpenseApproval.Refused(FinanceExpenseApproval.Allowance, actor, allowance.CreatedById) is { } own) return own;
            (allowance.Status, allowance.DecidedAt, allowance.DecidedById, allowance.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return allowance.Id;
        });

    /// <summary>What the forms for claims, vouchers and bills offer.</summary>
    public async Task<Result<FinanceExpenseChoicesDto>> Choices(Guid companyId, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var allowances = await Rows(db.FinanceTravelAllowances.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.FromDate <= today)).ToListAsync();
        var rules = await SettingsOf(db, companyId, today);
        return new FinanceExpenseChoicesDto
        {
            LedgerCurrency = await db.FinanceCompanies.Where(item => item.Id == companyId)
                .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
            Currencies = await db.Currencies.AsNoTracking().OrderBy(item => item.Name).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToListAsync(),
            Categories = (await Rows(companyId, rules)).Where(item => !item.IsClosed).ToList(),
            Allowances = allowances.GroupBy(item => (item.Place, item.Level)).Select(group => group.MaxBy(item => item.FromDate)).OrderBy(item => item.Place).ThenBy(item => item.Level).ToList(),
            CostCentres = await db.FinanceCostCentres.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).OrderBy(item => item.Code).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Code + " " + item.Name }).ToListAsync(),
            Projects = await db.FinanceProjects.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).OrderBy(item => item.Code)
                .Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Code + " " + item.Name }).ToListAsync(),
            Me = await db.Employees.AsNoTracking().IgnoreAutoIncludes().Where(item => item.UserId == actor).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.FirstName + " " + item.LastName }).FirstOrDefaultAsync(),
            MyLevel = await db.Employees.Where(item => item.UserId == actor).Select(item => item.Level).FirstOrDefaultAsync(),
            ReceiptFrom = rules.ReceiptFrom, MostSpreadMonths = rules.MostSpreadMonths,
        };
    }

    /// <summary>Employees a claim or an advance can be entered for.</summary>
    public async Task<Result<List<FinanceOptionDto>>> Employees(Guid companyId, string searchQuery, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower() ?? "";
        return await db.Employees.AsNoTracking().IgnoreAutoIncludes().Where(item => (item.FirstName + " " + item.LastName + " " + item.StaffNumber).ToLower().Contains(search))
            .OrderBy(item => item.FirstName).ThenBy(item => item.LastName).ThenBy(item => item.Id).Take(50)
            .Select(item => new FinanceOptionDto { Id = item.Id, Name = item.FirstName + " " + item.LastName, Symbol = item.StaffNumber }).ToListAsync();
    }

    /// <summary>Whether people can enter expenses, and which advances are late. Only for a company that has an account for claims.</summary>
    internal static async Task<List<FinanceCheckDto>> Checks(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        if (!await db.FinanceAccounts.AnyAsync(item => item.CompanyId == companyId && item.Role == FinanceAccountRole.StaffClaims)) return [];
        var open = db.FinanceExpenseCategories.Where(item => item.CompanyId == companyId && item.ClosedAt == null);
        var usable = db.FinanceAccounts.Where(CanBeNamed(companyId)).Select(item => item.Id);
        var broken = await open.Where(item => !usable.Contains(item.AccountId)).OrderBy(item => item.Name).Select(item => item.Name).Take(5).ToListAsync();
        var settings = await SettingsOf(db, companyId, today);
        var problem = !await open.AnyAsync() ? "There are no types of expense yet, so nobody can enter a claim or a bill. Add the usual ones, or your own."
            : broken.Count > 0 ? $"Choose another account for these types of expense, because theirs is closed or has a use of its own: {string.Join(", ", broken)}."
            : settings.CashDifferenceAccountId is null && await db.FinancePettyCashBoxes.AnyAsync(item => item.CompanyId == companyId && item.ClosedAt == null) ? "Choose the account for petty cash that is over or short." : null;
        var late = await db.FinanceExpenseDocuments.AsNoTracking().Where(item => item.CompanyId == companyId && item.Kind == FinanceExpenseKind.Advance && item.Status == FinanceExpenseStatus.Approved && item.PaidOn != null && item.DueDate < today).Select(item => item.Id).ToListAsync();
        var count = 0;
        foreach (var advance in late) if (await FinanceExpensePosting.Advance(db, companyId, advance) is { Open: not 0 }) count++;
        return
        [
            FinanceCompanySetupService.Check(FinanceCheckCode.ExpenseSetup, problem is null ? FinanceCheckState.Ready : FinanceCheckState.Attention, problem ?? "Types of expense are ready to use."),
            FinanceCompanySetupService.Check(FinanceCheckCode.StaffAdvances, count == 0 ? FinanceCheckState.Ready : FinanceCheckState.Attention,
                count == 0 ? "No advance is late." : $"{count} {(count == 1 ? "advance is" : "advances are")} past the day the person should have accounted for it."),
        ];
    }

    /// <summary>Takes every document, box and project out of a practice company. The caller has opened it for a reset.</summary>
    internal static async Task Empty(ApplicationDbContext db, Guid companyId)
    {
        await db.FinanceExpenseMoves.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        // An end names a prepaid cost, and that names the line of its bill.
        await db.FinanceExpenseDocuments.Where(item => item.CompanyId == companyId && item.PrepaidId != null).ExecuteDeleteAsync();
        await db.FinancePrepaidCosts.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceExpenseLines.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceExpenseDocuments.Where(item => item.CompanyId == companyId && item.AdvanceId != null).ExecuteDeleteAsync();
        await db.FinanceExpenseDocuments.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceExpenseReceipts.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinancePettyCashBoxes.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceProjects.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
    }

    /// <summary>Ten years. A longer time is a typing error.</summary>
    private const int Longest = 3_660;
    private const decimal Largest = 1_000_000_000_000m;
    internal static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "Someone changed this while you were working. Refresh and try again.");

    internal static Error Limit(decimal? limit) =>
        limit is <= 0 or > Largest || limit is { } given && decimal.Round(given, 2) != given ? Error.Validation("FinanceLedger.Limit", "Enter a limit above zero with at most 2 decimals, or leave it empty.") : null;
}
