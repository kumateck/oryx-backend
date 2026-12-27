using System.Data;
using APP.Repository;
using APP.Services.Authorization;
using APP.Services.Costing;
using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Reports;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Inventory;

/// <summary>Stock that expires within a year, what it cost, and what will probably be left of it. See docs/expiry-risk-report.md.</summary>
public sealed class ExpiryRisk(ApplicationDbContext db, LandedCostService costs)
{
    /// <summary>With fewer days of records than this, a rate of use would be a guess.</summary>
    internal const int FewestDays = 30;
    private const string NoFinishedCost = "ORYX has no recorded cost for a finished batch.";
    private static readonly int[] Lengths = [3, 6, 12];

    /// <summary>One batch in one place, before anything is worked out.</summary>
    private sealed class Stock
    {
        public ExpiryRiskKind Kind { get; init; }
        public Guid ItemId { get; init; }
        public Guid? PackingId { get; init; }
        public string Code { get; init; }
        public string Name { get; init; }
        public string PackingStyle { get; init; }
        public Guid BatchId { get; init; }
        public string BatchNumber { get; init; }
        public Guid? DepartmentId { get; init; }
        public string DepartmentName { get; init; }
        public Guid? WarehouseId { get; init; }
        public string WarehouseName { get; init; }
        public bool Issued { get; init; }
        public DateTime? Date { get; init; }
        public bool Retest { get; init; }
        public bool Expired { get; init; }
        public decimal Quantity { get; set; }
        public string Unit { get; set; }
        /// <summary>Why it cannot be used, or null when it is released.</summary>
        public string Held { get; init; }
        public Item Key => new(Kind == ExpiryRiskKind.FinishedGoods, ItemId, PackingId, DepartmentId);
    }

    /// <summary>What an estimate is made for: one item in one department, and for finished goods one packing style.</summary>
    private sealed record Item(bool FinishedGoods, Guid Id, Guid? PackingId, Guid? DepartmentId);

    private sealed record Use(Item Item, decimal Quantity, string Unit);

    public async Task<Result<ExpiryRiskReportDto>> Get(ExpiryRiskFilter filter, Guid actor)
    {
        if (!Lengths.Contains(filter.Months) || !Lengths.Contains(filter.UseMonths) || filter.Kind is { } kind && !Enum.IsDefined(kind))
            return Error.Validation("ExpiryRisk.Filter", "Choose 3, 6 or 12 months.");
        // One moment for all figures, so stock moved meanwhile is not counted twice.
        await using var moment = db.Database.IsRelational() && db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var scope = await Scope(actor);
        if (scope.IsFailure) return scope.Error;
        var own = scope.Value;
        if (own.HasValue && filter.DepartmentId.HasValue && filter.DepartmentId != own)
            return Error.Forbidden("ExpiryRisk.Department", "You can only see the stock of your own department.");

        var now = DateTime.UtcNow;
        var (materials, unlimited) = await Materials(own, now);
        var all = materials.Concat(await FinishedGoods(own, now)).ToList();
        var report = new ExpiryRiskReportDto
        {
            GeneratedAt = now, AsOf = DateOnly.FromDateTime(now), Months = filter.Months, UseMonths = filter.UseMonths, Kind = filter.Kind, Currency = "USD", UnlimitedMaterials = unlimited,
            Departments = all.Where(stock => stock.DepartmentId != null).GroupBy(stock => stock.DepartmentId!.Value).Select(group => new ExpiryRiskChoiceDto { Id = group.Key, Name = group.First().DepartmentName })
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Warehouses = all.Where(stock => stock.WarehouseId != null).GroupBy(stock => stock.WarehouseId!.Value)
                .Select(group => new ExpiryRiskChoiceDto { Id = group.Key, Name = group.First().WarehouseName, DepartmentId = group.First().DepartmentId }).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            DepartmentId = filter.DepartmentId ?? own, WarehouseId = filter.WarehouseId,
        };
        report.DepartmentName = report.DepartmentId is { } department ? await db.Departments.IgnoreQueryFilters().Where(item => item.Id == department).Select(item => item.Name).FirstOrDefaultAsync() : null;
        report.WarehouseName = report.Warehouses.FirstOrDefault(item => item.Id == filter.WarehouseId)?.Name;

        // Only what is shown is left out here. An estimate always looks at every released batch of the item in its department.
        bool Asked(Stock stock) => (filter.DepartmentId is null || stock.DepartmentId == filter.DepartmentId) && (filter.WarehouseId is null || stock.WarehouseId == filter.WarehouseId)
            && (filter.Kind is null || stock.Kind == filter.Kind);
        var shown = all.Where(stock => Asked(stock) && Group(stock, now, filter.Months) is not null).ToList();
        report.LaterBatches = all.Where(stock => stock.Held is null && Asked(stock) && Group(stock, now, filter.Months) is null).Select(stock => stock.BatchId).Distinct().Count();

        var prices = await costs.BatchCosts(shown.Where(stock => stock.Kind != ExpiryRiskKind.FinishedGoods).Select(stock => stock.BatchId).Distinct().ToList());
        var items = shown.Where(stock => stock.Held is null).Select(stock => stock.Key).ToHashSet();
        var (densities, units) = await Units(shown.Where(stock => stock.Kind != ExpiryRiskKind.FinishedGoods).Select(stock => stock.ItemId).Distinct().ToList());
        var from = DateOnly.FromDateTime(now).AddMonths(-filter.UseMonths);
        var periods = await Periods(from, DateOnly.FromDateTime(now), all.Where(Asked).Select(stock => (stock.Kind == ExpiryRiskKind.FinishedGoods, stock.DepartmentId, stock.DepartmentName)).Distinct().ToList());
        report.UsePeriods = periods.Values.OrderBy(item => item.FinishedGoods).ThenBy(item => item.DepartmentName, StringComparer.OrdinalIgnoreCase).ToList();
        var uses = (await MaterialUses(from, items)).Concat(await Dispatches(from, items)).ToLookup(use => use.Item);

        foreach (var item in all.Where(stock => stock.Held is null && items.Contains(stock.Key)).GroupBy(stock => stock.Key))
        {
            var period = periods[(item.Key.FinishedGoods, item.Key.DepartmentId)];
            var density = densities.GetValueOrDefault((item.Key.Id, item.Key.DepartmentId));
            var unit = units.GetValueOrDefault((item.Key.Id, item.Key.DepartmentId)) ?? item.First().Unit;
            // Every batch and every use of the item in one unit, or no estimate at all.
            var held = item.Select(stock => MaterialDensity.Convert(stock.Quantity, stock.Unit, unit, density)).ToList();
            var used = uses[item.Key].Select(use => MaterialDensity.Convert(use.Quantity, use.Unit, unit, density)).ToList();
            var comparable = held.All(value => value.HasValue) && used.All(value => value.HasValue);
            var batches = item.Zip(held).Select(pair =>
            {
                if (comparable) (pair.First.Quantity, pair.First.Unit) = (pair.Second!.Value, unit);
                return pair.First;
            }).ToList();
            decimal? total = comparable ? used.Sum(value => value!.Value) : null;
            var usable = batches.Where(stock => !stock.Expired).GroupBy(stock => (stock.BatchId, stock.Date)).ToList();
            var left = total > 0 && !period.TooShort
                ? usable.Zip(ExpiryRiskEstimate.Left(usable.Select(batch => (batch.Sum(stock => stock.Quantity), Days(batch.Key.Date, now))).ToList(), total.Value / period.Days))
                    .ToDictionary(pair => pair.First.Key, pair => pair.Second / pair.First.Sum(stock => stock.Quantity))
                : [];
            foreach (var stock in batches.Where(stock => Asked(stock) && Group(stock, now, filter.Months) is not null))
            {
                var row = Fill(new ExpiryRiskRowDto(), stock, Group(stock, now, filter.Months)!.Value, now, prices, density);
                row.Basis = stock.Expired ? ExpiryRiskBasis.Expired : stock.Date is null ? ExpiryRiskBasis.NoDate : !comparable ? ExpiryRiskBasis.Units
                    : period.TooShort ? ExpiryRiskBasis.ShortRecords : total <= 0 ? ExpiryRiskBasis.NoUse : ExpiryRiskBasis.Estimated;
                if (total.HasValue && period.Days > 0)
                    (row.UsedInPeriod, row.UseDays, row.UsePer30Days) = (total, period.Days, period.TooShort ? null : Math.Round(total.Value * 30 / period.Days, 6, MidpointRounding.AwayFromZero));
                // A batch in two stores shares what is left by quantity.
                if (row.Basis == ExpiryRiskBasis.Expired) row.LeftQuantity = row.Quantity;
                else if (row.Basis == ExpiryRiskBasis.Estimated) row.LeftQuantity = Math.Round(stock.Quantity * left[(stock.BatchId, stock.Date)], 6, MidpointRounding.AwayFromZero);
                if (row.LeftQuantity is { } rest) row.LeftValue = rest == row.Quantity ? row.Value : Money(rest * row.UnitCost);
                report.Rows.Add(row);
            }
        }
        report.Rows = Ordered(report.Rows);
        report.NotReleased = Ordered(shown.Where(stock => stock.Held is not null).Select(stock =>
        {
            var row = Fill(new ExpiryRiskHeldRowDto(), stock, Group(stock, now, filter.Months)!.Value, now, prices, densities.GetValueOrDefault((stock.ItemId, stock.DepartmentId)));
            row.Reason = stock.Held;
            return row;
        }));
        report.Groups = Enum.GetValues<ExpiryRiskGroup>().Where(group => group == ExpiryRiskGroup.NoDate || (int)group <= Array.IndexOf(Lengths, filter.Months) + 1)
            .Select(group => Total(group, report.Rows.Where(row => row.Group == group).ToList())).ToList();
        return report;
    }

    /// <summary>The one department whose stock this account may see, or null for every department. See docs/expiry-report-departments.md.</summary>
    private async Task<Result<Guid?>> Scope(Guid actor)
    {
        var grants = await CurrentPermissionSet.Load(db, actor);
        if (!grants.Contains(PermissionKeys.CanViewExpiryRiskReport)) return Error.Forbidden("ExpiryRisk.Permission", $"You need {PermissionKeys.CanViewExpiryRiskReport} for this report.");
        var account = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(user => user.Id == actor && user.DeletedAt == null && !user.IsDisabled).Select(user => new { user.DepartmentId }).SingleOrDefaultAsync();
        if (account is null) return Error.Forbidden("ExpiryRisk.Account", "An active account is required to read this report.");
        return Result.Success(grants.Contains(PermissionKeys.CanViewExpiryAcrossDepartments) ? null : account.DepartmentId);
    }

    /// <summary>The group of a batch, or null when it expires after the months asked for.</summary>
    private static ExpiryRiskGroup? Group(Stock stock, DateTime now, int months)
    {
        if (stock.Expired) return ExpiryRiskGroup.Expired;
        if (stock.Date is not { } date) return ExpiryRiskGroup.NoDate;
        for (var index = 0; index < Lengths.Length && Lengths[index] <= months; index++)
            if (date.Date <= now.Date.AddMonths(Lengths[index])) return ExpiryRiskGroup.WithinThreeMonths + index;
        return null;
    }

    private static int? Days(DateTime? date, DateTime now) => date is { } day ? (day.Date - now.Date).Days : null;
    private static decimal? Money(decimal? amount) => amount is { } value ? Math.Round(value, 2, MidpointRounding.AwayFromZero) : null;

    private static List<T> Ordered<T>(IEnumerable<T> rows) where T : ExpiryRiskStockDto => rows.OrderBy(row => row.Group).ThenBy(row => row.ExpiryDate).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
        .ThenBy(row => row.BatchNumber, StringComparer.Ordinal).ThenBy(row => row.WarehouseName, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.BatchId).ThenBy(row => row.IssuedToProduction).ToList();

    private static T Fill<T>(T row, Stock stock, ExpiryRiskGroup group, DateTime now, Dictionary<Guid, DOMAIN.Entities.Costing.MaterialBatchCostDto> prices, decimal? density) where T : ExpiryRiskStockDto
    {
        (row.Kind, row.Group, row.ItemId, row.Code, row.Name, row.PackingStyle) = (stock.Kind, group, stock.ItemId, stock.Code, stock.Name, stock.PackingStyle);
        (row.BatchId, row.BatchNumber, row.IssuedToProduction, row.Quantity, row.Unit) = (stock.BatchId, stock.BatchNumber, stock.Issued, stock.Quantity, stock.Unit);
        (row.DepartmentId, row.DepartmentName, row.WarehouseId, row.WarehouseName) = (stock.DepartmentId, stock.DepartmentName, stock.WarehouseId, stock.WarehouseName);
        (row.ExpiryDate, row.Retest, row.DaysLeft) = (stock.Date, stock.Retest, Days(stock.Date, now));
        if (stock.Kind == ExpiryRiskKind.FinishedGoods) { row.NotCosted = NoFinishedCost; return row; }
        var price = prices.GetValueOrDefault(stock.BatchId);
        if (price?.UnitCostUsd is not { } cost) row.NotCosted = price?.NotCosted ?? "The batch has no cost.";
        else if (MaterialDensity.Convert(1, stock.Unit, price.Unit, density) is not { } factor) row.NotCosted = $"Counted in {stock.Unit} but costed per {price.Unit}.";
        else (row.UnitCost, row.Value) = (cost * factor, Money(stock.Quantity * cost * factor));
        return row;
    }

    private static ExpiryRiskTotalDto Total(ExpiryRiskGroup group, List<ExpiryRiskRowDto> rows)
    {
        static int Batches(IEnumerable<ExpiryRiskRowDto> some) => some.Select(row => row.BatchId).Distinct().Count();
        // No costed batch among several is "not known", never zero. A group without batches is worth nothing.
        static decimal? Sum(IReadOnlyCollection<ExpiryRiskRowDto> some, Func<ExpiryRiskRowDto, decimal?> amount) => some.Count > 0 && some.All(row => amount(row) is null) ? null : some.Sum(row => amount(row) ?? 0);
        var left = rows.Where(row => row.LeftQuantity is not null).ToList();
        var open = rows.Where(row => row.LeftQuantity is null).ToList();
        return new()
        {
            Group = group, Batches = Batches(rows), Value = Sum(rows, row => row.Value), NotCosted = Batches(rows.Where(row => row.Value is null)),
            // Nothing left is worth nothing, also when the batch has no cost.
            LeftValue = left.Count == 0 && open.Count > 0 ? null : Sum(left, row => row.LeftQuantity == 0 ? 0 : row.LeftValue), LeftNotCosted = Batches(left.Where(row => row.LeftQuantity > 0 && row.Value is null)),
            NotEstimated = Batches(open), NotEstimatedValue = Sum(open, row => row.Value),
        };
    }

    private async Task<(List<Stock> Stock, int Unlimited)> Materials(Guid? department, DateTime now)
    {
        var positions = MaterialStockReportQuery.Positions(db);
        if (department.HasValue) positions = positions.Where(item => item.DepartmentId == department);
        var rows = await (from position in positions
            join batch in db.MaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => item.DeletedAt == null && item.Material.DeletedAt == null) on position.MaterialBatchId equals batch.Id
            select new
            {
                position.DepartmentId, position.DepartmentName, position.WarehouseId, position.WarehouseName, position.Quantity, position.UoM, position.IssuedToProduction,
                batch.Id, batch.BatchNumber, batch.Status, batch.ExpiryDate, batch.RetestDate, batch.MaterialId, batch.Material.Code, batch.Material.Name, batch.Material.Kind, batch.Material.IsUnlimited,
            }).ToListAsync();
        var stock = rows.Where(row => !row.IsUnlimited).GroupBy(row => (row.Id, row.WarehouseId, row.UoM, row.IssuedToProduction)).Select(group =>
        {
            var row = group.First();
            var date = MaterialValidity.EffectiveDate(new MaterialBatch { ExpiryDate = row.ExpiryDate, RetestDate = row.RetestDate }, now);
            return new Stock
            {
                Kind = row.Kind == MaterialKind.Package ? ExpiryRiskKind.PackagingMaterial : ExpiryRiskKind.RawMaterial, ItemId = row.MaterialId, Code = row.Code, Name = row.Name, BatchId = row.Id, BatchNumber = row.BatchNumber,
                DepartmentId = row.DepartmentId, DepartmentName = row.DepartmentName, WarehouseId = row.WarehouseId, WarehouseName = row.WarehouseName, Issued = row.IssuedToProduction,
                Date = date == DateTime.MinValue ? null : date, Retest = date != DateTime.MinValue && date.HasValue && date != row.ExpiryDate, Expired = MaterialValidity.IsExpiredDate(date, now),
                Quantity = group.Sum(item => item.Quantity), Unit = row.UoM, Held = row.Status == BatchStatus.Available ? null : Said(row.Status),
            };
        }).ToList();
        return (stock, rows.Where(row => row.IsUnlimited).Select(row => row.MaterialId).Distinct().Count());
    }

    private static string Said(BatchStatus status) => status switch
    {
        BatchStatus.Rejected => "Rejected",
        BatchStatus.Frozen => "Frozen",
        BatchStatus.Retest => "Waiting for a retest",
        BatchStatus.Consumed => "Marked as used up",
        _ => "Not released by quality control yet",
    };

    /// <summary>Finished goods in the stores, in packs of their current packing style. Loaded goods count until they are dispatched.</summary>
    private async Task<List<Stock>> FinishedGoods(Guid? department, DateTime now)
    {
        var notes = await db.FinishedGoodsTransferNotes.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().AsSplitQuery()
            .Include(note => note.UoM).Include(note => note.ToWarehouse).ThenInclude(store => store.Department)
            .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .Include(note => note.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct).ThenInclude(batch => batch.Product)
            .Where(note => note.DeletedAt == null && note.ReturnedAt == null && note.IsApproved && (department == null || note.ToWarehouse.DepartmentId == department)
                && note.QuantityReceived + note.AdjustmentQuantity + note.ReleasedReturnQuantity - note.DispatchedQuantity + note.QuarantinedReturnQuantity + note.QuarantinedAtReceipt > 0)
            .ToListAsync();
        var parts = notes.SelectMany(note =>
        {
            var batch = note.BatchManufacturingRecord;
            var held = note.RequiresStockReconciliation ? "Its stock has to be reconciled first" : note.IsOnHold ? "On hold" : !note.Approved ? "The transfer is not approved yet"
                : batch?.Status is BatchManufacturingStatus.Approved or BatchManufacturingStatus.Available ? null : batch?.Status == BatchManufacturingStatus.Rejected ? "Rejected" : "Not released by quality yet";
            return new (FinishedGoodsTransferNote Note, decimal Quantity, string Held)[] { (note, note.StockQuantity - note.DispatchedQuantity, held), (note, note.QuarantinedReturnQuantity, held ?? "Returned or set aside, waiting for a decision"),
                (note, note.QuarantinedAtReceipt, held ?? "Set aside when it was received") };
        }).Where(part => part.Quantity > 0);
        return parts.Select(part =>
        {
            var (note, batch) = (part.Note, part.Note.BatchManufacturingRecord);
            var product = batch?.ProductionScheduleProduct?.Product;
            var (quantity, unit) = Packs(note, part.Quantity);
            return (part.Held, Quantity: quantity, Unit: unit, Note: note, Batch: batch, Product: product);
        }).Where(part => part.Product is not null).GroupBy(part => (part.Batch.Id, part.Note.ProductPackingId, part.Note.ToWarehouseId, part.Unit, part.Held)).Select(group =>
        {
            var first = group.First();
            var date = first.Batch.ExpiryDate is { } day && day != DateTime.MinValue ? day : (DateTime?)null;
            return new Stock
            {
                Kind = ExpiryRiskKind.FinishedGoods, ItemId = first.Product.Id, PackingId = first.Note.ProductPackingId, Code = first.Product.Code, Name = first.Product.Name,
                PackingStyle = first.Note.ProductPacking?.Name ?? first.Note.PackingStyleSnapshot, BatchId = first.Batch.Id,
                BatchNumber = string.IsNullOrWhiteSpace(first.Batch.BatchNumber) ? first.Batch.ProductionScheduleProduct.BatchNumber : first.Batch.BatchNumber,
                DepartmentId = first.Note.ToWarehouse?.DepartmentId, DepartmentName = first.Note.ToWarehouse?.Department?.Name, WarehouseId = first.Note.ToWarehouseId, WarehouseName = first.Note.ToWarehouse?.Name,
                // Finished goods cannot be sent on the day they expire. See FinishedGoodsStock.Eligible.
                Date = date, Expired = date?.Date <= now.Date, Quantity = group.Sum(part => part.Quantity), Unit = first.Unit, Held = group.Key.Held,
            };
        }).ToList();
    }

    /// <summary>Packs when the packing style says how many units fill one, otherwise the units themselves.</summary>
    private static (decimal Quantity, string Unit) Packs(FinishedGoodsTransferNote note, decimal quantity) =>
        FinishedGoodsUnits.UnitsPerPack(note) is > 0 and var each ? (quantity / each, "packs") : (quantity, note.UoM?.Symbol ?? "units");

    /// <summary>
    /// Materials used: production (less the leftovers it sent back), R&amp;D trials and white placebo, by the department whose floor or
    /// store used them. A quantity below zero with a production batch is a leftover put on the shelf; its return note takes it off already.
    /// </summary>
    private async Task<List<Use>> MaterialUses(DateOnly from, HashSet<Item> items)
    {
        var ids = items.Where(item => !item.FinishedGoods).Select(item => item.Id).Distinct().ToList();
        if (ids.Count == 0) return [];
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var used = await db.MaterialBatchEvents.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.Type == EventType.Consumed && ids.Contains(item.Batch.MaterialId) && (item.ConsumedAt ?? item.CreatedAt) >= start
                && (item.Quantity > 0 || item.ProductionScheduleProductId == null && item.ConsumptionWarehouse.Type != WarehouseType.Production))
            .Select(item => new { item.Batch.MaterialId, item.ConsumptionWarehouse.DepartmentId, item.Quantity, Unit = item.Batch.UoM.Symbol }).ToListAsync();
        var returned = await db.MaterialReturnNotePartialReturns.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.MaterialReturnNote.DeletedAt == null && ids.Contains(item.MaterialId) && item.MaterialReturnNote.ReturnDate >= start)
            .Select(item => new { item.MaterialId, item.DestinationWarehouse.DepartmentId, Quantity = -item.Quantity, Unit = item.UoM != null ? item.UoM.Symbol : item.MaterialBatch.UoM.Symbol }).ToListAsync();
        return used.Concat(returned).GroupBy(item => (item.MaterialId, item.DepartmentId, item.Unit))
            .Select(group => new Use(new(false, group.Key.MaterialId, null, group.Key.DepartmentId), group.Sum(item => item.Quantity), group.Key.Unit)).ToList();
    }

    /// <summary>Finished goods dispatched to customers.</summary>
    private async Task<List<Use>> Dispatches(DateOnly from, HashSet<Item> items)
    {
        var ids = items.Where(item => item.FinishedGoods).Select(item => item.Id).Distinct().ToList();
        if (ids.Count == 0) return [];
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var sent = await db.InventoryLedgers.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(entry => entry.DeletedAt == null && entry.TransactionType == Dispatch && entry.CreatedAt >= start && ids.Contains(entry.FinishedGoodsTransferNote.BatchManufacturingRecord.ProductionScheduleProduct.ProductId))
            .GroupBy(entry => entry.FinishedGoodsTransferNoteId).Select(group => new { NoteId = group.Key!.Value, Quantity = -group.Sum(entry => entry.ChangeAmount) }).ToDictionaryAsync(item => item.NoteId, item => item.Quantity);
        var noteIds = sent.Keys.ToList();
        var notes = await db.FinishedGoodsTransferNotes.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().AsSplitQuery().Include(note => note.UoM).Include(note => note.ToWarehouse)
            .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .Include(note => note.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct).Where(note => noteIds.Contains(note.Id)).ToListAsync();
        return notes.Select(note =>
        {
            var (quantity, unit) = Packs(note, sent[note.Id]);
            return new Use(new(true, note.BatchManufacturingRecord.ProductionScheduleProduct.ProductId, note.ProductPackingId, note.ToWarehouse?.DepartmentId), quantity, unit);
        }).ToList();
    }

    private const string Dispatch = "FgDispatch";

    /// <summary>
    /// The days each department's use is spread over. A department that started recording later has a shorter period, because the days
    /// before its first record would make use look slower than it is.
    /// </summary>
    private async Task<Dictionary<(bool FinishedGoods, Guid? DepartmentId), ExpiryRiskUsePeriodDto>> Periods(DateOnly from, DateOnly today, List<(bool FinishedGoods, Guid? Id, string Name)> departments)
    {
        var used = await db.MaterialBatchEvents.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => item.DeletedAt == null && item.Type == EventType.Consumed && item.Quantity > 0)
            .GroupBy(item => item.ConsumptionWarehouse.DepartmentId).Select(group => new { group.Key, First = group.Min(item => item.ConsumedAt ?? item.CreatedAt) }).ToListAsync();
        var sent = await db.InventoryLedgers.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(entry => entry.DeletedAt == null && entry.TransactionType == Dispatch)
            .GroupBy(entry => entry.FinishedGoodsTransferNote.ToWarehouse.DepartmentId).Select(group => new { group.Key, First = group.Min(entry => entry.CreatedAt) }).ToListAsync();
        return departments.DistinctBy(item => (item.FinishedGoods, item.Id)).ToDictionary(item => (item.FinishedGoods, item.Id), item =>
        {
            var first = (item.FinishedGoods ? sent : used).FirstOrDefault(record => record.Key == item.Id)?.First is { } moment ? DateOnly.FromDateTime(moment) : (DateOnly?)null;
            var start = first > from ? first : first is null ? null : from;
            var days = start is { } day ? today.DayNumber - day.DayNumber : 0;
            return new ExpiryRiskUsePeriodDto { DepartmentId = item.Id, DepartmentName = item.Name, FinishedGoods = item.FinishedGoods, From = start, Days = days, Shortened = start != from, TooShort = days < FewestDays };
        });
    }

    /// <summary>The unit each department counts a material in, and the density that turns weight into volume.</summary>
    private async Task<(Dictionary<(Guid, Guid?), decimal?> Densities, Dictionary<(Guid, Guid?), string> Units)> Units(List<Guid> materialIds)
    {
        var links = (await db.MaterialDepartments.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Include(link => link.UoM).Include(link => link.DensityUoM).Include(link => link.Material)
            .Where(link => materialIds.Contains(link.MaterialId) && link.DeletedAt == null).ToListAsync())
            // Several links of one material in a department do not say which unit is meant. StoreStock does the same.
            .GroupBy(link => (link.MaterialId, (Guid?)link.DepartmentId)).Where(group => group.Count() == 1 && group.First().UoM is { DeletedAt: null }).ToDictionary(group => group.Key, group => group.First());
        return (links.ToDictionary(link => link.Key, link => MaterialDensity.Verified(link.Value)), links.ToDictionary(link => link.Key, link => link.Value.UoM.Symbol));
    }
}
