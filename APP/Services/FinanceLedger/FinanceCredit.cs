using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Credit limits of customers, what each owes in total, and the releases that let goods leave for a customer on hold.</summary>
public sealed class FinanceCredit(ApplicationDbContext db, FinanceLedgerService ledger)
{
    internal const string DailyCustomer = "customer:";

    /// <param name="onHold">Only customers on hold.</param>
    public async Task<Result<Paginateable<List<FinanceCreditCustomerDto>>>> Customers(Guid companyId, string searchQuery, bool onHold, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        // Suppliers are parties too, so a name counts only once it was a customer or was given a limit.
        var parties = await db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId && (item.Key.StartsWith(DailyCustomer) || db.FinanceCreditLimits.Any(limit => limit.PartyId == item.Id)
            || db.FinanceEntryLines.Any(line => line.PartyId == item.Id && line.Account.Control == FinanceAccountRole.Customers))).Select(item => new { item.Id, item.Key, item.Name }).ToListAsync();
        var met = parties.Where(item => item.Key.StartsWith(DailyCustomer, StringComparison.Ordinal)).Select(item => item.Key).ToHashSet();
        var people = (await db.Customers.AsNoTracking().IgnoreAutoIncludes().Select(item => new { item.Id, item.Name }).ToListAsync()).Where(item => !met.Contains($"{DailyCustomer}{item.Id}"));
        var all = parties.Select(item => new FinanceCreditCustomerDto { PartyId = item.Id, CustomerId = Daily(item.Key), Name = item.Name }).Concat(people.Select(item => new FinanceCreditCustomerDto { CustomerId = item.Id, Name = item.Name }))
            .Where(item => string.IsNullOrEmpty(search) || item.Name.ToLower().Contains(search)).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.PartyId).ToList();
        if (onHold) { await Fill(companyId, all); all = all.Where(item => item.Exposure.OnHold).ToList(); }
        var answer = FinanceLedgerPages.Of(all, page, pageSize);
        if (!onHold) await Fill(companyId, answer.Data);
        var shown = answer.Data.Select(item => item.PartyId).OfType<Guid>().ToList();
        var waiting = await db.FinanceCreditLimits.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval && shown.Contains(item.PartyId)).Select(item => item.PartyId).ToListAsync();
        foreach (var item in answer.Data) item.LimitWaits = item.PartyId is { } id && waiting.Contains(id);
        return answer;
    }

    internal static Guid? Daily(string key) => key.StartsWith(DailyCustomer, StringComparison.Ordinal) && Guid.TryParse(key[DailyCustomer.Length..], out var id) ? id : null;

    private async Task Fill(Guid companyId, List<FinanceCreditCustomerDto> rows)
    {
        if (rows.Count == 0) return;
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        static string Key(FinanceCreditCustomerDto item) => (item.PartyId ?? item.CustomerId).ToString();
        var found = await new FinanceExposures(db, ledger).Of(company, await FinanceCreditSetup.Rule(db, companyId, FinanceCreditWork.Today), rows.Select(item => (Key(item), item.PartyId, item.CustomerId)).ToList(), FinanceCreditWork.Today);
        foreach (var row in rows) row.Exposure = found[Key(row)].Exposure;
    }

    // ---- Limits ----

    public async Task<Result<Paginateable<List<FinanceCreditLimitDto>>>> Limits(Guid companyId, Guid? partyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceCreditLimits.AsNoTracking().Include(item => item.Party).Include(item => item.Currency).Include(item => item.CreatedBy).Include(item => item.DecidedBy)
            .Where(item => item.CompanyId == companyId && (partyId == null || item.PartyId == partyId) && (status == null || item.Status == status)).OrderBy(item => item.Status).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var parties = rows.Data.Select(item => item.PartyId).Distinct().ToList();
        var today = FinanceCreditWork.Today;
        var now = (await db.FinanceCreditLimits.AsNoTracking().Where(item => item.CompanyId == companyId && parties.Contains(item.PartyId) && item.Status == FinanceDecision.Approved && item.FromDate <= today).ToListAsync())
            .GroupBy(item => item.PartyId).Select(group => FinanceExposures.Newest(group).Id).ToHashSet();
        return FinanceCreditWork.Page(rows, item => new FinanceCreditLimitDto
        {
            PartyId = item.PartyId, Customer = item.Party.Name, FromDate = item.FromDate, Amount = item.Amount, Currency = FinanceCreditWork.Option(item.Currency), Reason = item.Reason, InUse = now.Contains(item.Id),
        }.Signed(item));
    }

    public Task<Result<Guid>> AskLimit(Guid companyId, AskFinanceCreditLimitRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceCreditLimit, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceCreditLimits.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (request.Amount is { } amount && FinanceCreditWork.Amount(amount, true) is { } wrong) return wrong;
            if (request.FromDate < FinanceCreditWork.Today) return Error.Validation("FinanceLedger.FromDate", "Choose today or a later day.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the limit.");
            var party = await Party(companyId, request.PartyId, request.CustomerId, actor);
            if (party is null) return FinanceCreditWork.NoCustomer;
            if (await db.FinanceCreditLimits.AnyAsync(item => item.CompanyId == companyId && item.PartyId == party.Id && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.ChangeWaits", "Another limit of this customer waits for approval. Decide it first.");
            var made = FinanceCreditWork.Asked(new FinanceCreditLimit { RequestId = request.RequestId, PartyId = party.Id, FromDate = request.FromDate, Amount = request.Amount, CurrencyId = request.CurrencyId, Reason = reason }, companyId, actor);
            db.FinanceCreditLimits.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    /// <summary>The customer in the books. One of daily work that finance has not met is added, as posting its first invoice would.</summary>
    private async Task<FinanceParty> Party(Guid companyId, Guid? partyId, Guid? customerId, Guid actor)
    {
        if (partyId is { } id) return await db.FinanceParties.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (customerId is not { } person || await db.Customers.AsNoTracking().IgnoreAutoIncludes().Where(item => item.Id == person).Select(item => item.Name).FirstOrDefaultAsync() is not { } name) return null;
        var key = $"{DailyCustomer}{person}";
        if (await db.FinanceParties.FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Key == key) is { } known) return known;
        var party = new FinanceParty { Id = Guid.NewGuid(), CompanyId = companyId, Key = key, Name = name.Length > 200 ? name[..200] : name, CreatedAt = DateTime.UtcNow, CreatedById = actor };
        db.FinanceParties.Add(party);
        return party;
    }

    public Task<Result<Guid>> DecideLimit(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceCreditLimit : PermissionKeys.CanRejectFinanceCreditLimit, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            var item = await db.FinanceCreditLimits.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.CreditLimit", "The limit was not found.");
            if (FinancePaymentSetup.Undecidable(item.Status, item.CreatedById, decision, reason, actor) is { } refused) return refused;
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    // ---- Releases ----

    public async Task<Result<Paginateable<List<FinanceCreditReleaseDto>>>> Releases(Guid companyId, Guid? partyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceCreditReleases.AsNoTracking().Include(item => item.Party).Include(item => item.Currency).Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.EndedBy)
            .Where(item => item.CompanyId == companyId && (partyId == null || item.PartyId == partyId) && (status == null || item.Status == status)).OrderBy(item => item.Status).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var switches = await db.FinanceSettingChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.Key == FinanceCreditWork.Release && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.DecidedAt)
            .Select(item => new { item.DecidedAt, item.Value }).ToListAsync();
        return FinanceCreditWork.Page(rows, item => new FinanceCreditReleaseDto
        {
            PartyId = item.PartyId, Customer = item.Party.Name, UntilDate = item.UntilDate, UpTo = item.UpTo, Currency = FinanceCreditWork.Option(item.Currency), Reason = item.Reason, EndedAt = item.EndedAt, EndedBy = FinanceCreditWork.Name(item.EndedBy), EndReason = item.EndReason,
            InUse = item.Status == FinanceDecision.Approved && item.EndedAt is null && item.UntilDate >= FinanceCreditWork.Today, OwnMayApprove = switches.FirstOrDefault(change => change.DecidedAt <= item.CreatedAt)?.Value == FinanceSetting.Off,
        }.Signed(item));
    }

    public Task<Result<Guid>> AskRelease(Guid companyId, AskFinanceCreditReleaseRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceCreditRelease, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceCreditReleases.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (request.UntilDate < FinanceCreditWork.Today || request.UntilDate > FinanceCreditWork.Today.AddYears(1)) return Error.Validation("FinanceLedger.ReleaseUntil", "Choose the last day, from today to a year ahead.");
            if (request.UpTo is { } most && FinanceCreditWork.Amount(most) is { } wrong) return wrong;
            if (request.UpTo is not null && (request.CurrencyId is not { } currency || !await db.Currencies.AnyAsync(item => item.Id == currency))) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the amount.");
            if (!await db.FinanceParties.AnyAsync(item => item.Id == request.PartyId && item.CompanyId == companyId)) return FinanceCreditWork.NoCustomer;
            if (await db.FinanceCreditReleases.AnyAsync(item => item.CompanyId == companyId && item.PartyId == request.PartyId && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.ChangeWaits", "Another release of this customer waits for approval. Decide it first.");
            var made = FinanceCreditWork.Asked(new FinanceCreditRelease { RequestId = request.RequestId, PartyId = request.PartyId, UntilDate = request.UntilDate, UpTo = request.UpTo, CurrencyId = request.UpTo is null ? null : request.CurrencyId, Reason = reason }, companyId, actor);
            db.FinanceCreditReleases.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> DecideRelease(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceCreditRelease : PermissionKeys.CanRejectFinanceCreditRelease, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } wrong) return wrong;
            var item = await db.FinanceCreditReleases.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return NoRelease;
            if (item.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This is already decided.");
            if (decision == FinanceDecision.Approved && item.UntilDate < FinanceCreditWork.Today) return Error.Conflict("FinanceLedger.ReleaseUntil", "Its last day has passed. Reject it and ask for a new one.");
            if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceCreditWork.Release, item.CreatedById, actor, item.CreatedAt, "Another person must approve a release you asked for.") is { } own) return own;
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    public Task<Result<Guid>> EndRelease(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEndFinanceCreditRelease, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var item = await db.FinanceCreditReleases.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return NoRelease;
            if (item.Status != FinanceDecision.Approved || item.EndedAt is not null) return Error.Conflict("FinanceLedger.Release", "Only a release in use can be ended.");
            (item.EndedAt, item.EndedById, item.EndReason) = (DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return item.Id;
        });

    private static readonly Error NoRelease = Error.NotFound("FinanceLedger.Release", "The release was not found.");

    /// <summary>Deliveries that met a hold, newest first.</summary>
    public async Task<Result<Paginateable<List<FinanceCreditCheckDto>>>> Checks(Guid companyId, FinanceCreditOutcome? outcome, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceCreditChecks.AsNoTracking().Where(item => item.CompanyId == companyId && (outcome == null || item.Outcome == outcome)).OrderByDescending(item => item.CheckedAt).ThenBy(item => item.Id)
            .Select(item => new FinanceCreditCheckDto { Id = item.Id, PartyId = item.PartyId, Customer = item.Customer, Document = item.Document, CheckedAt = item.CheckedAt, Outcome = item.Outcome, Detail = item.Detail }), page, pageSize);
    }
}
