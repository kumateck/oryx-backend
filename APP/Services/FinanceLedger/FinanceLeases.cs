using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What a lease owes in the books and by its contract at the end of a day, in the currency of the lease; the value is in the ledger currency.</summary>
internal sealed record FinanceLeaseStanding(FinanceLease Lease, decimal Amount, decimal Value, decimal Target);

/// <summary>
/// Leases, their payments and what changes in them. One person asks and another approves, and the approval posts the entry.
/// Interest and exchange differences come once a month from <see cref="FinanceAssetRuns"/>.
/// </summary>
public sealed class FinanceLeases(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events)
{
    private static readonly Error NoLease = Error.NotFound("FinanceLedger.Lease", "The lease was not found.");
    private static readonly Error NoChange = Error.NotFound("FinanceLedger.LeaseChange", "The request was not found.");
    private static readonly Error Decided = Error.Conflict("FinanceLedger.Decided", "This request is already decided.");
    private static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private static Error Wrong(string code, string text) => Error.Validation($"FinanceLedger.{code}", text);
    private static bool Money(decimal amount) => amount is >= 0 and <= 1_000_000_000_000_000m && decimal.Round(amount, 2) == amount;

    /// <summary>The leases on the balance sheet and what they owe at the end of a day.</summary>
    internal static async Task<List<FinanceLeaseStanding>> Standing(ApplicationDbContext db, Guid companyId, DateOnly asOf, Guid? only = null)
    {
        var leases = await db.FinanceLeases.AsNoTracking().Include(item => item.Terms).Where(item => item.CompanyId == companyId && item.Status == FinanceLeaseStatus.Active && item.Exemption == FinanceLeaseExemption.None && item.Terms.FromDate <= asOf && (only == null || item.Id == only))
            .OrderBy(item => item.Number).ToListAsync();
        var ids = leases.Select(item => item.Id).ToList();
        var moves = (await db.FinanceLeaseMoves.AsNoTracking().Where(move => ids.Contains(move.LeaseId) && (move.Entry.Date <= asOf || move.PaidOn <= asOf)).Select(move => new { move.LeaseId, move.TermsId, move.Amount, move.Value, move.PaidAmount, move.PaidOn, move.Entry.Date }).ToListAsync()).ToLookup(move => move.LeaseId);
        return leases.Select(lease =>
        {
            // A reversed payment keeps its day, so it cancels out as if it was never made.
            var paid = moves[lease.Id].Where(move => move.TermsId == lease.TermsId && move.PaidOn <= asOf).Select(move => new FinanceLeasePayment { Date = move.PaidOn!.Value, Amount = move.PaidAmount });
            var booked = moves[lease.Id].Where(move => move.Date <= asOf).ToList();
            return new FinanceLeaseStanding(lease, booked.Sum(move => move.Amount), booked.Sum(move => move.Value), FinanceLeaseMath.Rounded(FinanceLeaseMath.Debt(lease.Terms, paid, FinanceLeaseMath.Time(lease.Terms.FromDate, asOf.AddDays(1)))));
        }).ToList();
    }

    private sealed record Row(FinanceLease Lease, FinanceOptionDto Currency, string Class, decimal Amount, decimal Value, decimal AssetValue, bool Waiting);

    private IQueryable<Row> Rows(IQueryable<FinanceLease> leases) => leases.Select(item => new Row(item, new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, item.Class.Name,
        db.FinanceLeaseMoves.Where(move => move.LeaseId == item.Id).Sum(move => move.Amount), db.FinanceLeaseMoves.Where(move => move.LeaseId == item.Id).Sum(move => move.Value),
        db.FinanceAssetMoves.Where(move => move.AssetId == item.AssetId).Sum(move => move.Cost - move.Depreciation), db.FinanceLeaseChanges.Any(change => change.LeaseId == item.Id && change.Status == FinanceAssetChangeStatus.AwaitingApproval)));

    private static T Fill<T>(T to, Row row) where T : FinanceLeaseRowDto
    {
        var item = row.Lease;
        (to.Id, to.Number, to.Name, to.Lessor, to.Currency, to.StartsOn, to.EndsOn, to.Exemption) = (item.Id, item.Number, item.Name, item.Lessor, row.Currency, item.StartsOn, item.EndsOn, item.Exemption);
        (to.Status, to.Amount, to.Value, to.AssetValue, to.Waiting) = (Over(item, row.Amount, Today) ? FinanceLeaseStatus.Ended : item.Status, row.Amount, row.Value, row.AssetValue, row.Waiting);
        return to;
    }

    /// <summary>Its last day is past and nothing is owed.</summary>
    private static bool Over(FinanceLease lease, decimal amount, DateOnly today) => lease.Status == FinanceLeaseStatus.Active && lease.EndsOn < today && amount == 0;

    public async Task<Result<Paginateable<List<FinanceLeaseRowDto>>>> List(Guid companyId, FinanceLeaseStatus? status, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var (search, today) = (searchQuery?.Trim().ToLower(), Today);
        var leases = db.FinanceLeases.AsNoTracking().Where(item => item.CompanyId == companyId);
        leases = status switch
        {
            null => leases.Where(item => item.Status != FinanceLeaseStatus.Refused),
            FinanceLeaseStatus.Active => leases.Where(item => item.Status == FinanceLeaseStatus.Active && (item.EndsOn >= today || db.FinanceLeaseMoves.Where(move => move.LeaseId == item.Id).Sum(move => move.Amount) != 0)),
            FinanceLeaseStatus.Ended => leases.Where(item => item.Status == FinanceLeaseStatus.Ended || item.Status == FinanceLeaseStatus.Active && item.EndsOn < today && db.FinanceLeaseMoves.Where(move => move.LeaseId == item.Id).Sum(move => move.Amount) == 0),
            _ => leases.Where(item => item.Status == status),
        };
        if (!string.IsNullOrEmpty(search)) leases = leases.Where(item => item.Number.ToLower().Contains(search) || item.Name.ToLower().Contains(search) || item.Lessor.ToLower().Contains(search));
        var found = await FinanceLedgerPages.Of(Rows(leases.OrderBy(item => item.Number)), page, pageSize);
        return new Paginateable<List<FinanceLeaseRowDto>>
        {
            Data = found.Data.Select(row => Fill(new FinanceLeaseRowDto(), row)).ToList(), PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow,
            StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    public async Task<Result<FinanceLeaseDto>> Lease(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var row = await Rows(db.FinanceLeases.AsNoTracking().Where(item => item.Id == id && item.CompanyId == companyId)).FirstOrDefaultAsync();
        if (row is null) return NoLease;
        var lease = await db.FinanceLeases.AsNoTracking().Include(item => item.Terms).Include(item => item.CreatedBy).Include(item => item.DecidedBy).SingleAsync(item => item.Id == id);
        var dto = Fill(new FinanceLeaseDto(), row);
        (dto.LedgerCurrency, dto.Contract, dto.Class, dto.Factory, dto.PurchaseOption) = (await FinanceAssets.LedgerCurrency(db, companyId), lease.Contract, row.Class, lease.Factory, lease.PurchaseOption);
        (dto.StartCosts, dto.Incentive, dto.NewValue, dto.Note, dto.AssetId, dto.EndedOn) = (lease.StartCosts, lease.Incentive, lease.NewValue, lease.Note, lease.AssetId, lease.EndedOn);
        (dto.CreatedById, dto.CreatedBy, dto.DecisionReason) = (lease.CreatedById, $"{lease.CreatedBy.FirstName} {lease.CreatedBy.LastName}", lease.DecisionReason);
        dto.DecidedBy = lease.DecidedBy is null ? null : $"{lease.DecidedBy.FirstName} {lease.DecidedBy.LastName}";
        dto.Payments = lease.Terms.Payments;
        if (lease.Exemption == FinanceLeaseExemption.None) (dto.YearRate, dto.AssetMonths, dto.Schedule) = (lease.Terms.YearRate, lease.Terms.AssetMonths, FinanceLeaseMath.Schedule(lease.Terms));
        var moves = await db.FinanceLeaseMoves.AsNoTracking().Where(move => move.LeaseId == id).OrderBy(move => move.Entry.Date).ThenBy(move => move.Entry.Number).Select(move => new FinanceLeaseMoveDto
        {
            EntryId = move.EntryId, EntryNumber = move.Entry.Number, Date = move.Entry.Date, Reason = move.Entry.Reason, Amount = move.Amount, Value = move.Value, Interest = move.Interest, Exchange = move.Exchange, Paid = move.Paid + move.Rent,
        }).ToListAsync();
        decimal amount = 0, value = 0;
        foreach (var move in moves) (move.BalanceAmount, move.Balance) = (amount += move.Amount, value += move.Value);
        dto.Moves = moves;
        dto.Changes = await ChangeRows(db.FinanceLeaseChanges.Where(item => item.LeaseId == id).OrderByDescending(item => item.CreatedAt).Take(200)).ToListAsync();
        return dto;
    }

    private static IQueryable<FinanceLeaseChangeDto> ChangeRows(IQueryable<FinanceLeaseChange> rows) => rows.AsNoTracking().Select(item => new FinanceLeaseChangeDto
    {
        Id = item.Id, LeaseId = item.LeaseId, LeaseNumber = item.Lease.Number, LeaseName = item.Lease.Name, Kind = item.Kind, Date = item.Date, Reason = item.Reason, Amount = item.Amount, YearRate = item.YearRate, EndsOn = item.EndsOn, Payments = item.Payments,
        GivenBack = item.GivenBack, Currency = new FinanceOptionDto { Id = item.Lease.Currency.Id, Name = item.Lease.Currency.Name, Symbol = item.Lease.Currency.Symbol }, Status = item.Status,
        Entry = item.Entry == null ? null : new FinanceEntryLinkDto { Id = item.Entry.Id, Number = item.Entry.Number, Status = item.Entry.Status }, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
        DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
    });

    public async Task<Result<Paginateable<List<FinanceLeaseChangeDto>>>> Changes(Guid companyId, FinanceAssetChangeStatus? status, int page, int pageSize, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor)
            ? await FinanceLedgerPages.Of(ChangeRows(db.FinanceLeaseChanges.Where(item => item.CompanyId == companyId && (status == null || item.Status == status)).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id)), page, pageSize) : FinanceLedgerWork.NoCompany;

    public async Task<Result<FinanceLeasePreviewDto>> Preview(Guid companyId, PreviewFinanceLeaseRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (request.StartsOn.Year is < 2000 or > 2100) return Wrong("Date", "Choose the first day of the lease.");
        if (Rate(request.YearRate) is { } rate) return rate;
        if (Payments(request.Payments, request.StartsOn, null) is { } payments) return payments;
        var terms = Terms(companyId, default, request.StartsOn, default, request.YearRate, request.Payments, 0);
        var rows = FinanceLeaseMath.Schedule(terms);
        return new FinanceLeasePreviewDto { Liability = FinanceLeaseMath.Rounded(terms.Opening), Interest = rows.Sum(row => row.Interest), Payments = rows.Sum(row => row.Payment), Rows = rows };
    }

    private static Error Rate(decimal? rate) => rate is > 0 and <= 1 ? null : Wrong("LeaseRate", "Enter the yearly interest rate, above 0% and up to 100%. Use the rate at which the company could borrow when the contract names none.");

    private static Error Payments(List<FinanceLeasePayment> payments, DateOnly from, DateOnly? to)
    {
        if (payments is not { Count: >= 1 and <= 1200 }) return Wrong("LeasePayments", "Enter the payments, from 1 to 1,200.");
        if (payments.Any(item => item.Amount <= 0 || !Money(item.Amount))) return Wrong("LeasePayments", "Every payment is above zero, with at most two decimals.");
        if (payments.Any(item => item.Date < from)) return Wrong("LeasePayments", $"Enter only payments from {from:d MMMM yyyy} on. What was paid earlier is a start cost.");
        if (payments.Any(item => item.Date > (to ?? from.AddYears(100)))) return Wrong("LeasePayments", $"A payment is dated after the last day of the lease. Date a payment for buying it on the last day.");
        return payments.DistinctBy(item => item.Date).Count() != payments.Count ? Wrong("LeasePayments", "Two payments have the same day. Add them together.") : null;
    }

    private static FinanceLeaseTerms Terms(Guid companyId, Guid leaseId, DateOnly from, DateOnly to, decimal rate, List<FinanceLeasePayment> payments, int assetMonths) => new()
    {
        Id = Guid.NewGuid(), CompanyId = companyId, LeaseId = leaseId, FromDate = from, EndsOn = to, YearRate = rate, Payments = payments.OrderBy(item => item.Date).ToList(), AssetMonths = assetMonths, CreatedAt = DateTime.UtcNow,
        // The database keeps 14 decimals, so the same number is used from the first day on.
        Opening = rate == 0 ? 0 : decimal.Round(FinanceLeaseMath.Present(from, rate, payments), 14),
    };

    /// <summary>The months a term covers. A month that is only partly in it counts.</summary>
    private static int Covers(DateOnly from, DateOnly to) => Math.Max(1, (int)Math.Ceiling(FinanceLeaseMath.Time(from, to.AddDays(1))));

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceLeaseRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceLease, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceLeases.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            string name = FinanceAssets.Text(request.Name), lessor = FinanceAssets.Text(request.Lessor), contract = FinanceAssets.Text(request.Contract), note = FinanceAssets.Text(request.Note), number = FinanceAssets.Text(request.Number);
            if (name is null || name.Length > 200) return Wrong("LeaseName", "Say what is leased, within 200 characters.");
            if (lessor is null || lessor.Length > 200) return Wrong("Lessor", "Enter whose it is, within 200 characters.");
            if (contract?.Length > 100 || note?.Length > 1000) return Wrong("Note", "Keep the contract number within 100 characters and the note within 1,000.");
            if (number?.Length > 30 || number?.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '.' or '/') == false) return Wrong("LeaseNumber", "Use up to 30 letters, digits, dots, dashes or slashes for the number.");
            if (number is not null && await db.FinanceLeases.AnyAsync(item => item.CompanyId == companyId && item.Number.ToLower() == number.ToLower())) return Error.Conflict("FinanceLedger.LeaseNumber", $"There is already a lease {number}.");
            if (request.StartsOn.Year is < 2000 or > 2100 || request.EndsOn < request.StartsOn || request.EndsOn > request.StartsOn.AddYears(100)) return Wrong("Date", "Choose the first and the last day of the lease.");
            var chosen = await db.FinanceAssetClasses.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.ClassId && item.CompanyId == companyId && item.ClosedAt == null && item.Kind == FinanceAssetKind.RightOfUse);
            if (chosen is null) return Wrong("AssetClass", "Choose an open class for leased things.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Wrong("Currency", "Choose the currency of the contract.");
            if (!Enum.IsDefined(request.Exemption)) return Wrong("LeaseExemption", "Say whether the lease is on the balance sheet.");
            if (await FinanceAssetRules.OfClass(db, companyId, chosen.Id, request.StartsOn) is not { } rules) return FinanceAssetRules.NoRules(chosen.Name);
            var limits = await FinanceAssetRules.OfLeases(db, companyId, request.StartsOn);
            if (request.Exemption == FinanceLeaseExemption.ShortTerm && (request.PurchaseOption || request.EndsOn >= request.StartsOn.AddMonths(limits.ShortMonths!.Value))) return Wrong("LeaseExemption", limits.ShortMonths == 0 ? "The company puts every lease on the balance sheet, short ones too." : $"A short lease is at most {limits.ShortMonths} months and has no option to buy.");
            if (request.NewValue is <= 0 || !Money(request.NewValue ?? 0)) return Wrong("LeaseNewValue", "Enter what it costs when new, above zero.");
            if (request.Exemption == FinanceLeaseExemption.LowValue && limits.LowValue is { } most && request.NewValue is null) return Wrong("LeaseNewValue", $"Enter what it costs when new. The company allows up to {most:#,0.####} in the ledger currency for a lease of low value.");
            if (request.Exemption == FinanceLeaseExemption.LowValue && request.NewValue > limits.LowValue) return Wrong("LeaseExemption", $"A leased thing of low value costs at most {limits.LowValue:#,0.####} when new, in the ledger currency.");
            var exempt = request.Exemption != FinanceLeaseExemption.None;
            if (!exempt && Rate(request.YearRate) is { } rate) return rate;
            if (Payments(request.Payments, request.StartsOn, request.EndsOn) is { } payments) return payments;
            if (!Money(request.StartCosts) || !Money(request.Incentive)) return Wrong("Amount", "Enter start costs and what the lessor paid as zero or more, with at most two decimals.");
            if (exempt && (request.StartCosts != 0 || request.Incentive != 0)) return Wrong("LeaseStartCosts", "Start costs and incentives belong to a lease on the balance sheet. Record them as rent.");
            if (request.AssetMonths is < 1 or > 1200) return Wrong("AssetLife", "A life is from 1 to 1,200 months.");
            if (!request.PurchaseOption && request.AssetMonths > Covers(request.StartsOn, request.EndsOn)) return Wrong("AssetLife", "The right to use it is not used longer than the lease, unless the company will buy it.");
            if (number is null)
            {
                var used = await db.FinanceLeases.Where(item => item.CompanyId == companyId && item.Number.StartsWith("LS-")).Select(item => item.Number).ToListAsync();
                number = $"LS-{used.Select(item => int.TryParse(item[3..], out var last) ? last : 0).DefaultIfEmpty().Max() + 1:0000}";
            }
            var lease = new FinanceLease
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Number = number, Name = name, Lessor = lessor, Contract = contract, ClassId = chosen.Id, Factory = request.Factory ?? rules.Factory, CurrencyId = request.CurrencyId, StartsOn = request.StartsOn,
                EndsOn = request.EndsOn, Exemption = request.Exemption, PurchaseOption = request.PurchaseOption, StartCosts = request.StartCosts, Incentive = request.Incentive, NewValue = request.NewValue, Note = note, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var terms = Terms(companyId, lease.Id, lease.StartsOn, lease.EndsOn, exempt ? 0 : request.YearRate!.Value, request.Payments, exempt ? 0 : request.AssetMonths ?? Covers(request.StartsOn, request.EndsOn));
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            if (!exempt && await Start(company, lease, terms) is { IsFailure: true } start) return start.Error;
            db.FinanceLeases.Add(lease);
            await db.SaveChangesAsync();
            db.FinanceLeaseTerms.Add(terms);
            lease.TermsId = terms.Id;
            await db.SaveChangesAsync();
            return lease.Id;
        });

    /// <summary>The debt and the asset on the first day, in the ledger currency.</summary>
    private async Task<Result<(decimal Debt, decimal DebtValue, decimal Cost)>> Start(FinanceCompany company, FinanceLease lease, FinanceLeaseTerms terms)
    {
        var rate = await ledger.RateOn(company, lease.CurrencyId, lease.StartsOn);
        if (rate.IsFailure) return rate.Error;
        decimal Worth(decimal amount) => FinanceLedgerService.InLedger(amount, lease.CurrencyId, rate.Value.Rate, company.LedgerDecimals);
        var debt = FinanceLeaseMath.Rounded(terms.Opening);
        var cost = Worth(debt) + Worth(lease.StartCosts) - Worth(lease.Incentive);
        return cost <= 0 ? Wrong("LeaseIncentive", "The lessor pays more than the lease is worth. Check the amounts.") : (debt, Worth(debt), cost);
    }

    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinanceLease, actor, companyId, async () =>
        {
            var reason = FinanceAssets.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var lease = await db.FinanceLeases.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (lease is null) return NoLease;
            if (lease.Status != FinanceLeaseStatus.AwaitingApproval) return Decided;
            (lease.Status, lease.DecidedAt, lease.DecidedById, lease.DecisionReason) = (FinanceLeaseStatus.Refused, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Approves a lease. One on the balance sheet posts its debt and the right to use the thing, which joins the asset register.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinanceLease, actor, companyId, async () =>
        {
            var lease = await db.FinanceLeases.Include(item => item.Terms).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (lease is null) return NoLease;
            if (lease.Status != FinanceLeaseStatus.AwaitingApproval) return Decided;
            if (lease.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a lease you entered.");
            if (lease.Exemption == FinanceLeaseExemption.None)
            {
                var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
                var start = await Start(company, lease, lease.Terms);
                if (start.IsFailure) return start.Error;
                var (debt, value, cost) = start.Value;
                var asset = new FinanceAsset
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, Number = $"ROU-{lease.Number}", Name = lease.Name, ClassId = lease.ClassId, Kind = FinanceAssetKind.RightOfUse, Status = FinanceAssetStatus.InUse, AcquiredOn = lease.StartsOn, ReadyOn = lease.StartsOn,
                    Factory = lease.Factory, Plan = Plan(lease.Terms.AssetMonths), LeaseId = lease.Id, CreatedAt = DateTime.UtcNow, CreatedById = lease.CreatedById,
                };
                db.FinanceAssets.Add(asset);
                await db.SaveChangesAsync();
                var terms = FinanceAssetChanges.Terms(companyId, asset.Id, lease.StartsOn, asset.Plan, cost);
                db.FinanceAssetTerms.Add(terms);
                await db.SaveChangesAsync();
                (asset.TermsId, lease.AssetId) = (terms.Id, asset.Id);
                var posted = await FinanceAssetLedger.Post(db, events, Fact(lease, FinanceEventType.LeaseStarted, $"lease:{lease.Id}", lease.StartsOn, $"Lease started: {lease.Number} {lease.Name}, {lease.Lessor}", lease.CreatedById,
                    ("rightOfUse", cost, company.LedgerCurrencyId), ("liability", debt, lease.CurrencyId), ("startCosts", lease.StartCosts, lease.CurrencyId), ("incentive", lease.Incentive, lease.CurrencyId)),
                    [new() { CompanyId = companyId, AssetId = asset.Id, Kind = FinanceAssetMoveKind.LeaseStart, Cost = cost }], [new() { CompanyId = companyId, LeaseId = lease.Id, TermsId = lease.TermsId, Amount = debt, Value = value }]);
                if (posted.IsFailure) return posted.Error;
            }
            (lease.Status, lease.DecidedAt, lease.DecidedById) = (FinanceLeaseStatus.Active, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    private static FinanceAssetPlan Plan(int months) => new() { Method = FinanceDepreciationMethod.StraightLine, Months = months };

    private static FinanceEvent Fact(FinanceLease lease, FinanceEventType type, string key, DateOnly date, string description, Guid person, params (string Name, decimal Amount, Guid Currency)[] amounts) => new()
    {
        CompanyId = lease.CompanyId, Type = type, SourceKey = key, EffectKey = key, Date = date, Reference = lease.Number, Description = description.Length > 500 ? description[..500] : description, CreatedById = person,
        Amounts = amounts.Where(item => item.Amount != 0).Select(item => new FinanceEventAmount { Name = item.Name, Amount = item.Amount, CurrencyId = item.Currency }).ToList(),
    };

    private static string Key(FinanceLeaseChangeKind kind) => kind switch { FinanceLeaseChangeKind.Payment => PermissionKeys.CanRecordFinanceLeasePayment, FinanceLeaseChangeKind.Terms => PermissionKeys.CanChangeFinanceLease, _ => PermissionKeys.CanEndFinanceLease };

    public Task<Result<Guid>> Ask(Guid companyId, Guid leaseId, FinanceLeaseChangeKind kind, FinanceLeaseChangeRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, Key(kind), actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceLeaseChanges.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = FinanceAssets.Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var lease = await db.FinanceLeases.Include(item => item.Terms).FirstOrDefaultAsync(item => item.Id == leaseId && item.CompanyId == companyId);
            if (lease is null) return NoLease;
            var terms = kind == FinanceLeaseChangeKind.Terms;
            var change = new FinanceLeaseChange
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, LeaseId = leaseId, Lease = lease, Kind = kind, Date = request.Date, Reason = reason, Amount = request.Amount, YearRate = terms ? request.YearRate : null,
                EndsOn = terms ? request.EndsOn ?? lease.EndsOn : null, Payments = terms ? request.Payments ?? [] : [], GivenBack = terms ? request.GivenBack : 0, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var work = await Work(company, lease, change);
            if (work.IsFailure) return work.Error;
            db.FinanceLeaseChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    private sealed class Outcome
    {
        public FinanceEvent Fact { get; set; }
        public FinanceAssetMove AssetMove { get; set; }
        public FinanceLeaseMove LeaseMove { get; set; }
        public FinanceLeaseTerms Terms { get; set; }
        public FinanceAssetTerms AssetTerms { get; set; }
    }

    private async Task<Result<Outcome>> Work(FinanceCompany company, FinanceLease lease, FinanceLeaseChange change)
    {
        if (lease.Status != FinanceLeaseStatus.Active) return Error.Conflict("FinanceLedger.LeaseStatus", "Only an approved lease that has not ended can change.");
        if (change.Date.Year is < 2000 or > 2100) return Wrong("Date", "Choose the day.");
        if (await db.FinanceLeaseChanges.AnyAsync(item => item.LeaseId == lease.Id && item.Id != change.Id && item.Status == FinanceAssetChangeStatus.AwaitingApproval && (change.Kind != FinanceLeaseChangeKind.Payment || item.Kind != FinanceLeaseChangeKind.Payment)))
            return Error.Conflict("FinanceLedger.LeaseWaiting", "Another request about this lease waits for approval. Decide it first.");
        if (change.Date < lease.Terms.FromDate) return Wrong("Date", $"The terms of now started on {lease.Terms.FromDate:d MMMM yyyy}. Choose that day or a later one.");
        return change.Kind switch
        {
            FinanceLeaseChangeKind.Payment => await Pay(company, lease, change),
            FinanceLeaseChangeKind.Terms or FinanceLeaseChangeKind.End => await Alter(company, lease, change),
            _ => Wrong("LeaseChange", "Choose what happened to the lease."),
        };
    }

    private async Task<Result<Outcome>> Pay(FinanceCompany company, FinanceLease lease, FinanceLeaseChange change)
    {
        if (change.Amount <= 0 || !Money(change.Amount)) return Wrong("Amount", "Enter what was paid, above zero and with at most two decimals.");
        var rate = await ledger.RateOn(company, lease.CurrencyId, change.Date);
        if (rate.IsFailure) return rate.Error;
        var value = FinanceLedgerService.InLedger(change.Amount, lease.CurrencyId, rate.Value.Rate, company.LedgerDecimals);
        var move = new FinanceLeaseMove { CompanyId = company.Id, LeaseId = lease.Id, TermsId = lease.TermsId, PaidAmount = change.Amount, PaidOn = change.Date };
        string name;
        if (lease.Exemption != FinanceLeaseExemption.None) (name, move.Rent) = (lease.Factory ? "rentFactory" : "rent", value);
        else
        {
            var paid = await db.FinanceLeaseMoves.AsNoTracking().Where(item => item.LeaseId == lease.Id && item.TermsId == lease.TermsId && item.PaidOn != null).Select(item => new FinanceLeasePayment { Date = item.PaidOn!.Value, Amount = item.PaidAmount }).ToListAsync();
            paid.Add(new() { Date = change.Date, Amount = change.Amount });
            var left = FinanceLeaseMath.Rounded(FinanceLeaseMath.Debt(lease.Terms, paid, paid.Max(item => FinanceLeaseMath.PaidAt(lease.Terms.FromDate, item.Date))));
            if (left < 0) return Wrong("Amount", $"That is {-left:#,##0.00} more than the lease still owes. Change the terms first when the contract changed.");
            (name, move.Amount, move.Value, move.Paid) = ("debt", -change.Amount, -value, value);
        }
        return new Outcome { LeaseMove = move, Fact = Fact(lease, FinanceEventType.LeasePaid, $"lease-change:{change.Id}", change.Date, $"Lease payment: {lease.Number} {lease.Name}. {change.Reason}", change.CreatedById, (name, change.Amount, lease.CurrencyId)) };
    }

    /// <summary>
    /// A new contract, a part given back, or the end. It starts on the first day of a month, when everything before is charged, so the
    /// books and the contract say the same on that day. A part given back takes its share of the asset and the debt, and the difference is
    /// a result; what is left of the change in the debt goes to the asset.
    /// </summary>
    private async Task<Result<Outcome>> Alter(FinanceCompany company, FinanceLease lease, FinanceLeaseChange change)
    {
        var ends = change.Kind == FinanceLeaseChangeKind.End;
        if (change.Date.Day != 1) return Wrong("Date", "Choose the first day of a month. The months before it are charged under the terms of now.");
        if (change.Date <= lease.Terms.FromDate) return Wrong("Date", "Choose a month after the one in which the terms of now started.");
        if (change.Amount < 0 || !Money(change.Amount)) return Wrong("Amount", "Enter what was paid for ending it as zero or more, with at most two decimals.");
        if (lease.Exemption != FinanceLeaseExemption.None)
            return !ends ? Error.Conflict("FinanceLedger.LeaseExemption", "This lease is not on the balance sheet. End it, and enter the changed contract as a new lease.")
                : change.Amount != 0 ? Wrong("Amount", "Record what was paid for ending it as a payment.") : new Outcome();
        if (!ends && change.Amount != 0) return Wrong("Amount", "Enter the payments of the new terms in the list.");
        if (await new FinanceAssetRuns(db, ledger, events).Next(company.Id, FinanceAssetRunKind.LeaseInterest) is { } next && next < change.Date) return Error.Conflict("FinanceLedger.LeaseMonths", $"Post the lease interest of {next:MMMM yyyy} first.");
        // A change that was reversed on its own day leaves nothing behind, so it can be done again.
        var since = await db.FinanceLeaseMoves.Where(move => move.LeaseId == lease.Id && move.Entry.Date >= change.Date).Select(move => new { move.Entry.Date, move.Amount, move.Value, move.Paid }).ToListAsync();
        if (since.GroupBy(move => move.Date).Where(day => day.Key > change.Date || day.Sum(move => move.Amount) != 0 || day.Sum(move => move.Value) != 0 || day.Sum(move => move.Paid) != 0).Select(day => (DateOnly?)day.Key).Max() is { } last)
            return Wrong("Date", $"The lease already has an entry of {last:d MMMM yyyy}. Choose the first day of a later month.");
        var before = (await Standing(db, company.Id, change.Date.AddDays(-1), lease.Id)).Single();
        if (before.Amount != before.Target) return Error.Conflict("FinanceLedger.LeaseMonths", "A payment was entered after its month was charged. Post the next month of interest first, and start the change after it.");
        var asset = await db.FinanceAssets.Include(item => item.Terms).SingleAsync(item => item.Id == lease.AssetId);
        if (await db.FinanceAssetChanges.AnyAsync(item => item.AssetId == asset.Id && item.Status == FinanceAssetChangeStatus.AwaitingApproval)) return Error.Conflict("FinanceLedger.AssetWaiting", "A request about the leased asset waits for approval. Decide it first.");
        var stand = await new FinanceAssetWork(db, ledger, company).Stand(asset, change.Date);
        if (stand.IsFailure) return stand.Error;
        var figures = stand.Value.Figures;
        var rate = await ledger.RateOn(company, lease.CurrencyId, change.Date);
        if (rate.IsFailure) return rate.Error;
        decimal Worth(decimal amount) => FinanceLedgerService.InLedger(amount, lease.CurrencyId, rate.Value.Rate, company.LedgerDecimals);
        decimal Cut(decimal amount) => Math.Round(amount, company.LedgerDecimals, MidpointRounding.AwayFromZero);

        var outcome = new Outcome();
        var home = company.LedgerCurrencyId;
        decimal debt, value, cost, depreciation, result;
        if (ends) (debt, value, cost, depreciation, result) = (-before.Amount, -before.Value, -figures.Cost, -figures.Depreciation, before.Value - figures.Value - Worth(change.Amount));
        else
        {
            if (change.GivenBack is < 0 or >= 1) return Wrong("LeaseGivenBack", "The part given back is from 0% to below 100%. End the lease when all of it goes back.");
            if (change.YearRate is not null && Rate(change.YearRate) is { } wrong) return wrong;
            if (change.EndsOn is not { } to || to < change.Date || to > change.Date.AddYears(100)) return Wrong("Date", "Choose the new last day of the lease, after the change.");
            if (Payments(change.Payments, change.Date, to) is { } payments) return payments;
            var months = lease.PurchaseOption ? asset.Terms.Months!.Value - FinanceDepreciation.Between(asset.Terms.FromMonth, change.Date) : Covers(change.Date, to);
            outcome.Terms = Terms(company.Id, lease.Id, change.Date, to, change.YearRate ?? lease.Terms.YearRate, change.Payments, Math.Max(1, months));
            var (backDebt, backValue, backCost, backDepreciation) = (FinanceLeaseMath.Rounded(before.Amount * change.GivenBack), Cut(before.Value * change.GivenBack), Cut(figures.Cost * change.GivenBack), Cut(figures.Depreciation * change.GivenBack));
            var grown = FinanceLeaseMath.Rounded(outcome.Terms.Opening) - (before.Amount - backDebt);
            // The asset cannot be worth less than nothing: what does not fit is a gain.
            var toAsset = Math.Max(Worth(grown), -(figures.Value - (backCost - backDepreciation)));
            (debt, value, cost, depreciation) = (grown - backDebt, Worth(grown) - backValue, toAsset - backCost, -backDepreciation);
            result = backValue - (backCost - backDepreciation) + toAsset - Worth(grown);
            if (figures.Cost + cost < figures.Depreciation + depreciation) return Wrong("LeasePayments", "The leased asset would be worth less than nothing. Check the payments.");
            outcome.AssetTerms = FinanceAssetChanges.Terms(company.Id, asset.Id, change.Date, Plan(Math.Max(1, months)), figures.Value + cost - depreciation);
        }
        var changed = cost - depreciation;
        var paidValue = ends ? Worth(change.Amount) : 0;
        outcome.LeaseMove = new() { CompanyId = company.Id, LeaseId = lease.Id, TermsId = outcome.Terms?.Id ?? lease.TermsId, Amount = debt, Value = value, Result = result, Paid = paidValue };
        if (cost != 0 || depreciation != 0) outcome.AssetMove = new() { CompanyId = company.Id, AssetId = asset.Id, Kind = ends ? FinanceAssetMoveKind.LeaseEnd : FinanceAssetMoveKind.LeaseChange, Cost = cost, Depreciation = depreciation };
        outcome.Fact = Fact(lease, FinanceEventType.LeaseChanged, $"lease-change:{change.Id}", change.Date, $"{(ends ? "Lease ended" : "Lease changed")}: {lease.Number} {lease.Name}. {change.Reason}", change.CreatedById,
            (changed > 0 ? "rightOfUseUp" : "rightOfUseDown", Math.Abs(changed), home), (value > 0 ? "liabilityUp" : "liabilityDown", Math.Abs(value), home), ("paid", ends ? change.Amount : 0, lease.CurrencyId), (result > 0 ? "gain" : "loss", Math.Abs(result), home));
        if (outcome.Fact.Amounts.Count == 0 && !ends) return Wrong("LeaseChange", "With these payments nothing changes.");
        return outcome;
    }

    public Task<Result<Guid>> RejectChange(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinanceLeaseChange, actor, companyId, async () =>
        {
            var reason = FinanceAssets.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var change = await db.FinanceLeaseChanges.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (change is null) return NoChange;
            if (change.Status != FinanceAssetChangeStatus.AwaitingApproval) return Decided;
            (change.Status, change.DecidedAt, change.DecidedById, change.DecisionReason) = (FinanceAssetChangeStatus.Rejected, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    public Task<Result<Guid>> ApproveChange(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinanceLeaseChange, actor, companyId, async () =>
        {
            var change = await db.FinanceLeaseChanges.Include(item => item.Lease).ThenInclude(item => item.Terms).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (change is null) return NoChange;
            if (change.Status != FinanceAssetChangeStatus.AwaitingApproval) return Decided;
            if (change.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a request you made.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var lease = change.Lease;
            var worked = await Work(company, lease, change);
            if (worked.IsFailure) return worked.Error;
            var work = worked.Value;
            var asset = change.Kind != FinanceLeaseChangeKind.Payment && lease.AssetId is not null ? await db.FinanceAssets.SingleAsync(item => item.Id == lease.AssetId) : null;
            (change.BeforeTermsId, change.BeforeAssetTermsId) = (lease.TermsId, asset?.TermsId);
            if (work.Terms is not null) db.FinanceLeaseTerms.Add(work.Terms);
            if (work.AssetTerms is not null) db.FinanceAssetTerms.Add(work.AssetTerms);
            await db.SaveChangesAsync();
            if (work.Fact?.Amounts.Count > 0)
            {
                var posted = await FinanceAssetLedger.Post(db, events, work.Fact, work.AssetMove is null ? [] : [work.AssetMove], [work.LeaseMove]);
                if (posted.IsFailure) return posted.Error;
                change.EntryId = posted.Value;
            }
            if (work.Terms is not null) (lease.TermsId, lease.EndsOn, asset!.TermsId) = (work.Terms.Id, work.Terms.EndsOn, work.AssetTerms.Id);
            if (change.Kind == FinanceLeaseChangeKind.End)
            {
                (lease.Status, lease.EndedOn) = (FinanceLeaseStatus.Ended, change.Date.AddDays(-1));
                if (asset is not null) (asset.Status, asset.DisposedOn) = (FinanceAssetStatus.Disposed, change.Date);
            }
            if (asset is not null) (asset.Version, asset.UpdatedAt, asset.UpdatedById) = (asset.Version + 1, DateTime.UtcNow, actor);
            (change.Status, change.AfterTermsId, change.DecidedAt, change.DecidedById) = (FinanceAssetChangeStatus.Approved, lease.TermsId, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });
}
