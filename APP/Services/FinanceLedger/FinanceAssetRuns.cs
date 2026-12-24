using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// One month of depreciation, or of lease interest with exchange differences, for the whole company. One person prepares it,
/// another approves it and it is posted. Months go in order, and one month has one live run: the database refuses a second.
/// </summary>
public sealed class FinanceAssetRuns(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events)
{
    private static readonly Error NoRun = Error.NotFound("FinanceLedger.AssetRun", "The month was not found.");
    private static readonly FinanceAssetChangeStatus[] Live = [FinanceAssetChangeStatus.AwaitingApproval, FinanceAssetChangeStatus.Approved];

    private static string What(FinanceAssetRunKind kind) => kind == FinanceAssetRunKind.Depreciation ? "depreciation" : "lease interest";

    /// <summary>One line with what the entry needs to know about it.</summary>
    private sealed record Charge(FinanceAssetRunLine Line, FinanceAssetMove Asset, FinanceLeaseMove Lease, FinanceAssetKind Kind);

    public async Task<Result<FinanceAssetRunsDto>> Runs(Guid companyId, FinanceAssetRunKind kind, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await Rows(db.FinanceAssetRuns.Where(item => item.CompanyId == companyId && item.Kind == kind)).ToListAsync();
        return new FinanceAssetRunsDto { Next = await Next(companyId, kind), Currency = await FinanceAssets.LedgerCurrency(db, companyId), Runs = rows.Select(item => Row(new FinanceAssetRunDto(), item)).ToList() };
    }

    private static IQueryable<FinanceAssetRun> Rows(IQueryable<FinanceAssetRun> runs) => runs.AsNoTracking().Include(item => item.Entry).Include(item => item.CreatedBy).Include(item => item.DecidedBy).OrderByDescending(item => item.Month).ThenByDescending(item => item.CreatedAt).Take(120);

    private static T Row<T>(T to, FinanceAssetRun item) where T : FinanceAssetRunDto
    {
        (to.Id, to.Month, to.Kind, to.Status, to.Total, to.Exchange, to.Count) = (item.Id, item.Month, item.Kind, item.Status, item.Lines.Sum(line => line.Amount), item.Lines.Sum(line => line.Exchange), item.Lines.Count);
        to.Entry = item.Entry is null ? null : new() { Id = item.Entry.Id, Number = item.Entry.Number, Status = item.Entry.Status };
        (to.CreatedById, to.CreatedBy, to.DecisionReason) = (item.CreatedById, $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", item.DecisionReason);
        to.DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}";
        return to;
    }

    public async Task<Result<FinanceAssetRunDetailDto>> Run(Guid companyId, FinanceAssetRunKind kind, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var run = await Rows(db.FinanceAssetRuns.Where(item => item.Id == id && item.CompanyId == companyId && item.Kind == kind)).FirstOrDefaultAsync();
        if (run is null) return NoRun;
        var detail = Row(new FinanceAssetRunDetailDto(), run);
        (detail.Currency, detail.Lines) = (await FinanceAssets.LedgerCurrency(db, companyId), run.Lines);
        return detail;
    }

    /// <summary>The month to do next: the first after the last one done in which something is to be charged. A gap without assets is passed over.</summary>
    internal async Task<DateOnly?> Next(Guid companyId, FinanceAssetRunKind kind)
    {
        var last = await db.FinanceAssetRuns.Where(item => item.CompanyId == companyId && item.Kind == kind && item.Status == FinanceAssetChangeStatus.Approved).MaxAsync(item => (DateOnly?)item.Month);
        var starts = kind == FinanceAssetRunKind.Depreciation
            ? await db.FinanceAssets.Where(item => item.CompanyId == companyId && item.Status == FinanceAssetStatus.InUse && item.Terms.Method != FinanceDepreciationMethod.None).MinAsync(item => (DateOnly?)item.Terms.FromMonth)
            : await db.FinanceLeases.Where(item => item.CompanyId == companyId && item.Status == FinanceLeaseStatus.Active && item.Exemption == FinanceLeaseExemption.None).MinAsync(item => (DateOnly?)item.StartsOn);
        if (starts is null) return null;
        var books = await db.FinancePeriods.Where(item => item.CompanyId == companyId).GroupBy(item => item.CompanyId).Select(group => new { First = group.Min(item => item.StartDate), Last = group.Max(item => item.EndDate) }).SingleAsync();
        var month = new[] { last?.AddMonths(1) ?? DateOnly.MinValue, FinanceDepreciation.MonthOf(starts.Value), books.First }.Max();
        for (; month <= books.Last; month = month.AddMonths(1)) if (await Anything(companyId, kind, month)) return month;
        return null;
    }

    private async Task<bool> Anything(Guid companyId, FinanceAssetRunKind kind, DateOnly month)
    {
        if (kind == FinanceAssetRunKind.LeaseInterest)
            return (await FinanceLeases.Standing(db, companyId, month.AddMonths(1).AddDays(-1))).Any(item => item.Target != item.Amount || item.Amount == 0 && item.Value != 0);
        var (charges, need) = await Depreciation(companyId, month, []);
        return charges.Count > 0 || need.Count > 0;
    }

    public async Task<Result<FinanceAssetRunPreviewDto>> Preview(Guid companyId, FinanceAssetRunKind kind, FinanceAssetRunRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return (await Work(companyId, kind, FinanceDepreciation.MonthOf(request.Month), request.Units ?? [])).Preview;
    }

    private async Task<(FinanceAssetRunPreviewDto Preview, List<Charge> Charges)> Work(Guid companyId, FinanceAssetRunKind kind, DateOnly month, List<FinanceAssetRunUnits> units)
    {
        var preview = new FinanceAssetRunPreviewDto { Month = month, Currency = await FinanceAssets.LedgerCurrency(db, companyId) };
        var next = await Next(companyId, kind);
        if (next is null) preview.Problems.Add($"There is no {What(kind)} to charge.");
        else if (next != month) preview.Problems.Add($"Months go in order. {next:MMMM yyyy} is next.");
        List<Charge> charges;
        if (kind == FinanceAssetRunKind.Depreciation) (charges, preview.NeedUnits) = await Depreciation(companyId, month, units);
        else
        {
            var interest = await Interest(companyId, month);
            if (interest.IsFailure) { preview.Problems.Add(interest.Errors[0].Description); return (preview, []); }
            charges = interest.Value;
        }
        if (units.Any(item => item.Units < 0 || decimal.Round(item.Units, 4) != item.Units)) preview.Problems.Add("Enter how much was made as zero or more.");
        if (preview.NeedUnits.Count > 0) preview.Problems.Add("Enter how much each asset made in the month. Zero is fine.");
        else if (next == month && charges.Count == 0) preview.Problems.Add("Nothing is charged in this month with these numbers.");
        preview.Lines = charges.Select(item => item.Line).ToList();
        (preview.Total, preview.Exchange) = (preview.Lines.Sum(item => item.Amount), preview.Lines.Sum(item => item.Exchange));
        return (preview, charges);
    }

    /// <summary>What must be charged in total by the end of the month, less what is charged already.</summary>
    private async Task<(List<Charge> Charges, List<FinanceAssetRunLine> NeedUnits)> Depreciation(Guid companyId, DateOnly month, List<FinanceAssetRunUnits> units)
    {
        var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
        var assets = await db.FinanceAssets.AsNoTracking().Include(item => item.Terms).Where(item => item.CompanyId == companyId && item.Status == FinanceAssetStatus.InUse && item.Terms.FromMonth <= month && item.Terms.Method != FinanceDepreciationMethod.None).OrderBy(item => item.Number).ToListAsync();
        var terms = assets.Select(item => item.TermsId).ToList();
        var charged = (await db.FinanceAssetMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Kind == FinanceAssetMoveKind.Depreciation && terms.Contains(move.TermsId))
            .GroupBy(move => move.TermsId).Select(group => new { group.Key, Amount = group.Sum(move => move.Depreciation), Units = group.Sum(move => move.Units) }).ToListAsync()).ToDictionary(item => item.Key!.Value);
        List<Charge> charges = []; List<FinanceAssetRunLine> need = [];
        foreach (var asset in assets)
        {
            var before = charged.GetValueOrDefault(asset.Terms.Id);
            decimal made = 0;
            var line = new FinanceAssetRunLine { Id = asset.Id, Number = asset.Number, Name = asset.Name, Factory = asset.Factory };
            if (asset.Terms.Method == FinanceDepreciationMethod.Units)
            {
                if ((before?.Amount ?? 0) >= asset.Terms.Base - asset.Terms.Residual) continue;
                if (units.FirstOrDefault(item => item.AssetId == asset.Id) is not { } given) { need.Add(line); continue; }
                made = given.Units;
            }
            line.Units = made;
            line.Amount = FinanceDepreciation.Total(asset.Terms, FinanceDepreciation.Months(asset.Terms, month), (before?.Units ?? 0) + made, decimals) - (before?.Amount ?? 0);
            // A machine that made nothing still belongs to the month, so that someone said so.
            if (line.Amount <= 0 && asset.Terms.Method != FinanceDepreciationMethod.Units) continue;
            charges.Add(new(line, new() { CompanyId = companyId, AssetId = asset.Id, Kind = FinanceAssetMoveKind.Depreciation, Depreciation = line.Amount, Units = made, TermsId = asset.Terms.Id }, null, asset.Kind));
        }
        return (charges, need);
    }

    /// <summary>
    /// What each lease owes at the end of the month by its contract and what was really paid, less what the books say. The interest goes at the
    /// rate of the last day; what is left of the difference in the ledger currency comes from the rate.
    /// </summary>
    private async Task<Result<List<Charge>>> Interest(Guid companyId, DateOnly month)
    {
        var (end, charges) = (month.AddMonths(1).AddDays(-1), new List<Charge>());
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        foreach (var lease in await FinanceLeases.Standing(db, companyId, end))
        {
            var interest = lease.Target - lease.Amount;
            FinanceRate rate = null;
            if (lease.Target != 0 || interest != 0)
            {
                var found = await ledger.RateOn(company, lease.Lease.CurrencyId, end);
                if (found.IsFailure) return found.Error;
                rate = found.Value.Rate;
            }
            decimal Worth(decimal amount) => amount == 0 ? 0 : FinanceLedgerService.InLedger(amount, lease.Lease.CurrencyId, rate, company.LedgerDecimals);
            var (value, cost) = (Worth(lease.Target), Worth(interest));
            var exchange = value - lease.Value - cost;
            if (interest == 0 && exchange == 0) continue;
            charges.Add(new(new() { Id = lease.Lease.Id, Number = lease.Lease.Number, Name = lease.Lease.Name, Factory = lease.Lease.Factory, Amount = cost, Exchange = -exchange }, null,
                new() { CompanyId = companyId, LeaseId = lease.Lease.Id, TermsId = lease.Lease.TermsId, Amount = interest, Value = cost + exchange, Interest = cost, Exchange = exchange }, default));
        }
        return charges;
    }

    public Task<Result<Guid>> Prepare(Guid companyId, FinanceAssetRunKind kind, FinanceAssetRunRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, kind == FinanceAssetRunKind.Depreciation ? PermissionKeys.CanPrepareFinanceDepreciation : PermissionKeys.CanPrepareFinanceLeaseInterest, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceAssetRuns.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var month = FinanceDepreciation.MonthOf(request.Month);
            if (await db.FinanceAssetRuns.AnyAsync(item => item.CompanyId == companyId && item.Kind == kind && Live.Contains(item.Status) && (item.Month == month || item.Status == FinanceAssetChangeStatus.AwaitingApproval)))
                return Error.Conflict("FinanceLedger.AssetRun", $"The {What(kind)} of this month is already done, or a month waits for approval.");
            var (preview, _) = await Work(companyId, kind, month, request.Units ?? []);
            if (preview.Problems.Count > 0) return Error.Conflict("FinanceLedger.AssetRun", preview.Problems[0]);
            var run = new FinanceAssetRun { Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Kind = kind, Month = month, Lines = preview.Lines, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceAssetRuns.Add(run);
            await db.SaveChangesAsync();
            return run.Id;
        });

    public Task<Result<Guid>> Reject(Guid companyId, FinanceAssetRunKind kind, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, kind == FinanceAssetRunKind.Depreciation ? PermissionKeys.CanRejectFinanceDepreciation : PermissionKeys.CanRejectFinanceLeaseInterest, actor, companyId, async () =>
        {
            var reason = FinanceAssets.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var run = await db.FinanceAssetRuns.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == kind);
            if (run is null) return NoRun;
            if (run.Status != FinanceAssetChangeStatus.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This month is already decided.");
            (run.Status, run.DecidedAt, run.DecidedById, run.DecisionReason) = (FinanceAssetChangeStatus.Rejected, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Approves and posts the month on its last day. It is worked out again first: when anything changed since, it must be prepared again.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, FinanceAssetRunKind kind, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, kind == FinanceAssetRunKind.Depreciation ? PermissionKeys.CanApproveFinanceDepreciation : PermissionKeys.CanApproveFinanceLeaseInterest, actor, companyId, async () =>
        {
            var run = await db.FinanceAssetRuns.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == kind);
            if (run is null) return NoRun;
            if (run.Status != FinanceAssetChangeStatus.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This month is already decided.");
            if (run.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a month you prepared.");
            var (preview, charges) = await Work(companyId, kind, run.Month, run.Lines.Select(line => new FinanceAssetRunUnits { AssetId = line.Id, Units = line.Units }).ToList());
            if (Said(preview.Lines) != Said(run.Lines)) return Error.Conflict("FinanceLedger.AssetRun", "The figures changed since this month was prepared. Reject it and prepare it again.");
            if (preview.Problems.Count > 0) return Error.Conflict("FinanceLedger.AssetRun", preview.Problems[0]);
            var fact = new FinanceEvent
            {
                CompanyId = companyId, Type = kind == FinanceAssetRunKind.Depreciation ? FinanceEventType.AssetDepreciated : FinanceEventType.LeaseInterestCharged, SourceKey = $"asset-run:{run.Id}", EffectKey = $"asset-run:{run.Id}",
                Date = run.Month.AddMonths(1).AddDays(-1), Reference = $"{run.Month:yyyy-MM}", Description = FormattableString.Invariant($"{(kind == FinanceAssetRunKind.Depreciation ? "Depreciation" : "Lease interest")} of {run.Month:MMMM yyyy}"), CreatedById = run.CreatedById,
                Amounts = Amounts(kind, charges, preview.Currency.Id),
            };
            if (fact.Amounts.All(item => item.Amount == 0))
            {
                // Nothing was made and nothing else is charged: the month is done without an entry.
                (run.Status, run.DecidedAt, run.DecidedById) = (FinanceAssetChangeStatus.Approved, DateTime.UtcNow, actor);
                await db.SaveChangesAsync();
                return id;
            }
            var posted = await FinanceAssetLedger.Post(db, events, fact, charges.Select(item => item.Asset).OfType<FinanceAssetMove>().Where(move => move.Depreciation != 0 || move.Units != 0).ToList(), charges.Select(item => item.Lease).OfType<FinanceLeaseMove>().ToList());
            if (posted.IsFailure) return posted.Error;
            (run.Status, run.EntryId, run.DecidedAt, run.DecidedById) = (FinanceAssetChangeStatus.Approved, posted.Value, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    private static string Said(List<FinanceAssetRunLine> lines) => string.Join(";", lines.Select(line => FormattableString.Invariant($"{line.Id}:{line.Amount:0.##########}:{line.Units:0.##########}:{line.Exchange:0.##########}:{line.Factory}")));

    private static List<FinanceEventAmount> Amounts(FinanceAssetRunKind kind, List<Charge> charges, Guid currency)
    {
        FinanceEventAmount Of(string name, decimal amount) => new() { Name = name, Amount = amount, CurrencyId = currency };
        if (kind == FinanceAssetRunKind.Depreciation)
            return charges.GroupBy(item => (item.Kind, item.Line.Factory)).OrderBy(group => group.Key).Select(group => Of(
                (group.Key.Kind switch { FinanceAssetKind.Tangible => "asset", FinanceAssetKind.Intangible => "intangible", _ => "rightOfUse" }) + (group.Key.Factory ? "Factory" : ""), group.Sum(item => item.Line.Amount))).ToList();
        decimal interest = charges.Sum(item => item.Lease.Interest), exchange = charges.Sum(item => item.Lease.Exchange);
        return [Of("interest", Math.Max(0, interest)), Of("interestBack", Math.Max(0, -interest)), Of("exchangeLoss", Math.Max(0, exchange)), Of("exchangeGain", Math.Max(0, -exchange))];
    }

    /// <summary>For the readiness check: the first month that is over and not charged yet.</summary>
    internal static async Task<DateOnly?> Behind(ApplicationDbContext db, Guid companyId, FinanceAssetRunKind kind, DateOnly today) =>
        await new FinanceAssetRuns(db, null, null).Next(companyId, kind) is { } next && next < FinanceDepreciation.MonthOf(today) ? next : null;
}
