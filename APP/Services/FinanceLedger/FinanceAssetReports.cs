using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The register beside the ledger, the movement of assets in a period, and what the lease standard asks to show. All from the saved moves.</summary>
public sealed class FinanceAssetReports(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly Error Dates = Error.Validation("FinanceLedger.Date", "Choose a first day and a later last day.");

    /// <summary>Every account behind the register on one day: what the register says, what stands there without it, and the ledger.</summary>
    public async Task<Result<FinanceAssetProofDto>> Proof(Guid companyId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var register = new Dictionary<FinanceAccountRole, decimal>();
        void Add(FinanceAccountRole role, decimal amount) => register[role] = register.GetValueOrDefault(role) + amount;
        var assets = await db.FinanceAssetMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Entry.Date <= asOf).GroupBy(move => move.Asset.Kind)
            .Select(group => new { group.Key, Cost = group.Sum(move => move.Cost), Depreciation = group.Sum(move => move.Depreciation), Reserve = group.Sum(move => move.Reserve) }).ToListAsync();
        foreach (var kind in assets)
            foreach (var (role, amount) in FinanceAssetLedger.Places(new() { Cost = kind.Cost, Depreciation = kind.Depreciation, Reserve = kind.Reserve }, kind.Key)) Add(role, amount);
        Add(FinanceAccountRole.LeaseLiabilities, -await db.FinanceLeaseMoves.Where(move => move.CompanyId == companyId && move.Entry.Date <= asOf).SumAsync(move => move.Value));

        var kept = FinanceAssetLedger.Kept.ToList();
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Role != null && kept.Contains(item.Role.Value)).ToListAsync();
        var ids = accounts.Select(item => item.Id).ToList();
        var lines = await db.FinanceEntryLines.AsNoTracking().Where(line => ids.Contains(line.AccountId) && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf)
            .GroupBy(line => new { line.AccountId, Explained = db.FinanceAssetMoves.Any(move => move.EntryId == line.EntryId) || db.FinanceLeaseMoves.Any(move => move.EntryId == line.EntryId) })
            .Select(group => new { group.Key.AccountId, group.Key.Explained, Amount = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var proof = new FinanceAssetProofDto { AsOf = asOf, Currency = await FinanceAssets.LedgerCurrency(db, companyId) };
        foreach (var role in kept)
        {
            var account = accounts.FirstOrDefault(item => item.Role == role);
            var of = lines.Where(line => line.AccountId == account?.Id).ToList();
            proof.Accounts.Add(new() { Role = role, AccountId = account?.Id, Number = account?.Number, Name = account?.Name, Register = register.GetValueOrDefault(role), Ledger = of.Sum(line => line.Amount), Outside = of.Where(line => !line.Explained).Sum(line => line.Amount) });
        }
        proof.Agrees = proof.Accounts.All(row => row.Register + row.Outside == row.Ledger);
        return proof;
    }

    public async Task<Result<FinanceAssetMovementDto>> Movement(Guid companyId, DateOnly from, DateOnly to, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from > to) return Dates;
        var classes = await db.FinanceAssetClasses.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Kind).ThenBy(item => item.Name).ToListAsync();
        var moves = await db.FinanceAssetMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Entry.Date <= to)
            .Select(move => new { move.AssetId, move.Asset.ClassId, move.Kind, Opening = move.Entry.Date < from, move.Cost, move.Depreciation, move.Asset.ReadyOn, move.Asset.Status }).ToListAsync();
        var movement = new FinanceAssetMovementDto { From = from, To = to, Currency = await FinanceAssets.LedgerCurrency(db, companyId) };
        foreach (var type in classes)
        {
            var of = moves.Where(move => move.ClassId == type.Id).ToList();
            if (of.Count == 0) continue;
            var (before, now) = (of.Where(move => move.Opening).ToList(), of.Where(move => !move.Opening).ToList());
            var row = new FinanceAssetMovementRowDto { Class = type.Name, Kind = type.Kind, CostOpening = before.Sum(move => move.Cost), DepreciationOpening = before.Sum(move => move.Depreciation), CostClosing = of.Sum(move => move.Cost), DepreciationClosing = of.Sum(move => move.Depreciation) };
            foreach (var move in now)
                switch (move.Kind)
                {
                    case FinanceAssetMoveKind.Bought or FinanceAssetMoveKind.TakenOn or FinanceAssetMoveKind.LeaseStart: row.Added += move.Cost; row.DepreciationLeft += move.Depreciation; break;
                    case FinanceAssetMoveKind.Revaluation or FinanceAssetMoveKind.LeaseChange: row.Revalued += move.Cost; row.DepreciationLeft += move.Depreciation; break;
                    case FinanceAssetMoveKind.Depreciation: row.Charged += move.Depreciation; break;
                    case FinanceAssetMoveKind.Impairment or FinanceAssetMoveKind.Restored: row.Impaired += move.Depreciation; break;
                    default: row.CostLeft += move.Cost; row.DepreciationLeft += move.Depreciation; break;
                }
            var assets = of.GroupBy(move => move.AssetId).Select(group => (Value: group.Sum(move => move.Cost - move.Depreciation), Cost: group.Sum(move => move.Cost), Building: group.First().Status != FinanceAssetStatus.Refused && (group.First().ReadyOn is null || group.First().ReadyOn > to))).ToList();
            (row.Assets, row.UnderConstruction) = (assets.Count(asset => asset.Cost != 0), assets.Where(asset => asset.Building).Sum(asset => asset.Value));
            (row.ValueOpening, row.ValueClosing) = (row.CostOpening - row.DepreciationOpening, row.CostClosing - row.DepreciationClosing);
            movement.Classes.Add(row);
        }
        decimal Sum(Func<FinanceAssetMovementRowDto, decimal> of) => movement.Classes.Sum(of);
        movement.Total = new()
        {
            Assets = movement.Classes.Sum(row => row.Assets), CostOpening = Sum(row => row.CostOpening), Added = Sum(row => row.Added), Revalued = Sum(row => row.Revalued), CostLeft = Sum(row => row.CostLeft), CostClosing = Sum(row => row.CostClosing),
            DepreciationOpening = Sum(row => row.DepreciationOpening), Charged = Sum(row => row.Charged), Impaired = Sum(row => row.Impaired), DepreciationLeft = Sum(row => row.DepreciationLeft), DepreciationClosing = Sum(row => row.DepreciationClosing),
            ValueOpening = Sum(row => row.ValueOpening), ValueClosing = Sum(row => row.ValueClosing), UnderConstruction = Sum(row => row.UnderConstruction),
        };
        return movement;
    }

    public async Task<Result<FinanceLeaseDisclosureDto>> Disclosure(Guid companyId, DateOnly from, DateOnly to, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from > to) return Dates;
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var assets = await db.FinanceAssetMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Asset.Kind == FinanceAssetKind.RightOfUse && move.Entry.Date <= to)
            .Select(move => new { Class = move.Asset.Class.Name, move.Kind, Now = move.Entry.Date >= from, move.Cost, move.Depreciation }).ToListAsync();
        var debts = await db.FinanceLeaseMoves.AsNoTracking().Where(move => move.CompanyId == companyId && (move.Entry.Date <= to || move.PaidOn <= to))
            .Select(move => new { move.LeaseId, move.TermsId, move.Lease.Exemption, move.Entry.Date, move.Amount, move.Value, move.Interest, move.Exchange, move.Paid, move.Rent, move.Result, move.PaidAmount, move.PaidOn }).ToListAsync();
        var now = debts.Where(move => move.Date >= from && move.Date <= to).ToList();
        var report = new FinanceLeaseDisclosureDto
        {
            From = from, To = to, Currency = await FinanceAssets.LedgerCurrency(db, companyId), Depreciation = assets.Where(move => move.Now && move.Kind == FinanceAssetMoveKind.Depreciation).Sum(move => move.Depreciation), Interest = now.Sum(move => move.Interest),
            ShortTermRent = now.Where(move => move.Exemption == FinanceLeaseExemption.ShortTerm).Sum(move => move.Rent), LowValueRent = now.Where(move => move.Exemption == FinanceLeaseExemption.LowValue).Sum(move => move.Rent), Exchange = now.Sum(move => move.Exchange),
            GainsAndLosses = now.Sum(move => move.Result), CashPaid = now.Sum(move => move.Paid + move.Rent), AssetsAdded = assets.Where(move => move.Now && move.Kind == FinanceAssetMoveKind.LeaseStart).Sum(move => move.Cost),
            AssetValue = assets.Sum(move => move.Cost - move.Depreciation), Liability = debts.Where(move => move.Date <= to).Sum(move => move.Value),
            Classes = assets.GroupBy(move => move.Class).OrderBy(group => group.Key).Select(group => new FinanceLeaseClassDto { Class = group.Key, Value = group.Sum(move => move.Cost - move.Depreciation), Depreciation = group.Where(move => move.Now && move.Kind == FinanceAssetMoveKind.Depreciation).Sum(move => move.Depreciation) }).ToList(),
        };

        // The terms that were used on the last day, so that an old report never changes.
        var leases = await db.FinanceLeases.AsNoTracking().Where(item => item.CompanyId == companyId && item.Exemption == FinanceLeaseExemption.None && item.StartsOn <= to && (item.Status == FinanceLeaseStatus.Active || item.Status == FinanceLeaseStatus.Ended && item.EndedOn > to)).ToListAsync();
        var ids = leases.Select(item => item.Id).ToList();
        var terms = await db.FinanceLeaseTerms.AsNoTracking().Where(item => ids.Contains(item.LeaseId)).ToListAsync();
        var changes = await db.FinanceLeaseChanges.AsNoTracking().Where(item => ids.Contains(item.LeaseId) && item.Kind == FinanceLeaseChangeKind.Terms && (item.Status == FinanceAssetChangeStatus.Approved || item.Status == FinanceAssetChangeStatus.Reversed)).Select(item => new { item.AfterTermsId, item.Status }).ToListAsync();
        var undone = changes.Where(item => item.Status == FinanceAssetChangeStatus.Reversed).Select(item => item.AfterTermsId).ToHashSet();
        var bands = Enum.GetValues<FinanceLeaseBand>().ToDictionary(band => band, _ => 0m);
        var (year, later) = (to.AddMonths(12), 0m);
        foreach (var lease in leases)
        {
            if (terms.Where(item => item.LeaseId == lease.Id && item.FromDate <= to && !undone.Contains(item.Id)).MaxBy(item => item.FromDate) is not { } used) continue;
            var rate = await ledger.RateOn(company, lease.CurrencyId, to);
            if (rate.IsFailure) { report.Problem = rate.Errors[0].Description; break; }
            decimal Worth(decimal amount) => FinanceLedgerService.InLedger(amount, lease.CurrencyId, rate.Value.Rate, company.LedgerDecimals);
            var paid = debts.Where(move => move.LeaseId == lease.Id && move.TermsId == used.Id && move.PaidOn <= to).Sum(move => move.PaidAmount);
            // What should have been paid by now and was not is due at once.
            bands[FinanceLeaseBand.WithinOneYear] += Worth(used.Payments.Where(item => item.Date <= to).Sum(item => item.Amount) - paid);
            foreach (var payment in used.Payments.Where(item => item.Date > to))
                bands[payment.Date <= year ? FinanceLeaseBand.WithinOneYear : payment.Date <= to.AddMonths(24) ? FinanceLeaseBand.OneToTwoYears : payment.Date <= to.AddMonths(60) ? FinanceLeaseBand.TwoToFiveYears : FinanceLeaseBand.AfterFiveYears] += Worth(payment.Amount);
            later += Worth(FinanceLeaseMath.Rounded(FinanceLeaseMath.Present(year.AddDays(1), used.YearRate, used.Payments.Where(item => item.Date > year))));
        }
        if (report.Problem is not null) return report;
        report.DueLater = Math.Clamp(later, 0, Math.Max(0, report.Liability));
        report.DueWithinAYear = report.Liability - report.DueLater;
        report.Maturity = bands.Select(band => new FinanceLeaseMaturityDto { Band = band.Key, Amount = band.Value }).ToList();
        return report;
    }
}
