using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceFundingRules;

namespace APP.Services.FinanceLedger;

/// <summary>Bank facilities, their dated limits and what loans, credits and guarantees take of them.</summary>
public sealed class FinanceFacilities(ApplicationDbContext db, FinanceLedgerService ledger)
{
    internal static readonly Error NoFacility = Error.NotFound("FinanceLedger.Facility", "The facility was not found.");

    public async Task<Result<List<FinanceFacilityDto>>> List(Guid companyId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var facilities = await Read().Where(item => item.CompanyId == companyId).OrderBy(item => item.ClosedOn != null).ThenBy(item => item.Name).ToListAsync();
        var uses = await Uses(companyId, asOf, null);
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var rows = new List<FinanceFacilityDto>();
        foreach (var facility in facilities) rows.Add(await Row(company, facility, uses.GetValueOrDefault(facility.Id) ?? [], asOf));
        return rows;
    }

    private IQueryable<FinanceFacility> Read() => db.FinanceFacilities.AsNoTracking().Include(item => item.Bank).Include(item => item.Currency)
        .Include(item => item.Limits).ThenInclude(item => item.CreatedBy).Include(item => item.Limits).ThenInclude(item => item.DecidedBy);

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceFacilityRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceFacility, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceFacilities.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var name = Text(request.Name);
            if (name is null || name.Length > 200) return Error.Validation("FinanceLedger.FacilityName", "Name the facility, within 200 characters.");
            if (Text(request.Reference)?.Length > 100 || Text(request.Security)?.Length > 1000) return Error.Validation("FinanceLedger.FacilityText", "Keep the reference within 100 characters and the security within 1,000.");
            if (request.WarnAtPercent is < 1 or > 100) return Error.Validation("FinanceLedger.FacilityWarn", "Warn from 1 to 100 percent of the limit.");
            if (Wrong(request.Limit, request.FromDate, request.ExpiresOn) is { } wrong) return wrong;
            if (!await db.FinanceParties.AnyAsync(item => item.Id == request.BankId && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Bank", "Choose the bank or lender from the names of this company.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency from the list.");
            if (await db.FinanceFacilities.AnyAsync(item => item.CompanyId == companyId && item.Name == name)) return Error.Conflict("FinanceLedger.FacilityName", "A facility with this name already exists.");
            var facility = new FinanceFacility
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Name = name, Reference = Text(request.Reference), BankId = request.BankId, CurrencyId = request.CurrencyId,
                Security = Text(request.Security), WarnAtPercent = request.WarnAtPercent, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceFacilities.Add(facility);
            db.FinanceFacilityLimits.Add(Version(facility.Id, 1, request.FromDate, request.Limit, request.ExpiresOn, null, actor));
            await db.SaveChangesAsync();
            return facility.Id;
        });

    private static Error Wrong(decimal limit, DateOnly from, DateOnly expires) =>
        !Money(limit) ? Error.Validation("FinanceLedger.FacilityLimit", "Enter a limit above zero with at most 2 decimals.")
        : !Day(from) || !Day(expires) || expires <= from ? Error.Validation("FinanceLedger.FacilityDates", "The facility must end after the day the limit starts.") : null;

    private static FinanceFacilityLimit Version(Guid facility, int version, DateOnly from, decimal limit, DateOnly expires, string reason, Guid actor) => new()
    {
        Id = Guid.NewGuid(), FacilityId = facility, Version = version, FromDate = from, Limit = limit, ExpiresOn = expires, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor,
    };

    public Task<Result<Guid>> ChangeLimit(Guid companyId, Guid id, ChangeFinanceFacilityLimitRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceFacilityLimit, actor, companyId, async () =>
        {
            var reason = Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (Wrong(request.Limit, request.FromDate, request.ExpiresOn) is { } wrong) return wrong;
            var facility = await db.FinanceFacilities.Include(item => item.Limits).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (facility is null) return NoFacility;
            if (facility.ClosedOn is not null) return Error.Conflict("FinanceLedger.FacilityClosed", "This facility is closed.");
            if (facility.Limits.Any(item => item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.FacilityWaiting", "A limit is already waiting for approval. Decide it first.");
            if (facility.Limits.Any(item => item.Status == FinanceDecision.Approved && item.FromDate > request.FromDate)) return Error.Validation("FinanceLedger.FacilityDates", "A later limit is already approved. Start this one after it.");
            var made = Version(id, facility.Limits.Max(item => item.Version) + 1, request.FromDate, request.Limit, request.ExpiresOn, reason, actor);
            db.FinanceFacilityLimits.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid limitId, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceFacilityLimit : PermissionKeys.CanRejectFinanceFacilityLimit, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var limit = await db.FinanceFacilityLimits.FirstOrDefaultAsync(item => item.Id == limitId && item.Facility.CompanyId == companyId);
            if (limit is null) return NoFacility;
            if (limit.Status != FinanceDecision.AwaitingApproval) return Decided;
            if (decision == FinanceDecision.Approved && await Another(db, companyId, "facility-limit", limit.CreatedById, actor, limit.CreatedAt) is { } own) return own;
            (limit.Status, limit.DecidedAt, limit.DecidedById, limit.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return limit.Id;
        });

    public Task<Result<Guid>> Close(Guid companyId, Guid id, CloseFinanceFacilityRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCloseFinanceFacility, actor, companyId, async () =>
        {
            var facility = await db.FinanceFacilities.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (facility is null) return NoFacility;
            if (facility.ClosedOn is not null) return Error.Conflict("FinanceLedger.FacilityClosed", "This facility is closed.");
            if (!Day(request.Date)) return Error.Validation("FinanceLedger.FacilityDates", "Choose the day it closed.");
            if (await db.FinanceFundings.Where(item => item.FacilityId == id && item.Status != FinanceFundingStatus.Closed && item.Status != FinanceFundingStatus.Rejected && item.Status != FinanceFundingStatus.Cancelled)
                    .Select(item => item.Number).FirstOrDefaultAsync() is { } open) return Error.Conflict("FinanceLedger.FacilityUsed", $"{open} still uses this facility. Close it first.");
            (facility.ClosedOn, facility.ClosedById) = (request.Date, actor);
            await db.SaveChangesAsync();
            return facility.Id;
        });

    /// <summary>
    /// What each loan, credit and guarantee takes of its facility on a day, in its own currency. A letter of credit counts with its whole
    /// open amount until it is paid or closed, because the bank must pay it whenever the papers are right.
    /// </summary>
    internal async Task<Dictionary<Guid, List<FinanceFacilityUseDto>>> Uses(Guid companyId, DateOnly asOf, Guid? facilityId)
    {
        var fundings = await db.FinanceFundings.AsNoTracking().Include(item => item.Terms).Include(item => item.Steps).Include(item => item.Currency).AsSplitQuery()
            .Where(item => item.CompanyId == companyId && item.FacilityId != null && (facilityId == null || item.FacilityId == facilityId) && item.StartDate <= asOf
                && item.Status != FinanceFundingStatus.AwaitingApproval && item.Status != FinanceFundingStatus.Rejected && item.Status != FinanceFundingStatus.Cancelled).ToListAsync();
        var ids = fundings.Select(item => item.Id).ToList();
        var owed = await db.FinanceFundingMoves.AsNoTracking().Where(move => ids.Contains(move.FundingId) && move.Entry.Date <= asOf && (Principal.Contains(move.Role) || move.Role == FinanceAccountRole.AcceptedBills))
            .GroupBy(move => new { move.FundingId, move.Role }).Select(group => new { group.Key.FundingId, group.Key.Role, Amount = -group.Sum(move => move.Amount) }).ToListAsync();
        return fundings.Select(item =>
        {
            var terms = item.On(asOf); var open = item.ClosedOn is null || item.ClosedOn > asOf;
            // By date, with the undoing steps, so an earlier day keeps what it showed.
            decimal Sum(FinanceFundingStepKind kind) => item.Steps.Where(step => step.Kind == kind && step.Date <= asOf).Sum(step => step.Amount);
            decimal used, reserved = 0;
            if (FinanceFundingLedger.IsLoan(item.Kind))
            {
                used = owed.Where(row => row.FundingId == item.Id && Principal.Contains(row.Role)).Sum(row => row.Amount);
                // The credit it will pay counts already.
                if (open && item.PaysId is null) reserved = Math.Max(0, terms.Amount - (item.Revolving ? used : Sum(FinanceFundingStepKind.Drawn)));
            }
            else if (item.Kind == FinanceFundingKind.ImportCollection) used = owed.Where(row => row.FundingId == item.Id && row.Role == FinanceAccountRole.AcceptedBills).Sum(row => row.Amount);
            else
            {
                var left = open ? Math.Max(0, terms.Ceiling() - Sum(FinanceFundingStepKind.Paid) - Sum(FinanceFundingStepKind.Called)) : 0;
                (used, reserved) = item.IssuedOn <= asOf ? (left, 0m) : (0m, left);
            }
            return (item.FacilityId, Use: new FinanceFacilityUseDto
            {
                FundingId = item.Id, Kind = item.Kind, Number = item.Number, Used = used, Reserved = reserved,
                Currency = new() { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol },
            });
        }).Where(row => row.Use.Used != 0 || row.Use.Reserved != 0).GroupBy(row => row.FacilityId!.Value).ToDictionary(group => group.Key, group => group.Select(row => row.Use).OrderBy(use => use.Number).ToList());
    }

    private async Task<FinanceFacilityDto> Row(FinanceCompany company, FinanceFacility item, List<FinanceFacilityUseDto> uses, DateOnly asOf)
    {
        var limit = LimitOn(item, asOf);
        var row = new FinanceFacilityDto
        {
            Id = item.Id, Name = item.Name, Reference = item.Reference, Bank = item.Bank.Name, Security = item.Security, WarnAtPercent = item.WarnAtPercent, ClosedOn = item.ClosedOn,
            Currency = new() { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, Limit = limit?.Limit, ExpiresOn = limit?.ExpiresOn, Uses = uses,
            Limits = item.Limits.OrderByDescending(version => version.Version).Select(version => new FinanceFacilityLimitDto
            {
                Id = version.Id, Version = version.Version, FromDate = version.FromDate, Limit = version.Limit, ExpiresOn = version.ExpiresOn, Reason = version.Reason, Status = version.Status, CreatedById = version.CreatedById,
                CreatedBy = $"{version.CreatedBy.FirstName} {version.CreatedBy.LastName}", DecidedBy = version.DecidedBy is null ? null : $"{version.DecidedBy.FirstName} {version.DecidedBy.LastName}", DecisionReason = version.DecisionReason,
            }).ToList(),
        };
        foreach (var waiting in item.Limits.Where(version => version.Status == FinanceDecision.AwaitingApproval))
            row.Limits.Single(version => version.Id == waiting.Id).OwnMayApprove = await OwnMayApprove(db, company.Id, "facility-limit", waiting.CreatedAt);
        decimal used = 0, reserved = 0;
        foreach (var use in uses)
        {
            var (a, b) = (await Convert(company, use.Used, use.Currency.Id, item.CurrencyId, asOf), await Convert(company, use.Reserved, use.Currency.Id, item.CurrencyId, asOf));
            if (a.IsFailure || b.IsFailure) { row.RateMissing = (a.IsFailure ? a : b).Errors[0].Description; return row; }
            used += a.Value; reserved += b.Value;
        }
        (row.Used, row.Reserved, row.Available) = (used, reserved, limit is null ? null : limit.Limit - used - reserved);
        row.Warn = item.ClosedOn is null && used + reserved > 0 && (limit is null || limit.ExpiresOn < asOf || used + reserved >= limit.Limit * item.WarnAtPercent / 100m);
        return row;
    }

    internal static FinanceFacilityLimit LimitOn(FinanceFacility facility, DateOnly date) =>
        facility.Limits.Where(item => item.Status == FinanceDecision.Approved && item.FromDate <= date).MaxBy(item => (item.FromDate, item.Version));

    internal async Task<Result<decimal>> Convert(FinanceCompany company, decimal amount, Guid from, Guid to, DateOnly date)
    {
        if (from == to || amount == 0) return amount;
        var first = await ledger.RateOn(company, from, date); if (first.IsFailure) return first.Error;
        var second = await ledger.RateOn(company, to, date); if (second.IsFailure) return second.Error;
        var middle = first.Value.Rate is not { } rate ? amount : rate.BaseCurrencyId == from ? amount * rate.Rate : amount / rate.Rate;
        return FinanceLoanMath.Cents(second.Value.Rate is not { } other ? middle : other.BaseCurrencyId == to ? middle / other.Rate : middle * other.Rate);
    }

    /// <summary>Why a facility cannot carry an amount more, with everything recorded so far, or null when it can.</summary>
    internal async Task<Error> Refused(Guid companyId, Guid facilityId, DateOnly date, decimal more, Guid currency)
    {
        var facility = await db.FinanceFacilities.AsNoTracking().Include(item => item.Limits).Include(item => item.Currency).FirstOrDefaultAsync(item => item.Id == facilityId && item.CompanyId == companyId);
        if (facility is null) return NoFacility;
        if (facility.ClosedOn is not null) return Error.Conflict("FinanceLedger.FacilityClosed", $"{facility.Name} is closed.");
        if (LimitOn(facility, date) is not { } limit) return Error.Conflict("FinanceLedger.FacilityLimit", $"{facility.Name} has no approved limit on {date:d MMMM yyyy}.");
        if (limit.ExpiresOn < date) return Error.Conflict("FinanceLedger.FacilityLimit", $"{facility.Name} ended on {limit.ExpiresOn:d MMMM yyyy}.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        decimal taken = 0;
        foreach (var (amount, from) in ((await Uses(companyId, new(2100, 12, 31), facilityId)).GetValueOrDefault(facilityId) ?? []).Select(use => (use.Used + use.Reserved, use.Currency.Id)).Append((more, currency)))
        {
            var part = await Convert(company, amount, from, facility.CurrencyId, date);
            if (part.IsFailure) return part.Error;
            taken += part.Value;
        }
        return taken <= limit.Limit ? null
            : Error.Conflict("FinanceLedger.FacilityLimit", $"This would take {facility.Name} to {taken:#,##0.00} {facility.Currency.Symbol}, above its limit of {limit.Limit:#,##0.00}.");
    }
}
