using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The asset register: classes, the list, one asset and its history. Changes go through <see cref="FinanceAssetChanges"/>.</summary>
public sealed class FinanceAssets(ApplicationDbContext db)
{
    internal static readonly Error NoAsset = Error.NotFound("FinanceLedger.Asset", "The asset was not found.");
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "This record changed while you were working. Refresh and try again.");

    internal static Task<FinanceOptionDto> LedgerCurrency(ApplicationDbContext db, Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId)
        .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();

    internal static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<Result<FinanceAssetOptionsDto>> Options(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.TaxCurrency).SingleAsync(item => item.Id == companyId);
        return new FinanceAssetOptionsDto
        {
            LedgerCurrency = await LedgerCurrency(db, companyId),
            TaxCurrency = company.TaxCurrency is null ? null : new() { Id = company.TaxCurrency.Id, Name = company.TaxCurrency.Name, Symbol = company.TaxCurrency.Symbol },
            Currencies = await db.Currencies.OrderBy(item => item.Name).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToListAsync(),
            Classes = await ClassRows(companyId, false),
            Departments = await db.Departments.OrderBy(item => item.Name).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            TaxClasses = FinanceTaxRules.Of(company)?.Classes.Select(item => item.Dto).ToList() ?? [],
            Locations = await db.FinanceAssets.Where(item => item.CompanyId == companyId && item.Location != null).Select(item => item.Location).Distinct().OrderBy(item => item).Take(500).ToListAsync(),
        };
    }

    /// <summary>Equipment records of ORYX to choose from. Reading them changes nothing there.</summary>
    public async Task<Result<List<FinanceAssetEquipmentDto>>> Equipment(Guid companyId, string search, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var text = search?.Trim().ToLower();
        return await EquipmentRows(db.Equipments.AsNoTracking().Where(item => string.IsNullOrEmpty(text) || item.Name.ToLower().Contains(text) || item.EquipmentNumber.ToLower().Contains(text)).OrderBy(item => item.Name).ThenBy(item => item.Id).Take(30)).ToListAsync();
    }

    private static IQueryable<FinanceAssetEquipmentDto> EquipmentRows(IQueryable<DOMAIN.Entities.Products.Equipments.Equipment> rows) => rows.Select(item => new FinanceAssetEquipmentDto
    {
        Id = item.Id, Number = item.EquipmentNumber, Name = item.Name, Location = item.Location, Department = item.Department == null ? null : item.Department.Name, Model = item.Model, SerialNumber = item.SerialNumber,
    });

    public async Task<Result<List<FinanceAssetClassDto>>> Classes(Guid companyId, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor) ? await ClassRows(companyId, true) : FinanceLedgerWork.NoCompany;

    private Task<List<FinanceAssetClassDto>> ClassRows(Guid companyId, bool closedToo) => db.FinanceAssetClasses.AsNoTracking().Where(item => item.CompanyId == companyId && (closedToo || item.ClosedAt == null)).OrderBy(item => item.Name).Select(item => new FinanceAssetClassDto
    {
        Id = item.Id, Name = item.Name, Kind = item.Kind, Method = item.Method, LifeMonths = item.LifeMonths, YearRate = item.YearRate, ResidualShare = item.ResidualShare, Factory = item.Factory, TaxClass = item.TaxClass,
        Closed = item.ClosedAt != null, Version = item.Version, Assets = db.FinanceAssets.Count(asset => asset.ClassId == item.Id && asset.Status != FinanceAssetStatus.Refused),
    }).ToListAsync();

    public Task<Result<Guid>> CreateClass(Guid companyId, SaveFinanceAssetClassRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceAssetClass, actor, companyId, async () =>
        {
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.AssetKind", "Choose what kind of asset it is for.");
            var made = new FinanceAssetClass { Id = Guid.NewGuid(), CompanyId = companyId, Kind = request.Kind, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            if (await Fill(made, request) is { } refused) return refused;
            db.FinanceAssetClasses.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> EditClass(Guid companyId, Guid id, SaveFinanceAssetClassRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceAssetClass, actor, companyId, async () =>
        {
            var found = await db.FinanceAssetClasses.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (found is null) return Error.NotFound("FinanceLedger.AssetClass", "The class was not found.");
            if (found.Version != request.Version) return Changed;
            if (found.Kind != request.Kind) return Error.Validation("FinanceLedger.AssetKind", "The kind of a class cannot change. Create another class.");
            if (await Fill(found, request) is { } refused) return refused;
            found.ClosedAt = request.Closed ? found.ClosedAt ?? DateTime.UtcNow : null;
            found.Version++;
            await db.SaveChangesAsync();
            return id;
        });

    private async Task<Error> Fill(FinanceAssetClass row, SaveFinanceAssetClassRequest request)
    {
        var name = Text(request.Name);
        if (name is null || name.Length > 100) return Error.Validation("FinanceLedger.AssetClass", "Enter the name of the class, within 100 characters.");
        if (await db.FinanceAssetClasses.AnyAsync(item => item.CompanyId == row.CompanyId && item.Id != row.Id && item.Name.ToLower() == name.ToLower())) return Error.Conflict("FinanceLedger.AssetClass", "There is already a class with this name.");
        if (!Enum.IsDefined(request.Method)) return Error.Validation("FinanceLedger.AssetPlan", "Choose how it is depreciated.");
        if (request.ResidualShare is < 0 or >= 1) return Error.Validation("FinanceLedger.AssetResidual", "What is left at the end is from 0% to below 100% of the cost.");
        if (request.LifeMonths is < 1 or > 1200 || request.Method == FinanceDepreciationMethod.StraightLine && request.LifeMonths is null && row.Kind != FinanceAssetKind.RightOfUse) return Error.Validation("FinanceLedger.AssetLife", "Enter the life, from 1 to 1,200 months.");
        if (request.YearRate is <= 0 or >= 1 || request.Method == FinanceDepreciationMethod.ReducingBalance && request.YearRate is null) return Error.Validation("FinanceLedger.AssetRate", "Enter the yearly rate, above 0% and below 100%.");
        if (row.Kind == FinanceAssetKind.RightOfUse && request.Method != FinanceDepreciationMethod.StraightLine) return Error.Validation("FinanceLedger.AssetPlan", "The right to use something is depreciated in equal parts over the lease.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == row.CompanyId);
        var tax = row.Kind == FinanceAssetKind.RightOfUse ? null : Text(request.TaxClass);
        if (tax is not null && FinanceTaxRules.Of(company)?.Class(tax) is null) return Error.Validation("FinanceLedger.TaxClass", "Choose a class of the tax book.");
        (row.Name, row.Method, row.LifeMonths, row.YearRate, row.ResidualShare, row.Factory, row.TaxClass) = (name, request.Method, request.LifeMonths, request.YearRate, request.ResidualShare, request.Factory, tax);
        return null;
    }

    private sealed record Row(FinanceAsset Asset, string Class, string Parent, decimal Cost, decimal Depreciation, bool Waiting);

    private IQueryable<Row> Rows(IQueryable<FinanceAsset> assets, DateOnly? asOf) => assets.Select(item => new Row(item, item.Class.Name, item.Parent == null ? null : item.Parent.Number + " " + item.Parent.Name,
        db.FinanceAssetMoves.Where(move => move.AssetId == item.Id && (asOf == null || move.Entry.Date <= asOf)).Sum(move => move.Cost), db.FinanceAssetMoves.Where(move => move.AssetId == item.Id && (asOf == null || move.Entry.Date <= asOf)).Sum(move => move.Depreciation),
        db.FinanceAssetChanges.Any(change => change.AssetId == item.Id && change.Status == FinanceAssetChangeStatus.AwaitingApproval)));

    private static T Fill<T>(T to, Row row) where T : FinanceAssetRowDto
    {
        var item = row.Asset;
        (to.Id, to.Number, to.Name, to.Class, to.Kind, to.Status, to.ParentId, to.Parent) = (item.Id, item.Number, item.Name, row.Class, item.Kind, item.Status, item.ParentId, row.Parent);
        (to.AcquiredOn, to.ReadyOn, to.Location, to.Cost, to.Depreciation, to.Value, to.Waiting) = (item.AcquiredOn, item.ReadyOn, item.Location, row.Cost, row.Depreciation, row.Cost - row.Depreciation, row.Waiting);
        return to;
    }

    public async Task<Result<Paginateable<List<FinanceAssetRowDto>>>> List(Guid companyId, DateOnly? asOf, FinanceAssetStatus? status, Guid? classId, string location, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var assets = db.FinanceAssets.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null ? item.Status != FinanceAssetStatus.Refused : item.Status == status) && (classId == null || item.ClassId == classId) && (string.IsNullOrEmpty(location) || item.Location == location));
        if (!string.IsNullOrEmpty(search)) assets = assets.Where(item => item.Number.ToLower().Contains(search) || item.Name.ToLower().Contains(search) || item.SerialNumber != null && item.SerialNumber.ToLower().Contains(search));
        // A part stands under its asset.
        var found = await FinanceLedgerPages.Of(Rows(assets.OrderBy(item => item.Parent == null ? item.Number : item.Parent.Number).ThenBy(item => item.ParentId != null).ThenBy(item => item.Number), asOf), page, pageSize);
        return new Paginateable<List<FinanceAssetRowDto>>
        {
            Data = found.Data.Select(row => Fill(new FinanceAssetRowDto(), row)).ToList(), PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow,
            StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    public async Task<Result<FinanceAssetDto>> Asset(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var row = await Rows(db.FinanceAssets.AsNoTracking().Include(item => item.Terms).Where(item => item.Id == id && item.CompanyId == companyId), null).FirstOrDefaultAsync();
        if (row is null) return NoAsset;
        var asset = await db.FinanceAssets.AsNoTracking().Include(item => item.Terms).SingleAsync(item => item.Id == id);
        var dto = Fill(new FinanceAssetDto(), row);
        (dto.ClassId, dto.Factory, dto.DisposedOn, dto.Plan, dto.DepartmentId, dto.Custodian, dto.SerialNumber) = (asset.ClassId, asset.Factory, asset.DisposedOn, asset.Plan, asset.DepartmentId, asset.Custodian, asset.SerialNumber);
        (dto.Note, dto.TaxClass, dto.LeaseId, dto.Version) = (asset.Note, asset.TaxClass, asset.LeaseId, asset.Version);
        dto.Reserve = (await FinanceAssetLedger.Figures(db, [id])).GetValueOrDefault(id, FinanceAssetFigures.None).Reserve;
        dto.Currency = await LedgerCurrency(db, companyId);
        dto.Terms = asset.Terms is not { } terms ? null : new() { FromMonth = terms.FromMonth, Method = terms.Method, Months = terms.Months, YearRate = terms.YearRate, Units = terms.Units, Residual = terms.Residual, Base = terms.Base };
        dto.Department = asset.DepartmentId is null ? null : await db.Departments.Where(item => item.Id == asset.DepartmentId).Select(item => item.Name).FirstOrDefaultAsync();
        dto.Equipment = asset.EquipmentId is null ? null : await EquipmentRows(db.Equipments.AsNoTracking().Where(item => item.Id == asset.EquipmentId)).FirstOrDefaultAsync();
        dto.Parts = (await Rows(db.FinanceAssets.AsNoTracking().Where(item => item.ParentId == id && item.Status != FinanceAssetStatus.Refused).OrderBy(item => item.Number), null).ToListAsync()).Select(item => Fill(new FinanceAssetRowDto(), item)).ToList();
        dto.Changes = await ChangeRows(db, db.FinanceAssetChanges.Where(item => item.AssetId == id).OrderByDescending(item => item.CreatedAt).Take(100)).ToListAsync();
        return dto;
    }

    internal static IQueryable<FinanceAssetChangeDto> ChangeRows(ApplicationDbContext db, IQueryable<FinanceAssetChange> rows) => rows.AsNoTracking().Select(item => new FinanceAssetChangeDto
    {
        Id = item.Id, AssetId = item.AssetId, AssetNumber = item.Asset.Number, AssetName = item.Asset.Name, Kind = item.Kind, Date = item.Date, Reason = item.Reason, Details = item.Details, Status = item.Status,
        Entry = item.Entry == null ? null : new FinanceEntryLinkDto { Id = item.Entry.Id, Number = item.Entry.Number, Status = item.Entry.Status }, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
        CreatedAt = item.CreatedAt, DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
    });

    public async Task<Result<Paginateable<List<FinanceAssetChangeDto>>>> Changes(Guid companyId, FinanceAssetChangeStatus? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var found = await FinanceLedgerPages.Of(ChangeRows(db, db.FinanceAssetChanges.Where(item => item.CompanyId == companyId && (status == null || item.Status == status)).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id)), page, pageSize);
        var currencies = await db.Currencies.ToDictionaryAsync(item => item.Id, item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol });
        var people = found.Data.Select(item => item.Details.PartyId).OfType<Guid>().Distinct().ToList();
        var names = await db.FinanceParties.Where(item => people.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Name);
        foreach (var item in found.Data)
            (item.Currency, item.Party) = (item.Details.CurrencyId is { } currency ? currencies.GetValueOrDefault(currency) : null, item.Details.PartyId is { } party ? names.GetValueOrDefault(party) : null);
        return found;
    }

    public async Task<Result<Paginateable<List<FinanceAssetMoveDto>>>> History(Guid companyId, Guid id, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (!await db.FinanceAssets.AnyAsync(item => item.Id == id && item.CompanyId == companyId)) return NoAsset;
        return await FinanceLedgerPages.Of(db.FinanceAssetMoves.AsNoTracking().Where(move => move.AssetId == id).OrderByDescending(move => move.Entry.Date).ThenByDescending(move => move.Entry.Number).Select(move => new FinanceAssetMoveDto
        {
            EntryId = move.EntryId, EntryNumber = move.Entry.Number, Date = move.Entry.Date, Reason = move.Entry.Reason, Kind = move.Kind, Reversal = move.Entry.ReversesEntryId != null, Cost = move.Cost, Depreciation = move.Depreciation, Result = move.Result,
            Value = db.FinanceAssetMoves.Where(other => other.AssetId == id && (other.Entry.Date < move.Entry.Date || other.Entry.Date == move.Entry.Date && other.Entry.Number <= move.Entry.Number)).Sum(other => other.Cost - other.Depreciation),
        }), page, pageSize);
    }

    /// <summary>Each month of its life: what is posted, and the plan for the rest.</summary>
    public async Task<Result<FinanceAssetScheduleDto>> Schedule(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var asset = await db.FinanceAssets.AsNoTracking().Include(item => item.Terms).Include(item => item.Class).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (asset is null) return NoAsset;
        var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
        var charged = await db.FinanceAssetMoves.AsNoTracking().Where(move => move.AssetId == id && move.Kind == FinanceAssetMoveKind.Depreciation).Select(move => new { move.TermsId, move.Depreciation, move.Entry.Date, Month = db.FinanceAssetRuns.Where(run => run.EntryId == (move.Entry.ReversesEntryId ?? move.EntryId)).Select(run => run.Month).FirstOrDefault() }).ToListAsync();
        var value = (await FinanceAssetLedger.Figures(db, [id])).GetValueOrDefault(id, FinanceAssetFigures.None);
        var posted = charged.GroupBy(move => move.Month).Select(month => (Month: month.Key, Charge: month.Sum(move => move.Depreciation))).Where(month => month.Charge != 0).OrderBy(month => month.Month).ToList();
        var schedule = new FinanceAssetScheduleDto { ByUnits = (asset.Terms?.Method ?? asset.Plan?.Method) == FinanceDepreciationMethod.Units };
        var moves = await db.FinanceAssetMoves.AsNoTracking().Where(move => move.AssetId == id).Select(move => new { move.Entry.Date, Value = move.Cost - move.Depreciation }).ToListAsync();
        schedule.Rows = posted.Select(month => new FinanceAssetScheduleRowDto { Month = month.Month, Charge = month.Charge, Posted = true, Value = moves.Where(move => move.Date < month.Month.AddMonths(1)).Sum(move => move.Value) }).ToList();
        if (asset.Status is not FinanceAssetStatus.InUse || asset.Terms is not { } terms || schedule.ByUnits) return schedule;
        schedule.Rows.AddRange(Plan(terms, posted.Count == 0 ? terms.FromMonth : posted[^1].Month.AddMonths(1) > terms.FromMonth ? posted[^1].Month.AddMonths(1) : terms.FromMonth, charged.Where(move => move.TermsId == terms.Id).Sum(move => move.Depreciation), value.Value, decimals));
        return schedule;
    }

    /// <summary>What a plan would charge each month, before anything is saved.</summary>
    public async Task<Result<FinanceAssetScheduleDto>> Preview(Guid companyId, PreviewFinanceAssetRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (request.Cost is <= 0 or > 1_000_000_000_000_000m) return Error.Validation("FinanceLedger.Amount", "Enter the cost, above zero.");
        if (request.ReadyOn.Year is < 1950 or > 2100) return Error.Validation("FinanceLedger.Date", "Choose the day it is ready for use.");
        if (FinanceDepreciation.Refused(request.Plan, request.Cost) is { } refused) return refused;
        var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
        var terms = FinanceAssetChanges.Terms(companyId, default, FinanceDepreciation.MonthOf(request.ReadyOn), request.Plan, request.Cost);
        return new FinanceAssetScheduleDto { ByUnits = terms.Method == FinanceDepreciationMethod.Units, Rows = terms.Method == FinanceDepreciationMethod.Units ? [] : Plan(terms, terms.FromMonth, 0, request.Cost, decimals).ToList() };
    }

    private static IEnumerable<FinanceAssetScheduleRowDto> Plan(FinanceAssetTerms terms, DateOnly month, decimal charged, decimal value, int decimals)
    {
        var end = value - (Math.Max(0, terms.Base - terms.Residual) - charged);
        for (var row = 0; row < 1200 && value > end; row++, month = month.AddMonths(1))
        {
            var charge = FinanceDepreciation.Total(terms, FinanceDepreciation.Months(terms, month), 0, decimals) - charged;
            if (charge <= 0) { if (terms.Method == FinanceDepreciationMethod.None || row > 24) yield break; continue; }
            (charged, value) = (charged + charge, value - charge);
            yield return new() { Month = month, Charge = charge, Value = value };
        }
    }

    /// <summary>Changes what describes an asset. Nothing here has an amount or a date, so it needs no approval; the activity log keeps who did it.</summary>
    public Task<Result<Guid>> Edit(Guid companyId, Guid id, EditFinanceAssetRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceAssetDetails, actor, companyId, async () =>
        {
            var asset = await db.FinanceAssets.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (asset is null) return NoAsset;
            if (asset.Version != request.Version) return Changed;
            var name = Text(request.Name);
            if (Described(name, Text(request.SerialNumber), Text(request.Note)) is { } wrong) return wrong;
            if (await EquipmentRefused(db, companyId, asset.ParentId is null ? id : null, asset.ParentId is null, request.EquipmentId) is { } refused) return refused;
            (asset.Name, asset.SerialNumber, asset.Note, asset.EquipmentId, asset.UpdatedAt, asset.UpdatedById) = (name, Text(request.SerialNumber), Text(request.Note), request.EquipmentId, DateTime.UtcNow, actor);
            asset.Version++;
            await db.SaveChangesAsync();
            return id;
        });

    internal static Error Described(string name, string serial, string note) =>
        name is null || name.Length > 200 ? Error.Validation("FinanceLedger.AssetName", "Enter the name of the asset, within 200 characters.")
        : serial?.Length > 100 ? Error.Validation("FinanceLedger.AssetSerial", "Keep the serial number within 100 characters.")
        : note?.Length > 1000 ? Error.Validation("FinanceLedger.Note", "Keep the note within 1,000 characters.") : null;

    /// <summary>One equipment record stands for one asset of a company; its parts may point to the same one.</summary>
    internal static async Task<Error> EquipmentRefused(ApplicationDbContext db, Guid companyId, Guid? asset, bool whole, Guid? equipment)
    {
        if (equipment is null) return null;
        if (!await db.Equipments.AnyAsync(item => item.Id == equipment)) return Error.Validation("FinanceLedger.Equipment", "Choose the equipment from the list.");
        var other = whole ? await db.FinanceAssets.Where(item => item.CompanyId == companyId && item.Id != asset && item.ParentId == null && item.EquipmentId == equipment && item.Status != FinanceAssetStatus.Refused && item.Status != FinanceAssetStatus.Disposed).Select(item => item.Number + " " + item.Name).FirstOrDefaultAsync() : null;
        return other is null ? null : Error.Conflict("FinanceLedger.Equipment", $"{other} is already linked to this equipment.");
    }
}
