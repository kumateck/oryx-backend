using System.Linq.Expressions;
using APP.Utils;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Companies, the people allowed into them, accounts and exchange rates. See docs/finance-ledger.md.</summary>
public sealed class FinanceLedgerSetupService(ApplicationDbContext db)
{
    internal static readonly Error NoAccount = Error.NotFound("FinanceLedger.Account", "The account was not found.");
    private static readonly Error AccountClosed = Error.Conflict("FinanceLedger.AccountClosed", "This account is closed.");
    private static readonly Error AccountChanged = Error.Conflict("FinanceLedger.Changed", "This account changed while you were working. Refresh and try again.");

    /// <summary>An account as people see it. Equity has only one place in the statements, so an older account shows it too.</summary>
    internal static readonly Expression<Func<FinanceAccount, FinanceAccountDto>> AccountRow = item => new FinanceAccountDto
    {
        Id = item.Id, Number = item.Number, Name = item.Name, Type = item.Type, Role = item.Role, Control = item.Control, NeedsCostCentre = item.NeedsCostCentre, IsClosed = item.ClosedAt != null, Version = item.Version,
        Group = item.Type == FinanceAccountType.Equity ? FinanceStatementGroup.Equity : item.Group,
    };

    public async Task<List<FinanceCompanyDto>> Companies(Guid actor)
    {
        var companies = await db.FinanceCompanies.AsNoTracking().Where(item => item.Members.Any(member => member.UserId == actor))
            .Include(item => item.LedgerCurrency).Include(item => item.InvoiceCurrency).Include(item => item.TaxCurrency).Include(item => item.Periods)
            .OrderBy(item => item.LegalName).ToListAsync();
        var ids = companies.Select(item => item.Id).ToList();
        var moved = await db.FinanceCompanies.Where(item => ids.Contains(item.Id) && db.FinanceStockMoves.Any(move => move.CompanyId == item.Id)).Select(item => item.Id).ToListAsync();
        return companies.Select(item => new FinanceCompanyDto
        {
            Id = item.Id, LegalName = item.LegalName, Kind = item.Kind, LedgerDecimals = item.LedgerDecimals, RateMaxAgeDays = item.RateMaxAgeDays,
            StockCostMethod = item.StockCostMethod, StockCostMethodFixed = moved.Contains(item.Id),
            LedgerCurrency = Option(item.LedgerCurrency), InvoiceCurrency = Option(item.InvoiceCurrency), TaxCurrency = Option(item.TaxCurrency),
            Address = item.Address, TaxNumber = item.TaxNumber, CountryPack = item.CountryPack, CountryPackVersion = item.CountryPackVersion,
            IndustryPack = item.IndustryPack, IndustryPackVersion = item.IndustryPackVersion, Version = item.Version,
            FirstDate = item.Periods.Min(period => period.StartDate), LastDate = item.Periods.Max(period => period.EndDate),
            Periods = item.Periods.OrderBy(period => period.StartDate).Select(period => new FinancePeriodDto
            {
                Id = period.Id, Year = period.Year, Number = period.Number, StartDate = period.StartDate, EndDate = period.EndDate, Status = period.Status,
            }).ToList(),
        }).ToList();
    }

    private static FinanceOptionDto Option(Currency currency) =>
        currency is null ? null : new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol };

    public Task<List<FinanceOptionDto>> Currencies() => db.Currencies.AsNoTracking().OrderBy(item => item.Name)
        .Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToListAsync();

    public Task<Result<Guid>> CreateCompany(CreateFinanceCompanyRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceCompany, actor, null, async () =>
        {
            var name = request.LegalName?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 200)
                return Error.Validation("FinanceLedger.CompanyName", "Enter the company's legal name, within 200 characters.");
            if (request.Kind != FinanceCompanyKind.Practice)
                return Error.Validation("FinanceLedger.Kind", "Official books are not available yet. Create a practice company.");
            if (request.YearStart.Day != 1 || request.YearStart.Year is < 2000 or > 2100)
                return Error.Validation("FinanceLedger.YearStart", "The financial year starts on the first day of a month.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.LedgerCurrencyId))
                return Error.Validation("FinanceLedger.Currency", "Choose the currency the books are kept in.");
            if (await db.FinanceCompanies.AnyAsync(item => item.LegalName == name))
                return Error.Conflict("FinanceLedger.CompanyName", "A company with this name already exists.");
            var packs = new List<FinancePackDto>();
            foreach (var (key, kind) in new[] { (request.CountryPack, FinancePackKind.Country), (request.IndustryPack, FinancePackKind.Industry) })
            {
                if (string.IsNullOrEmpty(key)) continue;
                if (FinancePacks.Latest(key) is not { } pack || pack.Kind != kind) return FinancePacks.Unknown;
                packs.Add(pack);
            }
            var now = DateTime.UtcNow;
            var company = new FinanceCompany
            {
                Id = Guid.NewGuid(), LegalName = name, Kind = request.Kind, LedgerCurrencyId = request.LedgerCurrencyId, CreatedAt = now, CreatedById = actor,
            };
            company.Members.Add(new FinanceCompanyMember { Id = Guid.NewGuid(), UserId = actor, CreatedAt = now, CreatedById = actor });
            for (var month = 0; month < 12; month++)
            {
                var start = request.YearStart.AddMonths(month);
                company.Periods.Add(new FinancePeriod
                {
                    Id = Guid.NewGuid(), Year = request.YearStart.Year, Number = month + 1, StartDate = start, EndDate = start.AddMonths(1).AddDays(-1),
                });
            }
            db.FinanceCompanies.Add(company);
            foreach (var pack in packs)
            {
                FinancePacks.Record(company, pack);
                db.FinanceAccounts.AddRange(pack.Accounts.Select(item => FinancePacks.Account(company.Id, item, actor)));
                db.FinancePostingRules.AddRange(FinancePostingRules.FromPack(company.Id, pack, request.YearStart, actor));
                // Tax codes wait for a second person, also in a practice company.
                db.FinanceTaxCodes.AddRange((pack.Tax?.Codes ?? []).Select(item => FinanceTaxCodes.Made(company.Id, pack, item, actor)));
            }
            await db.SaveChangesAsync();
            return company.Id;
        });

    /// <summary>People who can be given access, with those who have it first.</summary>
    public async Task<Result<List<FinanceMemberDto>>> Members(Guid companyId, string searchQuery, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var people = db.Users.AsNoTracking().Select(user => new
        {
            user.Id, user.FirstName, user.LastName, user.IsDisabled,
            IsMember = db.FinanceCompanyMembers.Any(member => member.CompanyId == companyId && member.UserId == user.Id),
        });
        people = string.IsNullOrEmpty(search)
            ? people.Where(user => user.IsMember || !user.IsDisabled)
            : people.Where(user => user.IsMember || !user.IsDisabled && (user.FirstName + " " + user.LastName).ToLower().Contains(search));
        return await people.OrderByDescending(user => user.IsMember).ThenBy(user => user.FirstName).ThenBy(user => user.LastName).Take(200)
            .Select(user => new FinanceMemberDto { UserId = user.Id, Name = user.FirstName + " " + user.LastName, IsMember = user.IsMember }).ToListAsync();
    }

    public Task<Result<int>> SetMembers(Guid companyId, SetFinanceMembersRequest request, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanAssignFinanceCompanyAccess, actor, companyId, async () =>
        {
            var wanted = (request.UserIds ?? []).ToHashSet();
            if (!wanted.Contains(actor)) return Error.Validation("FinanceLedger.Members", "You cannot remove your own access. Ask another person who may assign access.");
            var current = await db.FinanceCompanyMembers.Where(item => item.CompanyId == companyId).ToListAsync();
            var added = wanted.Except(current.Select(item => item.UserId)).ToList();
            if (await db.Users.CountAsync(user => added.Contains(user.Id) && !user.IsDisabled) != added.Count)
                return Error.Validation("FinanceLedger.Members", "A chosen person no longer has an active account.");
            db.FinanceCompanyMembers.RemoveRange(current.Where(item => !wanted.Contains(item.UserId)));
            db.FinanceCompanyMembers.AddRange(added.Select(user => new FinanceCompanyMember
            {
                Id = Guid.NewGuid(), CompanyId = companyId, UserId = user, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            }));
            await db.SaveChangesAsync();
            return wanted.Count;
        });

    public async Task<Result<List<FinanceAccountDto>>> Accounts(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Number)
            .Select(AccountRow).ToListAsync();
    }

    public Task<Result<Guid>> CreateAccount(Guid companyId, CreateFinanceAccountRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceAccount, actor, companyId, async () =>
        {
            var number = request.Number?.Trim();
            if (string.IsNullOrEmpty(number) || number.Length > 20 || !number.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '.'))
                return Error.Validation("FinanceLedger.AccountNumber", "Enter an account number of up to 20 letters, digits, dots or dashes.");
            if (!AccountName(request.Name, out var name)) return NameNeeded;
            if (!Enum.IsDefined(request.Type)) return Error.Validation("FinanceLedger.AccountType", "Choose the account type.");
            var place = request.Group ?? (request.Type == FinanceAccountType.Equity ? FinanceStatementGroup.Equity : null);
            if (FinanceStatementGroups.Refused(request.Type, place) is { } refused) return refused;
            if (await db.FinanceAccounts.AnyAsync(item => item.CompanyId == companyId && item.Number == number))
                return Error.Conflict("FinanceLedger.AccountNumber", $"Account {number} already exists.");
            var account = new FinanceAccount
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Number = number, Name = name, Type = request.Type, Group = place, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceAccounts.Add(account);
            await db.SaveChangesAsync();
            return account.Id;
        });

    /// <summary>Changes the name and, when one is given, the place in the statements. A closed account keeps its name, but its history can still be placed.</summary>
    public Task<Result<Guid>> RenameAccount(Guid companyId, Guid id, EditFinanceAccountRequest request, Guid actor) =>
        ChangeAccount(PermissionKeys.CanEditFinanceAccount, companyId, id, request.Version, actor, account =>
        {
            if (!AccountName(request.Name, out var name)) return Task.FromResult(NameNeeded);
            if (account.ClosedAt is not null && name != account.Name) return Task.FromResult(AccountClosed);
            if (FinanceStatementGroups.Refused(account.Type, request.Group) is { } refused) return Task.FromResult(refused);
            (account.Name, account.Group, account.NeedsCostCentre) = (name, request.Group ?? account.Group, request.NeedsCostCentre ?? account.NeedsCostCentre);
            return Task.FromResult<Error>(null);
        }, closedToo: true);

    public Task<Result<Guid>> SetAccountRole(Guid companyId, Guid id, SetFinanceAccountRoleRequest request, Guid actor) =>
        ChangeAccount(PermissionKeys.CanEditFinanceAccountRoles, companyId, id, request.Version, actor, async account =>
        {
            if (request.Role is { } role && !Enum.IsDefined(role) || request.Role == FinanceAccountRole.NamedAccount) return Error.Validation("FinanceLedger.Role", "Choose what the account is used for.");
            var holder = await db.FinanceAccounts.Where(item => item.CompanyId == companyId && item.Id != id && item.Role != null && item.Role == request.Role)
                .Select(item => item.Number + " " + item.Name).FirstOrDefaultAsync();
            if (holder is not null) return Error.Conflict("FinanceLedger.Role", $"{holder} already has this use. Clear it there first.");
            if (request.Role is not (null or FinanceAccountRole.Bank) && await FinanceBankAccounts.Linked(db, id) is { } linked) return linked;
            var used = await db.FinanceEntryLines.AnyAsync(item => item.AccountId == id && item.Entry.Status != FinanceEntryStatus.Rejected);
            var control = FinanceMatching.Holds(request.Role) ? request.Role : used ? account.Control : null;
            if (used && account.Control is { } held && control != held)
                return Error.Conflict("FinanceLedger.Role", $"This account already holds balances of {FinanceEventTypes.Words(held)}. Choose or create another account for this use.");
            var stock = FinanceStockCosting.Holds(request.Role) ? request.Role : used ? account.Stock : null;
            if (used && account.Stock is { } kept && stock != kept)
                return Error.Conflict("FinanceLedger.Role", $"This account already holds {FinanceEventTypes.Words(kept)}. Choose or create another account for this use.");
            if (await FinanceAssetLedger.RoleRefused(db, account, request.Role) is { } behind) return behind;
            var register = FinanceExpensePosting.Holds(request.Role) ? request.Role : used ? account.Register : null;
            if (used && account.Register is { } listed && register != listed)
                return Error.Conflict("FinanceLedger.Role", $"This account already holds {FinanceEventTypes.Words(listed)}. Choose or create another account for this use.");
            var between = FinanceGroupAccess.Holds(request.Role) ? request.Role : used ? account.Internal : null;
            if (used && account.Internal is { } shared && between != shared)
                return Error.Conflict("FinanceLedger.Role", $"This account already holds balances for {FinanceEventTypes.Words(shared)}. Choose or create another account for this use.");
            var funding = FinanceFundingLedger.Holds(request.Role) ? request.Role : used ? account.Funding : null;
            if (used && account.Funding is { } lent && funding != lent)
                return Error.Conflict("FinanceLedger.Role", $"This account already holds {FinanceEventTypes.Words(lent)}. Choose or create another account for this use.");
            (account.Role, account.Control, account.Stock, account.Register, account.Internal, account.Funding) = (request.Role, control, stock, register, between, funding);
            return null;
        });

    /// <summary>A closed account takes no new entries. It keeps its history and is never deleted.</summary>
    public Task<Result<Guid>> CloseAccount(Guid companyId, Guid id, CloseFinanceAccountRequest request, Guid actor) =>
        ChangeAccount(PermissionKeys.CanCloseFinanceAccount, companyId, id, request.Version, actor, async account =>
        {
            if (await FinanceBankAccounts.Linked(db, id) is { } linked) return linked;
            var lines = db.FinanceEntryLines.Where(item => item.AccountId == id);
            if (await lines.AnyAsync(item => item.Entry.Status == FinanceEntryStatus.AwaitingApproval))
                return Error.Conflict("FinanceLedger.AccountWaiting", "An entry waiting for approval uses this account. Decide it first.");
            if (await lines.Where(item => item.Entry.Status == FinanceEntryStatus.Posted).SumAsync(item => item.Debit - item.Credit) != 0)
                return Error.Conflict("FinanceLedger.AccountBalance", "This account still has a balance. Move the balance first.");
            if (await FinanceAssetLedger.RoleRefused(db, account, null) is { } behind) return behind;
            (account.ClosedAt, account.ClosedById, account.Role) = (DateTime.UtcNow, actor, null);
            return null;
        });

    private static readonly Error NameNeeded = Error.Validation("FinanceLedger.AccountName", "Enter the account name, within 200 characters.");

    private static bool AccountName(string value, out string name)
    {
        name = value?.Trim();
        return !string.IsNullOrEmpty(name) && name.Length <= 200;
    }

    private Task<Result<Guid>> ChangeAccount(string key, Guid companyId, Guid id, int version, Guid actor, Func<FinanceAccount, Task<Error>> change, bool closedToo = false) =>
        FinanceLedgerWork.Write<Guid>(db, key, actor, companyId, async () =>
        {
            var account = await db.FinanceAccounts.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (account is null) return NoAccount;
            if (account.Version != version) return AccountChanged;
            if (account.ClosedAt is not null && !closedToo) return AccountClosed;
            var refused = await change(account);
            if (refused is not null) return refused;
            account.Version++; account.UpdatedAt = DateTime.UtcNow; account.UpdatedById = actor;
            await db.SaveChangesAsync();
            await FinanceEvents.TryWaitingNow(db, companyId);
            return account.Id;
        });

    public async Task<Result<Paginateable<List<FinanceRateDto>>>> Rates(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rates = db.FinanceRates.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status))
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new FinanceRateDto
            {
                Id = item.Id, Rate = item.Rate, Date = item.Date, Source = item.Source, Status = item.Status, CreatedById = item.CreatedById,
                BaseCurrency = new FinanceOptionDto { Id = item.BaseCurrency.Id, Name = item.BaseCurrency.Name, Symbol = item.BaseCurrency.Symbol },
                QuoteCurrency = new FinanceOptionDto { Id = item.QuoteCurrency.Id, Name = item.QuoteCurrency.Name, Symbol = item.QuoteCurrency.Symbol },
                OwnMayApprove = db.FinanceSettingChanges.Where(change => change.CompanyId == companyId && change.Key == FinanceSecondPerson.Rate && change.Status == FinanceDecision.Approved && change.DecidedAt <= item.CreatedAt)
                    .OrderByDescending(change => change.DecidedAt).Select(change => change.Value).FirstOrDefault() == FinanceSetting.Off,
                CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, DecisionReason = item.DecisionReason,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName,
            });
        return await FinanceLedgerPages.Of(rates, page, pageSize);
    }

    public Task<Result<Guid>> CreateRate(Guid companyId, CreateFinanceRateRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceRate, actor, companyId, async () =>
        {
            var source = request.Source?.Trim();
            if (string.IsNullOrEmpty(source) || source.Length > 200)
                return Error.Validation("FinanceLedger.RateSource", "Say where the rate comes from, within 200 characters.");
            if (request.Rate <= 0 || request.Rate > 1_000_000_000 || decimal.Round(request.Rate, 10) != request.Rate)
                return Error.Validation("FinanceLedger.Rate", "Enter a rate above zero with at most 10 decimals.");
            var ledger = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerCurrencyId).SingleAsync();
            if (request.BaseCurrencyId == request.QuoteCurrencyId || (request.BaseCurrencyId != ledger && request.QuoteCurrencyId != ledger))
                return Error.Validation("FinanceLedger.RateCurrencies", "A rate is between the ledger currency and one other currency.");
            if (await db.Currencies.CountAsync(item => item.Id == request.BaseCurrencyId || item.Id == request.QuoteCurrencyId) != 2)
                return Error.Validation("FinanceLedger.RateCurrencies", "Choose two currencies from the list.");
            // Either way round is the same pair: two live rates for one day would leave the entry to guess.
            if (await db.FinanceRates.AnyAsync(item => item.CompanyId == companyId && item.Date == request.Date && item.Status != FinanceDecision.Rejected
                    && (item.BaseCurrencyId == request.BaseCurrencyId && item.QuoteCurrencyId == request.QuoteCurrencyId
                        || item.BaseCurrencyId == request.QuoteCurrencyId && item.QuoteCurrencyId == request.BaseCurrencyId)))
                return Error.Conflict("FinanceLedger.RateDay", "There is already a rate for these currencies on this day.");
            var rate = new FinanceRate
            {
                Id = Guid.NewGuid(), CompanyId = companyId, BaseCurrencyId = request.BaseCurrencyId, QuoteCurrencyId = request.QuoteCurrencyId,
                Rate = request.Rate, Date = request.Date, Source = source, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceRates.Add(rate);
            await db.SaveChangesAsync();
            return rate.Id;
        });

    public Task<Result<Guid>> DecideRate(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceRate : PermissionKeys.CanRejectFinanceRate,
            actor, companyId, async () =>
            {
                var reason = request?.Reason?.Trim();
                if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
                var rate = await db.FinanceRates.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
                if (rate is null) return Error.NotFound("FinanceLedger.Rate", "The rate was not found.");
                if (rate.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This rate is already decided.");
                if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.Rate, rate.CreatedById, actor, rate.CreatedAt, "Another person must approve a rate you entered.") is { } own) return own;
                (rate.Status, rate.DecidedAt, rate.DecidedById, rate.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
                await db.SaveChangesAsync();
                if (decision == FinanceDecision.Approved) await FinanceEvents.TryWaitingNow(db, companyId);
                return rate.Id;
            });
}
