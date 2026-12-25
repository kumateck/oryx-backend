using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>A company's settings, its setup packs and the check of what is still missing. See docs/finance-ledger.md.</summary>
public sealed class FinanceCompanySetupService(ApplicationDbContext db)
{
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "The company's settings changed while you were working. Refresh and try again.");

    public Task<Result<Guid>> EditSettings(Guid companyId, EditFinanceCompanySettingsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceCompanySettings, actor, companyId, async () =>
        {
            string name = request.LegalName?.Trim(), address = Text(request.Address), taxNumber = Text(request.TaxNumber);
            if (string.IsNullOrEmpty(name) || name.Length > 200)
                return Error.Validation("FinanceLedger.CompanyName", "Enter the company's legal name, within 200 characters.");
            if (address?.Length > 500) return Error.Validation("FinanceLedger.Address", "Keep the address within 500 characters.");
            if (taxNumber?.Length > 50) return Error.Validation("FinanceLedger.TaxNumber", "Keep the tax number within 50 characters.");
            if (request.RateMaxAgeDays is < 1 or > 90)
                return Error.Validation("FinanceLedger.RateMaxAge", "An exchange rate can be usable for 1 to 90 days.");
            var currencies = new[] { request.InvoiceCurrencyId, request.TaxCurrencyId }.OfType<Guid>().Distinct().ToList();
            if (await db.Currencies.CountAsync(item => currencies.Contains(item.Id)) != currencies.Count)
                return Error.Validation("FinanceLedger.Currency", "Choose the currencies from the list.");
            if (await db.FinanceCompanies.AnyAsync(item => item.Id != companyId && item.LegalName == name))
                return Error.Conflict("FinanceLedger.CompanyName", "A company with this name already exists.");
            var company = await db.FinanceCompanies.SingleAsync(item => item.Id == companyId);
            if (company.Version != request.Version) return Changed;
            if (request.StockCostMethod is { } method && method != company.StockCostMethod)
            {
                if (!Enum.IsDefined(method)) return Error.Validation("FinanceLedger.StockCostMethod", "Choose how stock is valued.");
                if (await db.FinanceStockMoves.AnyAsync(item => item.CompanyId == companyId))
                    return Error.Conflict("FinanceLedger.StockCostMethod", "The stock cost method cannot change once goods have moved. Reset the practice company first.");
                company.StockCostMethod = method;
            }
            (company.LegalName, company.Address, company.TaxNumber) = (name, address, taxNumber);
            (company.InvoiceCurrencyId, company.TaxCurrencyId, company.RateMaxAgeDays) = (request.InvoiceCurrencyId, request.TaxCurrencyId, request.RateMaxAgeDays);
            await Save(company, actor);
            return company.Id;
        });

    public async Task<Result<FinancePackChangeDto>> PackChange(Guid companyId, string key, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return FinancePacks.Latest(key) is { } pack ? await Change(companyId, pack) : FinancePacks.Unknown;
    }

    /// <summary>Adds the accounts the company does not have yet, and gives its own a place in the statements where nobody chose one. It changes nothing else.</summary>
    public Task<Result<FinancePackChangeDto>> ApplyPack(Guid companyId, ApplyFinancePackRequest request, Guid actor) =>
        FinanceLedgerWork.Write<FinancePackChangeDto>(db, PermissionKeys.CanEditFinanceCompanySettings, actor, companyId, async () =>
        {
            if (FinancePacks.Latest(request.Key) is not { } pack) return FinancePacks.Unknown;
            var company = await db.FinanceCompanies.SingleAsync(item => item.Id == companyId);
            // The person agreed to what they were shown, so a newer pack or other settings mean looking again.
            if (company.Version != request.Version || pack.Version != request.PackVersion) return Changed;
            var change = await Change(companyId, pack);
            db.FinanceAccounts.AddRange(change.Added.Select(item => FinancePacks.Account(companyId, item, actor)));
            var first = await db.FinancePeriods.Where(item => item.CompanyId == companyId).MinAsync(item => item.StartDate);
            db.FinancePostingRules.AddRange(await FinancePostingRules.Missing(db, companyId, pack, first, actor));
            db.FinancePostingRules.AddRange(await FinancePostingRules.Newer(db, companyId, pack, first, actor));
            db.FinanceTaxCodes.AddRange(await FinanceTaxCodes.FromPack(db, companyId, pack, actor));
            var uses = change.UsesGiven.ToDictionary(item => item.Number, item => item.Role);
            foreach (var account in await db.FinanceAccounts.Where(item => item.CompanyId == companyId && uses.Keys.Contains(item.Number)).ToListAsync())
                (account.Role, account.Version, account.UpdatedAt, account.UpdatedById) = (uses[account.Number], account.Version + 1, DateTime.UtcNow, actor);
            var places = change.Grouped.ToDictionary(item => item.Number, item => item.Group);
            var numbers = places.Keys.ToList();
            foreach (var account in await db.FinanceAccounts.Where(item => item.CompanyId == companyId && numbers.Contains(item.Number)).ToListAsync())
                (account.Group, account.Version, account.UpdatedAt, account.UpdatedById) = (places[account.Number], account.Version + 1, DateTime.UtcNow, actor);
            FinancePacks.Record(company, pack);
            await Save(company, actor);
            await FinanceEvents.TryWaitingNow(db, companyId);
            return change;
        });

    private async Task<FinancePackChangeDto> Change(Guid companyId, FinancePackDto pack)
    {
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).ToListAsync();
        var change = new FinancePackChangeDto();
        foreach (var item in pack.Accounts)
        {
            var sameNumber = accounts.FirstOrDefault(account => account.Number == item.Number);
            var sameUse = item.Role is null ? null : accounts.FirstOrDefault(account => account.Role == item.Role);
            var reason = sameUse is not null ? $"{sameUse.Number} {sameUse.Name} already has this use."
                : sameNumber is null ? null
                : sameNumber.ClosedAt is not null ? $"Account {sameNumber.Number} is closed."
                : $"Number {sameNumber.Number} is already {sameNumber.Name}.";
            // A tax account holds no open items or stock, so the company's own account of that number can get its use, also when it has entries.
            var given = item.Role is >= FinanceAccountRole.ClaimableTax and <= FinanceAccountRole.TaxNotClaimable && sameUse is null && sameNumber is { Role: null, ClosedAt: null } && sameNumber.Type == item.Type;
            if (given) change.UsesGiven.Add(new() { Number = sameNumber!.Number, Name = sameNumber.Name, Type = sameNumber.Type, Role = item.Role, Group = sameNumber.Group });
            if (reason is null) change.Added.Add(item);
            else if (!given) change.Skipped.Add(new() { Number = item.Number, Name = item.Name, Reason = reason });
            if (item.Group is not null && sameNumber is { Group: null } own && own.Type == item.Type)
                change.Grouped.Add(new() { Number = own.Number, Name = own.Name, Type = own.Type, Role = own.Role, Group = item.Group });
        }
        change.RulesAdded = (await FinancePostingRules.Missing(db, companyId, pack, default, default)).Select(item => item.Type).ToList();
        change.RulesUpdated = (await FinancePostingRules.Newer(db, companyId, pack, default, default)).Select(item => item.Type).ToList();
        change.TaxCodes = (await FinanceTaxCodes.FromPack(db, companyId, pack, default)).Select(item => item.Code).ToList();
        return change;
    }

    private Task Save(FinanceCompany company, Guid actor)
    {
        company.Version++; company.UpdatedAt = DateTime.UtcNow; company.UpdatedById = actor;
        return db.SaveChangesAsync();
    }

    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>What is ready, what needs attention and what is missing. It reads only and stops nothing.</summary>
    public async Task<Result<FinanceReadinessDto>> Readiness(Guid companyId, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.InvoiceCurrency).Include(item => item.TaxCurrency)
            .Include(item => item.Periods).SingleAsync(item => item.Id == companyId);
        var foreign = new[] { company.InvoiceCurrency, company.TaxCurrency }.Where(item => item is not null && item.Id != company.LedgerCurrencyId)
            .DistinctBy(item => item.Id).ToList();
        var checks = new List<FinanceCheckDto> { Details(company), Currencies(company), Pack(company, FinancePackKind.Country), Pack(company, FinancePackKind.Industry) };
        checks.Add(await AccountUses(company));
        checks.Add(company.Periods.Any(period => period.Status == FinancePeriodStatus.Open && period.StartDate <= today && today <= period.EndDate)
            ? Check(FinanceCheckCode.OpenMonth, FinanceCheckState.Ready, "The month of today is open.")
            : Check(FinanceCheckCode.OpenMonth, FinanceCheckState.Attention, "Today is outside this company's open months. Entries can only be dated inside them."));
        var duties = await Duties(companyId);
        checks.Add(People(FinanceCheckCode.EntryPeople, "an entry", duties, PermissionKeys.CanCreateFinanceEntry, PermissionKeys.CanApproveFinanceEntry));
        checks.Add(foreign.Count == 0
            ? Check(FinanceCheckCode.RatePeople, FinanceCheckState.Ready, "No exchange rate is needed for the chosen currencies.")
            : People(FinanceCheckCode.RatePeople, "an exchange rate", duties, PermissionKeys.CanCreateFinanceRate, PermissionKeys.CanApproveFinanceRate));
        checks.Add(await Rates(company, foreign, today));
        checks.Add(await db.FinanceEntries.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceEntryStatus.Posted)
            ? Check(FinanceCheckCode.FirstEntry, FinanceCheckState.Ready, "At least one entry is posted.")
            : Check(FinanceCheckCode.FirstEntry, FinanceCheckState.Attention, "Nothing is posted yet. Enter the opening balances first, unless the company starts from zero."));
        checks.Add(await PostingRules(company, today));
        var waiting = await db.FinanceEvents.CountAsync(item => item.CompanyId == companyId && item.Status == FinanceEventStatus.Waiting && item.Attempts > 0);
        checks.Add(waiting == 0 ? Check(FinanceCheckCode.WaitingFacts, FinanceCheckState.Ready, "No fact is waiting for something.")
            : Check(FinanceCheckCode.WaitingFacts, FinanceCheckState.Attention, $"{waiting} {(waiting == 1 ? "fact waits" : "facts wait")} and cannot be posted yet. Each one says why."));
        checks.Add(await Places(companyId));
        if (await db.FinanceAccounts.AnyAsync(item => item.CompanyId == companyId && item.Role == FinanceAccountRole.WorkInProgress))
            checks.Add(await db.FinanceProductionRates.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.FromDate <= today)
                ? Check(FinanceCheckCode.ProductionRates, FinanceCheckState.Ready, "There is an approved rate for labour or overhead.")
                : Check(FinanceCheckCode.ProductionRates, FinanceCheckState.Attention, "No labour or overhead rate is approved, so batches can only take the cost of their material."));
        checks.AddRange(await FinanceTaxReturns.Checks(db, companyId, today));
        checks.AddRange(await Banks(companyId, today));
        checks.AddRange(await FinanceExpenseSetup.Checks(db, companyId, today));
        checks.Add(await Months(companyId, FinanceAssetRunKind.Depreciation, FinanceCheckCode.AssetMonths, "depreciation", today));
        checks.Add(await Months(companyId, FinanceAssetRunKind.LeaseInterest, FinanceCheckCode.LeaseMonths, "lease interest", today));
        checks.AddRange(await FinancePayrollSetup.Checks(db, companyId, today));
        checks.Add(await Budget(companyId, today));
        checks.AddRange(await FinanceGroupReadiness.Checks(db, companyId));
        checks.AddRange(await FinanceFundingChecks.Readiness(db, company, today));
        if (await FinanceRebates.Readiness(db, companyId, today) is { } rebates) checks.Add(rebates);
        checks.AddRange(await FinanceCreditSetup.Checks(db, companyId, today));
        return new FinanceReadinessDto { Ready = checks.All(item => item.State != FinanceCheckState.Missing), Checks = checks };
    }

    private async Task<FinanceCheckDto> Months(Guid companyId, FinanceAssetRunKind kind, FinanceCheckCode code, string what, DateOnly today) =>
        await FinanceAssetRuns.Behind(db, companyId, kind, today) is { } month
            ? Check(code, FinanceCheckState.Attention, $"The {what} of {month:MMMM yyyy} is not posted yet.") : Check(code, FinanceCheckState.Ready, $"No month of {what} is left to post.");

    private async Task<FinanceCheckDto> Budget(Guid companyId, DateOnly today)
    {
        var year = (await FinanceBudgetYears.Of(db, companyId)).Month(today)?.Year;
        return year is { } wanted && await FinanceBudgets.Current(db, companyId, wanted) is not null ? Check(FinanceCheckCode.Budget, FinanceCheckState.Ready, $"A budget is approved for {year}.")
            : Check(FinanceCheckCode.Budget, FinanceCheckState.Attention, "No budget is approved for this year, so spending has nothing to be compared with. A budget is optional.");
    }

    internal static FinanceCheckDto Check(FinanceCheckCode code, FinanceCheckState state, string detail) => new() { Code = code, State = state, Detail = detail };

    private static FinanceCheckDto Details(FinanceCompany company)
    {
        var missing = new[] { company.Address is null ? "the address" : null, company.TaxNumber is null ? "the tax number" : null }.Where(item => item is not null).ToList();
        return missing.Count == 0 ? Check(FinanceCheckCode.Details, FinanceCheckState.Ready, "Name, address and tax number are entered.")
            : Check(FinanceCheckCode.Details, FinanceCheckState.Missing, $"Enter {string.Join(" and ", missing)}.");
    }

    private static FinanceCheckDto Currencies(FinanceCompany company)
    {
        var missing = new[] { company.InvoiceCurrencyId is null ? "the invoice currency" : null, company.TaxCurrencyId is null ? "the tax currency" : null }.Where(item => item is not null).ToList();
        return missing.Count == 0 ? Check(FinanceCheckCode.Currencies, FinanceCheckState.Ready, "Invoice and tax currencies are chosen.")
            : Check(FinanceCheckCode.Currencies, FinanceCheckState.Missing, $"Choose {string.Join(" and ", missing)}.");
    }

    private static FinanceCheckDto Pack(FinanceCompany company, FinancePackKind kind)
    {
        var country = kind == FinancePackKind.Country;
        var code = country ? FinanceCheckCode.CountryPack : FinanceCheckCode.IndustryPack;
        var (key, version) = country ? (company.CountryPack, company.CountryPackVersion) : (company.IndustryPack, company.IndustryPackVersion);
        if (key is null)
            return Check(code, FinanceCheckState.Attention, country ? "No country pack is used. Add the tax accounts yourself." : "No industry pack is used. Add the accounts and choose what each is used for yourself.");
        if (FinancePacks.Latest(key) is { } latest && latest.Version > version)
            return Check(code, FinanceCheckState.Attention, $"{latest.Name} version {latest.Version} is available. This company uses version {version}.");
        var used = FinancePacks.Find(key, version);
        return used?.ReviewedBy is { } reviewer ? Check(code, FinanceCheckState.Ready, $"{used.Name}, version {version}, checked by {reviewer}.")
            : Check(code, FinanceCheckState.Attention, $"{used?.Name ?? key}, version {version}, is not checked by an adviser yet. Ask your accountant to confirm it.");
    }

    private async Task<FinanceCheckDto> AccountUses(FinanceCompany company)
    {
        if (FinancePacks.Find(company.IndustryPack, company.IndustryPackVersion) is not { } pack)
            return Check(FinanceCheckCode.AccountUses, FinanceCheckState.Attention, "Without an industry pack ORYX cannot tell which account uses this company needs.");
        var held = await db.FinanceAccounts.Where(item => item.CompanyId == company.Id && item.Role != null).Select(item => item.Role).ToListAsync();
        var missing = pack.Accounts.Where(item => item.Role is not null && !held.Contains(item.Role)).Select(item => item.Name).ToList();
        return missing.Count == 0 ? Check(FinanceCheckCode.AccountUses, FinanceCheckState.Ready, "Every use this company needs has an account.")
            : Check(FinanceCheckCode.AccountUses, FinanceCheckState.Missing, $"No account is set for: {string.Join(", ", missing)}.");
    }

    private async Task<FinanceCheckDto> PostingRules(FinanceCompany company, DateOnly today)
    {
        var rules = await db.FinancePostingRules.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Status == FinanceDecision.Approved).ToListAsync();
        if (rules.Count == 0)
            return Check(FinanceCheckCode.PostingRules, FinanceCheckState.Attention, "There are no posting rules, so ORYX writes no entry by itself. Apply an industry pack, or prepare the rules.");
        var held = await db.FinanceAccounts.Where(item => item.CompanyId == company.Id && item.Role != null).Select(item => item.Role!.Value).ToListAsync();
        // The versions that apply today or later; an older one is only history.
        var used = rules.GroupBy(item => item.Type).SelectMany(versions =>
        {
            var current = versions.Where(item => item.FromDate <= today).OrderByDescending(item => item.FromDate).ThenByDescending(item => item.Version).FirstOrDefault();
            return versions.Where(item => item == current || item.FromDate > today);
        });
        var missing = used.SelectMany(rule => rule.Lines.Select(line => line.Role).Concat(rule.DifferenceRole is { } role ? [role] : [])).Distinct().Except(held).Except([FinanceAccountRole.NamedAccount]).Order().ToList();
        return missing.Count == 0 ? Check(FinanceCheckCode.PostingRules, FinanceCheckState.Ready, "Every posting rule finds its accounts.")
            : Check(FinanceCheckCode.PostingRules, FinanceCheckState.Missing, $"Posting rules find no account for: {string.Join(", ", missing.Select(role => FinanceEventTypes.Words(role)))}.");
    }

    private async Task<List<FinanceCheckDto>> Banks(Guid companyId, DateOnly today)
    {
        var banks = await db.FinanceBankAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.ClosedAt == null).OrderBy(item => item.Name)
            .Select(item => new { item.Name, Signed = db.FinanceBankReconciliations.Where(row => row.BankAccountId == item.Id && row.Status == FinanceReconciliationStatus.Approved).Max(row => (DateOnly?)row.AsOf) }).ToListAsync();
        if (banks.Count == 0) return [Check(FinanceCheckCode.BankAccounts, FinanceCheckState.Attention, "No bank account is approved, so payments cannot be prepared and statements cannot be brought in.")];
        var most = (await FinancePaymentSetup.Settings(db, companyId)).ReconciledWithinDays;
        var late = banks.Where(item => item.Signed is null || item.Signed < today.AddDays(-most)).Select(item => item.Name).ToList();
        return
        [
            Check(FinanceCheckCode.BankAccounts, FinanceCheckState.Ready, $"{banks.Count} bank {(banks.Count == 1 ? "account is" : "accounts are")} approved."),
            late.Count == 0 ? Check(FinanceCheckCode.BankReconciliation, FinanceCheckState.Ready, $"Every bank account was agreed with its statement in the last {most} days.")
                : Check(FinanceCheckCode.BankReconciliation, FinanceCheckState.Attention, $"Not agreed with a bank statement in the last {most} days: {string.Join(", ", late)}."),
        ];
    }

    /// <summary>Closed accounts count too, because their history is still shown. Equity always has its place.</summary>
    private async Task<FinanceCheckDto> Places(Guid companyId)
    {
        var accounts = (await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Group == null && item.Type != FinanceAccountType.Equity)
            .Select(item => new { item.Number, item.Name }).ToListAsync()).OrderBy(item => item.Number, StringComparer.Ordinal).Select(item => $"{item.Number} {item.Name}").ToList();
        return accounts.Count == 0 ? Check(FinanceCheckCode.StatementGroups, FinanceCheckState.Ready, "Every account has a place in the statements.")
            : Check(FinanceCheckCode.StatementGroups, FinanceCheckState.Attention,
                $"Choose a place in the statements for: {string.Join(", ", accounts.Take(5))}{(accounts.Count > 5 ? $" and {accounts.Count - 5} more" : "")}.");
    }

    private sealed record Duty(Guid UserId, string Name, string Key);

    /// <summary>Which people of the company hold the keys that prepare or approve, by the same rules as CurrentPermissionSet.</summary>
    private Task<List<Duty>> Duties(Guid companyId)
    {
        string[] keys = [PermissionKeys.CanCreateFinanceEntry, PermissionKeys.CanApproveFinanceEntry, PermissionKeys.CanCreateFinanceRate, PermissionKeys.CanApproveFinanceRate];
        return (from member in db.FinanceCompanyMembers
                where member.CompanyId == companyId && !member.User.IsDisabled
                join userRole in db.UserRoles on member.UserId equals userRole.UserId
                join role in db.Roles on userRole.RoleId equals role.Id
                join claim in db.RoleClaims on role.Id equals claim.RoleId
                where claim.ClaimType == AppConstants.Permission && keys.Contains(claim.ClaimValue)
                    && db.PermissionTypes.Any(type => type.RoleClaimId == claim.Id && type.Key == claim.ClaimValue && type.Type != null && type.Type != "")
                select new Duty(member.UserId, member.User.FirstName + " " + member.User.LastName, claim.ClaimValue)).Distinct().ToListAsync();
    }

    private static FinanceCheckDto People(FinanceCheckCode code, string what, List<Duty> duties, string prepareKey, string approveKey)
    {
        var prepare = duties.Where(item => item.Key == prepareKey).DistinctBy(item => item.UserId).ToList();
        var approve = duties.Where(item => item.Key == approveKey).DistinctBy(item => item.UserId).ToList();
        if (prepare.Count == 0 || approve.Count == 0)
            return Check(code, FinanceCheckState.Missing, $"Nobody with access can {(prepare.Count == 0 ? "prepare" : "approve")} {what}.");
        var both = prepare.IntersectBy(approve.Select(item => item.UserId), item => item.UserId).ToList();
        if (prepare.UnionBy(approve, item => item.UserId).Count() < 2)
            return Check(code, FinanceCheckState.Missing, $"Only {both[0].Name} can prepare and approve {what}. A second person is needed, because nobody approves their own work.");
        return both.Count == 0 ? Check(code, FinanceCheckState.Ready, $"Different people prepare and approve {what}.")
            : Check(code, FinanceCheckState.Attention, $"{both.Count} {(both.Count == 1 ? "person" : "people")} can both prepare and approve {what}: {string.Join(", ", both.Select(item => item.Name).Order().Take(5))}{(both.Count > 5 ? " and others" : "")}. ORYX still refuses approval of one's own work.");
    }

    private async Task<FinanceCheckDto> Rates(FinanceCompany company, List<DOMAIN.Entities.Currencies.Currency> foreign, DateOnly today)
    {
        var oldest = today.AddDays(-company.RateMaxAgeDays);
        var missing = new List<string>();
        foreach (var currency in foreign)
            if (!await db.FinanceRates.AnyAsync(item => item.CompanyId == company.Id && item.Status == FinanceDecision.Approved && item.Date <= today && item.Date >= oldest
                    && (item.BaseCurrencyId == currency.Id || item.QuoteCurrencyId == currency.Id)))
                missing.Add(currency.Name);
        return missing.Count == 0
            ? Check(FinanceCheckCode.Rates, FinanceCheckState.Ready, foreign.Count == 0 ? "No exchange rate is needed for the chosen currencies." : "There is an approved exchange rate that can be used today.")
            : Check(FinanceCheckCode.Rates, FinanceCheckState.Missing, $"No approved exchange rate from the last {company.RateMaxAgeDays} days for: {string.Join(", ", missing)}.");
    }
}
