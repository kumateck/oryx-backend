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
        && item.Stock == null && item.Register == null && (item.Role == null || item.Role == FinanceAccountRole.LabourPool || item.Role == FinanceAccountRole.OverheadPool);

    public async Task<Result<List<FinanceExpenseAccountDto>>> Accounts(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return (await db.FinanceAccounts.AsNoTracking().Where(CanBeNamed(companyId)).ToListAsync()).OrderBy(item => item.Number, StringComparer.Ordinal)
            .Select(item => new FinanceExpenseAccountDto { Id = item.Id, Name = $"{item.Number} {item.Name}", Type = item.Type }).ToList();
    }

    public async Task<Result<List<FinanceExpenseCategoryDto>>> Categories(Guid companyId, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor) ? await Rows(companyId).ToListAsync() : FinanceLedgerWork.NoCompany;

    private IQueryable<FinanceExpenseCategoryDto> Rows(Guid companyId) => db.FinanceExpenseCategories.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Name)
        .Select(item => new FinanceExpenseCategoryDto
        {
            Id = item.Id, Name = item.Name, AccountId = item.AccountId, Account = item.Account.Number + " " + item.Account.Name, ItemLimit = item.ItemLimit, MonthLimit = item.MonthLimit,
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
            if (Limit(request.ItemLimit) is { } item1) return item1;
            if (Limit(request.MonthLimit) is { } month) return month;
            var category = id is null ? new FinanceExpenseCategory { Id = Guid.NewGuid(), CompanyId = companyId, CreatedAt = DateTime.UtcNow, CreatedById = actor }
                : await db.FinanceExpenseCategories.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (category is null) return Error.NotFound("FinanceLedger.ExpenseType", "The type of expense was not found.");
            if (id is not null && category.Version != request.Version) return Changed;
            // A type that is closed may keep an account that is closed too.
            if ((!request.IsClosed || category.AccountId != request.AccountId) && !await db.FinanceAccounts.Where(CanBeNamed(companyId))
                    .AnyAsync(item => item.Id == request.AccountId && (item.Type == FinanceAccountType.Expense || item.Role != null)))
                return Error.Validation("FinanceLedger.Account", "Choose an open expense account that has no use of its own.");
            (category.Name, category.AccountId, category.ItemLimit, category.MonthLimit, category.NeverCapitalise) = (name, request.AccountId, request.ItemLimit, request.MonthLimit, request.NeverCapitalise);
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

    /// <summary>The rules of a company, or the usual ones when it has set none.</summary>
    internal static async Task<FinanceExpenseSettings> SettingsOf(ApplicationDbContext db, Guid companyId) =>
        await db.FinanceExpenseSettings.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId) ?? new FinanceExpenseSettings { CompanyId = companyId };

    public async Task<Result<FinanceExpenseSettingsDto>> Settings(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var kept = await SettingsOf(db, companyId);
        return new FinanceExpenseSettingsDto
        {
            ReceiptFrom = kept.ReceiptFrom, OldestDays = kept.OldestDays, AdvanceDays = kept.AdvanceDays, AdvanceLimit = kept.AdvanceLimit, ReminderDays = kept.ReminderDays,
            CashDifferenceAccountId = kept.CashDifferenceAccountId, AdvanceRate = kept.AdvanceRate, AssetFrom = kept.AssetFrom, Version = kept.Version,
        };
    }

    public Task<Result<Guid>> EditSettings(Guid companyId, FinanceExpenseSettingsDto request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceExpenseSettings, actor, companyId, async () =>
        {
            if (request.ReceiptFrom < 0 || request.ReceiptFrom > Largest) return Error.Validation("FinanceLedger.Limit", "Enter from which amount a receipt is needed, zero or more.");
            if ((Limit(request.AdvanceLimit) ?? Limit(request.AssetFrom)) is { } wrong) return wrong;
            if (!Enum.IsDefined(request.AdvanceRate)) return Error.Validation("FinanceLedger.AdvanceRate", "Choose the exchange rate for costs paid from an advance.");
            if (request.OldestDays is < 1 or > 730 || request.AdvanceDays is < 1 or > 365 || request.ReminderDays is < 1 or > 90)
                return Error.Validation("FinanceLedger.Days", "Enter 1 to 730 days for old costs, 1 to 365 for advances and 1 to 90 between reminders.");
            if (request.CashDifferenceAccountId is { } account && !await db.FinanceAccounts.Where(CanBeNamed(companyId))
                    .AnyAsync(item => item.Id == account && (item.Type == FinanceAccountType.Expense || item.Type == FinanceAccountType.Income)))
                return Error.Validation("FinanceLedger.Account", "Choose an open income or expense account that has no use of its own.");
            var kept = await db.FinanceExpenseSettings.FirstOrDefaultAsync(item => item.CompanyId == companyId);
            if ((kept?.Version ?? 0) != request.Version) return Changed;
            if (kept is null) db.FinanceExpenseSettings.Add(kept = new() { CompanyId = companyId });
            (kept.ReceiptFrom, kept.OldestDays, kept.AdvanceDays, kept.AdvanceLimit, kept.ReminderDays) = (request.ReceiptFrom, request.OldestDays, request.AdvanceDays, request.AdvanceLimit, request.ReminderDays);
            (kept.AdvanceRate, kept.AssetFrom) = (request.AdvanceRate, request.AssetFrom);
            (kept.CashDifferenceAccountId, kept.UpdatedAt, kept.UpdatedById) = (request.CashDifferenceAccountId, DateTime.UtcNow, actor);
            kept.Version++;
            await db.SaveChangesAsync();
            return companyId;
        });

    public async Task<Result<Paginateable<List<FinanceTravelAllowanceDto>>>> Allowances(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(Rows(db.FinanceTravelAllowances.Where(item => item.CompanyId == companyId && (status == null || item.Status == status))
            .OrderBy(item => item.Place).ThenByDescending(item => item.FromDate).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id)), page, pageSize);
    }

    private static IQueryable<FinanceTravelAllowanceDto> Rows(IQueryable<FinanceTravelAllowance> items) => items.AsNoTracking().Select(item => new FinanceTravelAllowanceDto
    {
        Id = item.Id, Place = item.Place, Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, DailyAmount = item.DailyAmount,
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
            // One spelling for each place, so a trip always finds the newest amount.
            var known = await db.FinanceTravelAllowances.Where(item => item.CompanyId == companyId && item.Place.ToLower() == place.ToLower()).Select(item => item.Place).FirstOrDefaultAsync() ?? place;
            if (await db.FinanceTravelAllowances.AnyAsync(item => item.CompanyId == companyId && item.Place == known && item.FromDate == request.FromDate && item.Status != FinanceDecision.Rejected))
                return Error.Conflict("FinanceLedger.Place", $"{known} already has an allowance from that day.");
            var allowance = new FinanceTravelAllowance
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Place = known, CurrencyId = request.CurrencyId, DailyAmount = request.DailyAmount, IsTaxed = request.IsTaxed, FromDate = request.FromDate, CreatedAt = DateTime.UtcNow, CreatedById = actor,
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
            if (decision == FinanceDecision.Approved && allowance.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve an allowance you entered.");
            (allowance.Status, allowance.DecidedAt, allowance.DecidedById, allowance.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return allowance.Id;
        });

    /// <summary>What the forms for claims, vouchers and bills offer.</summary>
    public async Task<Result<FinanceExpenseChoicesDto>> Choices(Guid companyId, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var allowances = await Rows(db.FinanceTravelAllowances.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.FromDate <= today)).ToListAsync();
        return new FinanceExpenseChoicesDto
        {
            LedgerCurrency = await db.FinanceCompanies.Where(item => item.Id == companyId)
                .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
            Currencies = await db.Currencies.AsNoTracking().OrderBy(item => item.Name).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToListAsync(),
            Categories = (await Rows(companyId).ToListAsync()).Where(item => !item.IsClosed).ToList(),
            Allowances = allowances.GroupBy(item => item.Place).Select(group => group.MaxBy(item => item.FromDate)).OrderBy(item => item.Place).ToList(),
            Projects = await db.FinanceProjects.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).OrderBy(item => item.Code)
                .Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Code + " " + item.Name }).ToListAsync(),
            Me = await db.Employees.AsNoTracking().IgnoreAutoIncludes().Where(item => item.UserId == actor).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.FirstName + " " + item.LastName }).FirstOrDefaultAsync(),
            ReceiptFrom = (await SettingsOf(db, companyId)).ReceiptFrom,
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
        var settings = await SettingsOf(db, companyId);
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

    private const decimal Largest = 1_000_000_000_000m;
    internal static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "Someone changed this while you were working. Refresh and try again.");

    internal static Error Limit(decimal? limit) =>
        limit is <= 0 or > Largest || limit is { } given && decimal.Round(given, 2) != given ? Error.Validation("FinanceLedger.Limit", "Enter a limit above zero with at most 2 decimals, or leave it empty.") : null;
}
