using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Everything that can happen to an asset. One person asks and another approves; the approval posts the entry and saves the
/// register in one step, or refuses with the reason. The amounts are worked out by <see cref="FinanceAssetWork"/>.
/// </summary>
public sealed class FinanceAssetChanges(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events, IFinanceAssetAmount amount)
{
    private static readonly Error NoChange = Error.NotFound("FinanceLedger.AssetChange", "The request was not found.");

    /// <summary>The key each kind of request needs. The controller names the same one.</summary>
    public static string Key(FinanceAssetChangeKind kind) => kind switch
    {
        FinanceAssetChangeKind.Buy => PermissionKeys.CanCreateFinanceAsset, FinanceAssetChangeKind.TakeOn => PermissionKeys.CanTakeOnFinanceAsset, FinanceAssetChangeKind.AddCost => PermissionKeys.CanAddFinanceAssetCost,
        FinanceAssetChangeKind.PutInUse => PermissionKeys.CanPutFinanceAssetInUse, FinanceAssetChangeKind.ChangeTerms => PermissionKeys.CanChangeFinanceAssetLife, FinanceAssetChangeKind.Revalue => PermissionKeys.CanRevalueFinanceAsset,
        FinanceAssetChangeKind.Impair => PermissionKeys.CanImpairFinanceAsset, FinanceAssetChangeKind.Restore => PermissionKeys.CanRestoreFinanceAssetValue, FinanceAssetChangeKind.Dispose => PermissionKeys.CanDisposeFinanceAsset,
        FinanceAssetChangeKind.Move => PermissionKeys.CanMoveFinanceAsset, _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static FinanceAssetTerms Terms(Guid companyId, Guid assetId, DateOnly fromMonth, FinanceAssetPlan plan, decimal value) => new()
    {
        Id = Guid.NewGuid(), CompanyId = companyId, AssetId = assetId, FromMonth = FinanceDepreciation.MonthOf(fromMonth), Method = plan.Method, Base = value, Residual = Math.Min(plan.Residual, value), CreatedAt = DateTime.UtcNow,
        Months = plan.Method is FinanceDepreciationMethod.StraightLine or FinanceDepreciationMethod.ReducingBalance ? plan.Months : null,
        YearRate = plan.Method == FinanceDepreciationMethod.ReducingBalance ? plan.YearRate : null, Units = plan.Method == FinanceDepreciationMethod.Units ? plan.Units : null,
    };

    private static Error Wrong(Guid requestId, DateOnly date, string reason) =>
        requestId == Guid.Empty ? Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.")
        : date.Year is < 2000 or > 2100 ? Error.Validation("FinanceLedger.Date", "Choose the day it happened.") : FinanceLedgerService.ReasonRefused(true, reason);

    private Task<Guid?> Sent(Guid companyId, Guid requestId) => db.FinanceAssetChanges.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    /// <summary>Registers an asset and its major parts, and asks for its approval.</summary>
    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceAssetRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, Key(request.TakeOn ? FinanceAssetChangeKind.TakeOn : FinanceAssetChangeKind.Buy), actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var reason = FinanceAssets.Text(request.Reason);
            if (Wrong(request.RequestId, request.Date, reason) is { } wrong) return wrong;
            string name = FinanceAssets.Text(request.Name), number = FinanceAssets.Text(request.Number), serial = FinanceAssets.Text(request.SerialNumber), note = FinanceAssets.Text(request.Note);
            if (FinanceAssets.Described(name, serial, note) is { } described) return described;
            if (number?.Length > 30 || number?.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '.' or '/') == false) return Error.Validation("FinanceLedger.AssetNumber", "Use up to 30 letters, digits, dots, dashes or slashes for the number.");
            if (number is not null && await db.FinanceAssets.AnyAsync(item => item.CompanyId == companyId && item.Number.ToLower() == number.ToLower())) return Error.Conflict("FinanceLedger.AssetNumber", $"There is already an asset {number}.");
            var chosen = await db.FinanceAssetClasses.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.ClassId && item.CompanyId == companyId && item.ClosedAt == null);
            if (chosen is null || chosen.Kind == FinanceAssetKind.RightOfUse) return Error.Validation("FinanceLedger.AssetClass", "Choose an open asset class. The right to use a leased thing comes from its lease.");
            if (request.ParentId is not null && !await db.FinanceAssets.AnyAsync(item => item.Id == request.ParentId && item.CompanyId == companyId && item.ParentId == null && item.Kind == chosen.Kind && (item.Status == FinanceAssetStatus.InUse || item.Status == FinanceAssetStatus.UnderConstruction)))
                return Error.Validation("FinanceLedger.AssetParent", "Choose the asset it is a part of. A part has no parts, and is of the same kind.");
            if (request.ParentId is not null && request.Parts?.Count > 0) return Error.Validation("FinanceLedger.AssetParent", "A part has no parts of its own.");
            if (await FinanceAssets.EquipmentRefused(db, companyId, null, request.ParentId is null, request.EquipmentId) is { } equipment) return equipment;
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            if (await FinanceAssetRules.OfClass(db, companyId, chosen.Id, request.Date) is not { } rules) return FinanceAssetRules.NoRules(chosen.Name);
            var tax = FinanceAssets.Text(request.TaxClass) ?? rules.TaxClass;
            if (tax is not null && FinanceTaxRules.Of(company)?.Class(tax) is null) return Error.Validation("FinanceLedger.TaxClass", "Choose a class of the tax book.");
            var details = request.Details ?? new();
            if (details.Plan is null) return Error.Validation("FinanceLedger.AssetPlan", "Choose how it is depreciated.");
            if (Place(details) is { } place) return place;
            if (details.DepartmentId is not null && !await db.Departments.AnyAsync(item => item.Id == details.DepartmentId)) return Error.Validation("FinanceLedger.Department", "Choose the department from the list.");

            FinanceAsset Made(string itsNumber, string itsName, string itsSerial, FinanceAssetPlan plan, Guid? parent) => new()
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Number = itsNumber, Name = itsName, ClassId = chosen.Id, Kind = chosen.Kind, ParentId = parent, AcquiredOn = request.TakeOn ? details.ReadyOn ?? request.Date : request.Date,
                ReadyOn = details.ReadyOn, Factory = request.Factory ?? rules.Factory, Plan = plan, Location = FinanceAssets.Text(details.Location), DepartmentId = details.DepartmentId, Custodian = FinanceAssets.Text(details.Custodian), SerialNumber = itsSerial,
                Note = note, EquipmentId = request.EquipmentId, TaxClass = tax, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var asset = Made(number ?? await NextNumber(companyId), name, serial, details.Plan, request.ParentId);
            var parts = new List<FinanceAsset>();
            details.Parts = [];
            foreach (var part in request.Parts ?? [])
            {
                if (FinanceAssets.Described(FinanceAssets.Text(part.Name), FinanceAssets.Text(part.SerialNumber), null) is { } unnamed) return unnamed;
                var made = Made($"{asset.Number}-{parts.Count + 1}", part.Name.Trim(), FinanceAssets.Text(part.SerialNumber), part.Plan, asset.Id);
                parts.Add(made);
                details.Parts.Add(new() { AssetId = made.Id, Amount = part.Amount, Depreciated = part.Depreciated });
            }
            if (parts.Count > 20) return Error.Validation("FinanceLedger.AssetParts", "Register at most 20 parts at once.");
            db.FinanceAssets.Add(asset); db.FinanceAssets.AddRange(parts);
            var change = Asked(companyId, asset.Id, request.TakeOn ? FinanceAssetChangeKind.TakeOn : FinanceAssetChangeKind.Buy, request.RequestId, request.Date, reason, details, actor);
            change.Asset = asset;
            var work = await new FinanceAssetWork(db, ledger, company).Of(change, [asset, .. parts]);
            if (work.IsFailure) return work.Error;
            if (!request.TakeOn && request.ParentId is null && await amount.On(companyId, request.Date) is { } smallest && work.Value.Moves.Sum(move => move.Cost) < smallest)
                return Error.Validation("FinanceLedger.AssetSmallest", $"The company keeps assets from {smallest:#,0.####} in the ledger currency. Enter this purchase as an expense.");
            db.FinanceAssetChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    private static Error Place(FinanceAssetChangeDetails details) => details.Location?.Trim().Length > 200 || details.Custodian?.Trim().Length > 200 ? Error.Validation("FinanceLedger.AssetPlace", "Keep the place and the keeper within 200 characters each.") : null;

    /// <summary>The number after the highest of the form FA-0001. The company's lock keeps two people from getting the same one.</summary>
    private async Task<string> NextNumber(Guid companyId)
    {
        var used = await db.FinanceAssets.Where(item => item.CompanyId == companyId && item.Number.StartsWith("FA-")).Select(item => item.Number).ToListAsync();
        return $"FA-{used.Select(item => int.TryParse(item[3..], out var number) ? number : 0).DefaultIfEmpty().Max() + 1:0000}";
    }

    private static FinanceAssetChange Asked(Guid companyId, Guid assetId, FinanceAssetChangeKind kind, Guid requestId, DateOnly date, string reason, FinanceAssetChangeDetails details, Guid actor) => new()
    {
        Id = Guid.NewGuid(), CompanyId = companyId, RequestId = requestId, AssetId = assetId, Kind = kind, Date = date, Reason = reason, Details = details, CreatedAt = DateTime.UtcNow, CreatedById = actor,
    };

    /// <summary>Asks for one change of an asset in the register. It is worked out now too, so what cannot work is refused before anyone approves it.</summary>
    public Task<Result<Guid>> Ask(Guid companyId, Guid assetId, FinanceAssetChangeKind kind, FinanceAssetChangeRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, Key(kind), actor, companyId, async () =>
        {
            if (kind is FinanceAssetChangeKind.Buy or FinanceAssetChangeKind.TakeOn) return Error.Validation("FinanceLedger.AssetChange", "Register it as a new asset.");
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var reason = FinanceAssets.Text(request.Reason);
            if (Wrong(request.RequestId, request.Date, reason) is { } wrong) return wrong;
            var family = await Family(companyId, assetId);
            if (family.Count == 0) return FinanceAssets.NoAsset;
            var ids = family.Select(item => item.Id).Concat(family[0].ParentId is { } parent ? [parent] : []).ToList();
            if (await db.FinanceAssetChanges.AnyAsync(item => ids.Contains(item.AssetId) && item.Status == FinanceAssetChangeStatus.AwaitingApproval))
                return Error.Conflict("FinanceLedger.AssetWaiting", "Another request about this asset, or the asset it belongs to, waits for approval. Decide it first.");
            var details = request.Details ?? new();
            if (Place(details) is { } place) return place;
            if (details.DepartmentId is not null && !await db.Departments.AnyAsync(item => item.Id == details.DepartmentId)) return Error.Validation("FinanceLedger.Department", "Choose the department from the list.");
            var change = Asked(companyId, assetId, kind, request.RequestId, request.Date, reason, details, actor);
            change.Asset = family[0];
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var work = await new FinanceAssetWork(db, ledger, company).Of(change, family);
            if (work.IsFailure) return work.Error;
            db.FinanceAssetChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    /// <summary>The asset first, then the parts of it that are still there.</summary>
    private async Task<List<FinanceAsset>> Family(Guid companyId, Guid assetId) => (await db.FinanceAssets.Include(item => item.Terms).Where(item => item.CompanyId == companyId && (item.Id == assetId || item.ParentId == assetId && item.Status != FinanceAssetStatus.Disposed && item.Status != FinanceAssetStatus.Refused)).ToListAsync())
        .OrderBy(item => item.Id != assetId).ThenBy(item => item.Number, StringComparer.Ordinal).ToList();

    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinanceAssetChange, actor, companyId, async () =>
        {
            var reason = FinanceAssets.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var change = await db.FinanceAssetChanges.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (change is null) return NoChange;
            if (change.Status != FinanceAssetChangeStatus.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This request is already decided.");
            (change.Status, change.DecidedAt, change.DecidedById, change.DecisionReason) = (FinanceAssetChangeStatus.Rejected, DateTime.UtcNow, actor, reason);
            if (change.Kind is FinanceAssetChangeKind.Buy or FinanceAssetChangeKind.TakeOn)
                foreach (var asset in await Family(companyId, change.AssetId)) (asset.Status, asset.Version) = (FinanceAssetStatus.Refused, asset.Version + 1);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Approves and posts in one step. When it cannot be posted the approval fails with the reason, and nothing changes.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinanceAssetChange, actor, companyId, async () =>
        {
            var change = await db.FinanceAssetChanges.Include(item => item.Asset).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (change is null) return NoChange;
            if (change.Status != FinanceAssetChangeStatus.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This request is already decided.");
            if (change.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a request you made.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var family = await Family(companyId, change.AssetId);
            var worked = await new FinanceAssetWork(db, ledger, company).Of(change, family);
            if (worked.IsFailure) return worked.Error;
            var work = worked.Value;

            if (work.Type is { } type)
            {
                var party = change.Details.PartyId is { } wanted ? await db.FinanceParties.AsNoTracking().FirstOrDefaultAsync(item => item.Id == wanted && item.CompanyId == companyId) : null;
                var posted = await FinanceAssetLedger.Post(db, events, new()
                {
                    CompanyId = companyId, Type = type, SourceKey = $"asset-change:{change.Id}", EffectKey = $"asset-change:{change.Id}", Date = change.Date, Reference = FinanceAssets.Text(change.Details.Document) ?? change.Asset.Number,
                    Description = Said(change), Amounts = work.Amounts, PartyKey = party?.Key, PartyName = party?.Name, DueDate = change.Details.DueDate, CreatedById = change.CreatedById,
                }, work.Moves, []);
                if (posted.IsFailure) return posted.Error;
                change.EntryId = posted.Value;
            }
            else if (change.Details.EntryId is { } entry)
            {
                if (await FinanceAssetLedger.Adopt(db, entry, work.Moves) is { } refused) return refused;
                change.EntryId = entry;
            }
            db.FinanceAssetTerms.AddRange(work.Terms);
            await db.SaveChangesAsync();
            change.Before = work.Touched.Select(item => new FinanceAssetBefore { AssetId = item.Id, Status = item.Status, TermsId = item.TermsId, ReadyOn = item.ReadyOn }).ToList();
            work.Apply();
            foreach (var asset in work.Touched)
            {
                if (work.Terms.FirstOrDefault(item => item.AssetId == asset.Id) is { } terms) asset.TermsId = terms.Id;
                (asset.Version, asset.UpdatedAt, asset.UpdatedById) = (asset.Version + 1, DateTime.UtcNow, actor);
                change.Before.Single(item => item.AssetId == asset.Id).AfterTermsId = asset.TermsId;
            }
            (change.Status, change.DecidedAt, change.DecidedById) = (FinanceAssetChangeStatus.Approved, DateTime.UtcNow, actor);
            if (work.Tax is { } tax && await FinanceAssetTaxItems.Add(db, ledger, company, change.Asset, change, tax.Kind, tax.Amount, tax.Currency, tax.InLedger, change.Details.Plan?.Months ?? change.Asset.Plan?.Months) is { } untaxed) return untaxed;
            await db.SaveChangesAsync();
            return id;
        });

    private static string Said(FinanceAssetChange change)
    {
        var text = $"{change.Kind switch
        {
            FinanceAssetChangeKind.Buy => "Asset bought", FinanceAssetChangeKind.TakeOn => "Asset from before ORYX", FinanceAssetChangeKind.AddCost => "Cost added to asset", FinanceAssetChangeKind.Revalue => "Asset revalued",
            FinanceAssetChangeKind.Impair => "Asset written down", FinanceAssetChangeKind.Restore => "Write-down of asset taken back", _ => "Asset sold or scrapped",
        }}: {change.Asset.Number} {change.Asset.Name}. {change.Reason}";
        return text.Length > 500 ? text[..500] : text;
    }
}
