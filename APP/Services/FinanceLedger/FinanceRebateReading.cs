using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What the rebate pages show. Nothing here changes a record.</summary>
public sealed partial class FinanceRebates
{
    public async Task<Result<Paginateable<List<FinanceRebateRowDto>>>> List(Guid companyId, DateOnly asOf, FinanceDecision? status, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var rows = db.FinanceRebateAgreements.AsNoTracking().Include(item => item.Party).Include(item => item.Currency).Where(item => item.CompanyId == companyId && (status == null || item.Status == status));
        if (!string.IsNullOrEmpty(search)) rows = rows.Where(item => item.Name.ToLower().Contains(search) || item.Reference.ToLower().Contains(search) || item.Party.Name.ToLower().Contains(search));
        var found = await FinanceLedgerPages.Of(rows.OrderByDescending(item => item.EndDate).ThenBy(item => item.Name).ThenBy(item => item.Id), page, pageSize);
        var decimals = await Decimals(companyId);
        var data = new List<FinanceRebateRowDto>();
        foreach (var item in found.Data)
        {
            var row = new FinanceRebateRowDto
            {
                Id = item.Id, Name = item.Name, Reference = item.Reference, Supplier = item.Party.Name, StartDate = item.StartDate, LastDay = item.LastDay, Status = item.Status, Ended = item.EndedOn is not null, Currency = Option(item),
            };
            if (item.Status == FinanceDecision.Approved)
            {
                var facts = (await Facts(companyId, item.Id)).Where(fact => fact.Live).ToList();
                var worked = Work(item, await Purchases(item, asOf), null, decimals);
                row.Earned = worked.IsSuccess ? worked.Value.Total : 0;
                (row.Recorded, row.Claimed) = Balances(facts);
                row.ChangeWaiting = await db.FinanceRebateChanges.AnyAsync(change => change.AgreementId == item.Id && change.Status == FinanceDecision.AwaitingApproval);
            }
            data.Add(row);
        }
        return new Paginateable<List<FinanceRebateRowDto>>
        {
            Data = data, PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    private static FinanceOptionDto Option(FinanceRebateAgreement item) => new() { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol };

    /// <summary>What postings leave on the two accounts, in the currency of the agreement.</summary>
    private static (decimal Recorded, decimal Claims) Balances(IReadOnlyCollection<Fact> facts)
    {
        decimal Of(FinanceEventType type) => facts.Where(fact => fact.Type == type).Sum(fact => fact.Amount);
        var (claimed, reduced) = (Of(FinanceEventType.SupplierRebateClaimed), Of(FinanceEventType.SupplierRebateReduced));
        return (Of(FinanceEventType.SupplierRebateRecorded) + reduced - claimed, claimed - reduced - Of(FinanceEventType.SupplierRebateCredited));
    }

    public async Task<Result<FinanceRebateDto>> Get(Guid companyId, Guid id, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var item = await db.FinanceRebateAgreements.AsNoTracking().Include(row => row.Party).Include(row => row.Currency).Include(row => row.CreatedBy).Include(row => row.DecidedBy).Include(row => row.EndedBy)
            .FirstOrDefaultAsync(row => row.Id == id && row.CompanyId == companyId);
        if (item is null) return NoAgreement;
        var facts = await Facts(companyId, id);
        return new FinanceRebateDto
        {
            Id = item.Id, Name = item.Name, Reference = item.Reference, PartyId = item.PartyId, Supplier = item.Party.Name, StartDate = item.StartDate, EndDate = item.EndDate, Currency = Option(item), Items = item.Items, Unit = item.Unit,
            Measure = item.Measure, Reward = item.Reward, Scope = item.Scope, GrowthBase = item.GrowthBase, ClaimDays = item.ClaimDays, CreditDays = item.CreditDays, Notes = item.Notes, Status = item.Status,
            OwnMayApprove = !await FinanceSecondPerson.Needed(db, companyId, FinanceRebateSettings.Agreement, item.CreatedAt),
            CreatedById = item.CreatedById, CreatedBy = Name(item.CreatedBy), DecidedBy = Name(item.DecidedBy), DecisionReason = item.DecisionReason, EndedOn = item.EndedOn, EndedBy = Name(item.EndedBy), EndReason = item.EndReason,
            Progress = await Progress(item, asOf), Changes = await Changes(companyId, id, facts), Claims = await Claims(companyId, id, facts, asOf),
        };
    }

    private static string Name(DOMAIN.Entities.Users.User person) => person is null ? null : $"{person.FirstName} {person.LastName}";

    private async Task<FinanceRebateProgressDto> Progress(FinanceRebateAgreement item, DateOnly asOf)
    {
        var decimals = await Decimals(item.CompanyId);
        var purchases = await Purchases(item, asOf);
        var state = await State(item);
        var byValue = item.Measure == FinanceRebateMeasure.Value;
        var worked = Work(item, purchases, null, decimals);
        var (counted, earned) = worked.IsSuccess ? (worked.Value.Counted, worked.Value.Total) : (0m, 0m);
        // Goods that wait or were refused are shown in the measure of the steps: a quantity, or what they cost.
        decimal Sized(Func<Purchase, decimal> part) => byValue ? purchases.Sum(row => Math.Round(FinanceStockCosting.Share(row.Cost, part(row), row.Received), decimals, MidpointRounding.AwayFromZero)) : purchases.Sum(part);
        var progress = new FinanceRebateProgressDto
        {
            AsOf = asOf, Counted = counted, CountedValue = purchases.Sum(row => row.Value), Received = Sized(row => row.Received), WaitingForQuality = Sized(row => row.Waiting), Rejected = Sized(row => row.Rejected), Earned = earned,
            Steps = item.Steps.Select(step => new FinanceRebateStepDto { From = step.From, Needed = FinanceRebateTerms.Needed(item, step), Reward = step.Reward, Reached = counted > 0 && FinanceRebateTerms.Needed(item, step) <= counted }).ToList(),
            RecordedTotal = state.RecordedTotal, Recorded = state.Open, ClaimedTotal = state.ClaimedTotal, ClaimBy = item.LastDay.AddDays(item.ClaimDays), Problem = worked.IsFailure ? worked.Error.Description : null,
            Claimable = Math.Max(0, Math.Min(Math.Min(earned, state.RecordedTotal) - state.ClaimedTotal, state.Open)),
            ClaimsOpen = Balances((await Facts(item.CompanyId, item.Id)).Where(fact => fact.Live).ToList()).Claims,
        };
        decimal bought = item.Reward == FinanceRebateReward.Percentage ? progress.CountedValue : purchases.Sum(row => row.Counted);
        decimal On(decimal total) => counted <= 0 ? 0 : FinanceRebateTerms.Rebate(item, total, FinanceStockCosting.Share(bought, total, counted), decimals);
        int days = item.LastDay.DayNumber - item.StartDate.DayNumber + 1, passed = Math.Min(asOf.DayNumber, item.LastDay.DayNumber) - item.StartDate.DayNumber + 1;
        progress.ForecastTotal = passed <= 0 || days <= 0 ? 0 : Math.Round(FinanceStockCosting.Share(counted, days, passed), decimals, MidpointRounding.AwayFromZero);
        progress.ForecastRebate = On(progress.ForecastTotal);
        if (asOf <= item.LastDay && progress.Steps.FirstOrDefault(step => !step.Reached) is { } next)
            progress.Next = new() { Needed = next.Needed, Missing = next.Needed - counted, Reward = next.Reward, Rebate = On(next.Needed), Forecast = progress.ForecastTotal >= next.Needed };
        return progress;
    }

    private async Task<List<FinanceRebateChangeDto>> Changes(Guid companyId, Guid id, List<Fact> facts)
    {
        var changes = await db.FinanceRebateChanges.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.Claim)
            .Where(item => item.CompanyId == companyId && item.AgreementId == id).OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ToListAsync();
        var entries = facts.Where(fact => fact.Type == FinanceEventType.SupplierRebateRecorded).Select(fact => fact.Entry.Id).ToList();
        var places = await db.FinanceStockMoves.AsNoTracking().Where(move => entries.Contains(move.EntryId)).GroupBy(move => new { move.EntryId, move.Place })
            .Select(group => new { group.Key.EntryId, group.Key.Place, Value = group.Sum(move => move.Value) }).ToListAsync();
        List<Guid> free = [];
        foreach (var item in changes.Where(item => item.Status == FinanceDecision.AwaitingApproval))
            if (!await FinanceSecondPerson.Needed(db, companyId, FinanceRebateSettings.Of(item.Kind), item.CreatedAt)) free.Add(item.Id);
        return changes.Select(item =>
        {
            var mine = facts.Where(fact => fact.Key == ChangeKey(item, true) || fact.Key == ChangeKey(item, false) || fact.Key == ReducedKey(item) || fact.Key == ExtraKey(item)).ToList();
            return new FinanceRebateChangeDto
            {
                Id = item.Id, Kind = item.Kind, ClaimId = item.ClaimId, Claim = item.Claim?.Document, Date = item.Date, Counted = item.Counted, ExpectedTotal = item.ExpectedTotal, Total = item.Total, Amount = item.Amount, Reason = item.Reason,
                Status = item.Status, CreatedById = item.CreatedById, OwnMayApprove = free.Contains(item.Id), CreatedBy = Name(item.CreatedBy), DecidedBy = Name(item.DecidedBy), DecisionReason = item.DecisionReason,
                Reversed = mine.Any(fact => !fact.Live), Entries = mine.Select(fact => fact.Entry).ToList(),
                Places = places.Where(place => mine.Any(fact => fact.Entry.Id == place.EntryId)).GroupBy(place => place.Place).Select(group => new FinanceRebatePlaceDto { Place = group.Key, Value = group.Sum(place => place.Value) })
                    .Where(place => place.Value != 0).OrderBy(place => place.Place).ToList(),
            };
        }).ToList();
    }

    private async Task<List<FinanceRebateClaimDto>> Claims(Guid companyId, Guid id, List<Fact> facts, DateOnly asOf)
    {
        var claims = await db.FinanceRebateClaims.AsNoTracking().Include(item => item.CreatedBy).Where(item => item.CompanyId == companyId && item.AgreementId == id).OrderByDescending(item => item.Number).ToListAsync();
        var credits = await db.FinanceRebateCredits.AsNoTracking().Include(item => item.CreatedBy).Where(item => item.CompanyId == companyId && item.Claim.AgreementId == id).OrderBy(item => item.Date).ThenBy(item => item.CreatedAt).ToListAsync();
        var differences = await db.FinanceRebateChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.AgreementId == id && item.ClaimId != null && item.Status == FinanceDecision.Approved).ToListAsync();
        var answer = new List<FinanceRebateClaimDto>();
        foreach (var claim in claims)
        {
            var issued = facts.Single(fact => fact.Key == ClaimKey(claim));
            var given = credits.Where(credit => credit.ClaimId == claim.Id).Select(credit => (Credit: credit, Fact: facts.Single(fact => fact.Key == CreditKey(id, credit.Id)))).ToList();
            var mine = differences.Where(item => item.ClaimId == claim.Id).ToList();
            decimal Live(Func<FinanceRebateChange, string> key) => mine.Sum(item => facts.Where(fact => fact.Live && fact.Key == key(item)).Sum(fact => fact.Amount));
            var open = await ClaimOpen(companyId, claim, facts);
            answer.Add(new()
            {
                Id = claim.Id, Document = claim.Document, Date = claim.Date, DueDate = claim.DueDate, Amount = claim.Amount, Note = claim.Note, CreatedBy = Name(claim.CreatedBy), Reversed = !issued.Live, Entry = issued.Entry,
                Extra = Live(ExtraKey), WrittenOff = Live(ReducedKey), Credited = given.Where(item => item.Fact.Live).Sum(item => item.Credit.Amount), Open = open,
                DaysLate = open > 0 ? Math.Max(0, asOf.DayNumber - claim.DueDate.DayNumber) : 0,
                Credits = given.Select(item => new FinanceRebateCreditDto { Id = item.Credit.Id, Date = item.Credit.Date, Document = item.Credit.Document, Amount = item.Credit.Amount, CreatedBy = Name(item.Credit.CreatedBy), Reversed = !item.Fact.Live, Entry = item.Fact.Entry }).ToList(),
            });
        }
        return answer;
    }

    /// <summary>The received batches behind the figure, each once.</summary>
    public async Task<Result<Paginateable<List<FinanceRebatePurchaseDto>>>> PurchaseList(Guid companyId, Guid id, DateOnly asOf, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var agreement = await db.FinanceRebateAgreements.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (agreement is null) return NoAgreement;
        var recorded = (await State(agreement)).Recorded;
        var shown = new HashSet<Guid>();
        return Paged((await Purchases(agreement, asOf)).Select(item => new FinanceRebatePurchaseDto
        {
            BatchId = item.LotId, Batch = item.Number, Item = item.Item, Unit = item.Unit, Date = item.Date, Reference = item.Reference, Entry = item.Entry, Received = item.Received, WaitingForQuality = item.Waiting, Rejected = item.Rejected,
            Counted = item.Counted, Value = item.Value, Problem = item.Problem, Recorded = shown.Add(item.LotId) ? recorded.GetValueOrDefault(item.LotId).Amount : 0,
        }).ToList(), page, pageSize);
    }

    private static Paginateable<List<T>> Paged<T>(List<T> rows, int page, int pageSize)
    {
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var pages = (int)Math.Ceiling(rows.Count / (double)pageSize);
        return new()
        {
            Data = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), PageIndex = page, PageCount = pages, TotalRecordCount = rows.Count, NumberOfPagesToShow = Math.Min(pages, 5),
            StartPageIndex = Math.Max(1, page - 2), StopPageIndex = Math.Min(pages, Math.Max(1, page - 2) + 4),
        };
    }

    /// <summary>Rebates nobody claimed in time, and claims the supplier has not credited in time. The latest first.</summary>
    public async Task<Result<Paginateable<List<FinanceRebateLateDto>>>> Late(Guid companyId, DateOnly asOf, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var decimals = await Decimals(companyId);
        var rows = new List<FinanceRebateLateDto>();
        foreach (var agreement in await db.FinanceRebateAgreements.AsNoTracking().Include(item => item.Party).Include(item => item.Currency).Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).ToListAsync())
        {
            FinanceRebateLateDto Row(FinanceRebateLateKind kind, DateOnly due, decimal amount, string document = null) => new()
            {
                Kind = kind, AgreementId = agreement.Id, Agreement = agreement.Name, Supplier = agreement.Party.Name, Document = document, DueDate = due, DaysLate = asOf.DayNumber - due.DayNumber, Currency = Option(agreement), Amount = amount,
            };
            var facts = await Facts(companyId, agreement.Id);
            foreach (var claim in await db.FinanceRebateClaims.AsNoTracking().Where(item => item.AgreementId == agreement.Id && item.DueDate < asOf).ToListAsync())
                if (await ClaimOpen(companyId, claim, facts) is > 0 and var open) rows.Add(Row(FinanceRebateLateKind.NotCredited, claim.DueDate, open, claim.Document));
            if (agreement.LastDay.AddDays(agreement.ClaimDays) is var claimBy && claimBy >= asOf) continue;
            var worked = Work(agreement, await Purchases(agreement, asOf), null, decimals);
            if (worked.IsSuccess && worked.Value.Total - (await State(agreement)).ClaimedTotal is > 0 and var left) rows.Add(Row(FinanceRebateLateKind.NotClaimed, claimBy, left));
        }
        return Paged(rows.OrderByDescending(row => row.DaysLate).ThenBy(row => row.Agreement, StringComparer.Ordinal).ThenBy(row => row.Document, StringComparer.Ordinal).ToList(), page, pageSize);
    }

    /// <summary>What the agreements say beside the two ledger accounts, on any day.</summary>
    public async Task<Result<FinanceRebateProofDto>> Proof(Guid companyId, DateOnly asOf, Guid actor)
    {
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.LedgerCurrency).SingleAsync(item => item.Id == companyId);
        var agreements = await db.FinanceRebateAgreements.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).Select(item => new { item.Id, item.CurrencyId }).ToListAsync();
        async Task<List<(string Key, decimal Amount)>> On(FinanceAccountRole role) => (await Lines(companyId, role, asOf)
            .Select(line => new { Key = line.Entry.Event != null ? line.Entry.Event.SourceKey : line.Entry.ReversesEntry != null && line.Entry.ReversesEntry.Event != null ? line.Entry.ReversesEntry.Event.SourceKey : null, Amount = line.Debit - line.Credit })
            .ToListAsync()).Select(line => (line.Key ?? "", line.Amount)).ToList();
        var (recorded, claims) = (await On(FinanceAccountRole.SupplierRebates), await On(FinanceAccountRole.SupplierRebateClaims));
        decimal ours = 0, ourClaims = 0;
        foreach (var agreement in agreements)
        {
            var prefix = Prefix(agreement.Id);
            var facts = (await Facts(companyId, agreement.Id)).Where(fact => fact.Date <= asOf && (fact.ReversedOn is null || fact.ReversedOn > asOf)).ToList();
            // In another currency the ledger keeps each amount at the rate of its day, so its own lines are the only figure there is.
            var (kept, claimed) = agreement.CurrencyId == company.LedgerCurrencyId ? Balances(facts)
                : (recorded.Where(line => line.Key.StartsWith(prefix)).Sum(line => line.Amount), claims.Where(line => line.Key.StartsWith(prefix)).Sum(line => line.Amount));
            (ours, ourClaims) = (ours + kept, ourClaims + claimed);
        }
        static FinanceRebateProofLineDto Line(decimal rebates, List<(string Key, decimal Amount)> lines) =>
            new() { Rebates = rebates, WithoutAgreement = lines.Where(line => !line.Key.StartsWith("rebate:")).Sum(line => line.Amount), Ledger = lines.Sum(line => line.Amount) };
        var proof = new FinanceRebateProofDto
        {
            AsOf = asOf, Currency = new() { Id = company.LedgerCurrency.Id, Name = company.LedgerCurrency.Name, Symbol = company.LedgerCurrency.Symbol }, Recorded = Line(ours, recorded), Claims = Line(ourClaims, claims),
        };
        proof.Agrees = new[] { proof.Recorded, proof.Claims }.All(line => line.Rebates + line.WithoutAgreement == line.Ledger);
        return proof;
    }

    // ---- Choices for the form ----

    /// <summary>Names the company knows. Only a supplier that delivered goods has purchases that count.</summary>
    public async Task<Result<List<FinanceOptionDto>>> Suppliers(Guid companyId, string searchQuery, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        return await db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId && (string.IsNullOrEmpty(search) || item.Name.ToLower().Contains(search))
                && db.FinanceEvents.Any(fact => fact.CompanyId == companyId && fact.PartyKey == item.Key && fact.Type == FinanceEventType.GoodsReceived && fact.Status == FinanceEventStatus.Posted))
            .OrderBy(item => item.Name).ThenBy(item => item.Id).Take(50).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name }).ToListAsync();
    }

    public async Task<Result<List<FinanceRebateItemOptionDto>>> ItemsOf(Guid companyId, Guid partyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var supplier = await db.FinanceParties.Where(item => item.Id == partyId && item.CompanyId == companyId).Select(item => item.Key).FirstOrDefaultAsync();
        var rows = await db.FinanceStockMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Part == FinanceCostPart.Goods && move.Entry.Event.PartyKey == supplier && supplier != null)
            .Select(move => new { move.Lot.ItemKey, move.Lot.ItemName, move.Lot.Unit }).Distinct().ToListAsync();
        return rows.DistinctBy(item => item.ItemKey).OrderBy(item => item.ItemName, StringComparer.OrdinalIgnoreCase).Select(item => new FinanceRebateItemOptionDto { Key = item.ItemKey, Name = item.ItemName, Unit = item.Unit }).ToList();
    }

    public async Task<Result<FinanceRebateBaseDto>> Earlier(Guid companyId, FinanceRebateBaseRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (request.StartDate.Year is < 2001 or > 2100 || request.EndDate < request.StartDate || request.EndDate > request.StartDate.AddYears(5)) return Error.Validation("FinanceLedger.RebatePeriod", "Choose the first and the last day, at most five years apart.");
        if (!await db.FinanceParties.AnyAsync(item => item.Id == request.PartyId && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Party", "Choose a supplier of this company.");
        var (from, to) = (request.StartDate.AddYears(-1), request.EndDate.AddYears(-1));
        var purchases = await Purchases(companyId, request.PartyId, request.ItemKeys ?? [], from, to, request.CurrencyId, DateOnly.MaxValue);
        return new FinanceRebateBaseDto
        {
            From = from, To = to, Quantity = purchases.Select(item => item.Unit).Distinct().Count() > 1 ? null : purchases.Sum(item => item.Counted), Value = purchases.Sum(item => item.Value), Problem = purchases.FirstOrDefault(item => item.Problem is not null)?.Problem,
        };
    }

    /// <summary>A line of the readiness check, once the company has an approved agreement.</summary>
    internal static async Task<FinanceCheckDto> Readiness(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        if (!await db.FinanceRebateAgreements.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved)) return null;
        FinanceCheckDto Check(FinanceCheckState state, string detail) => new() { Code = FinanceCheckCode.SupplierRebates, State = state, Detail = detail };
        FinanceAccountRole?[] uses = [FinanceAccountRole.SupplierRebates, FinanceAccountRole.SupplierRebateClaims];
        FinanceEventType[] types = [FinanceEventType.SupplierRebateRecorded, FinanceEventType.SupplierRebateClaimed, FinanceEventType.SupplierRebateCredited, FinanceEventType.SupplierRebateReduced];
        if (await db.FinanceAccounts.CountAsync(item => item.CompanyId == companyId && uses.Contains(item.Role)) < uses.Length
            || await db.FinancePostingRules.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && types.Contains(item.Type)).Select(item => item.Type).Distinct().CountAsync() < types.Length)
            return Check(FinanceCheckState.Missing, "Supplier rebates have no accounts or posting rules yet. Apply the newest industry pack.");
        var late = (await FinanceMatching.States(db, companyId, lines => lines.Where(line => line.Account.Control == FinanceAccountRole.SupplierRebateClaims && line.DueDate < today))).Count(item => item.Open > 0);
        return late == 0 ? Check(FinanceCheckState.Ready, "Rebate agreements have their accounts and rules, and no claim is late.")
            : Check(FinanceCheckState.Attention, $"{late} rebate {(late == 1 ? "claim is" : "claims are")} not credited in time. Ask the supplier.");
    }
}
