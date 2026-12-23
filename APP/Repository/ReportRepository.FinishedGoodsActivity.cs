using APP.Services.Authorization;
using APP.Services.CommercialTransactions;
using APP.Services.Shipping;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Reports.FinishedGoodsTransferNotes;
using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ReportRepository
{
    private static readonly string[] TransfersByDepartmentReport = [PermissionKeys.CanViewFinishedGoodsTransferByDepartmentReport];

    public async Task<Result<FinishedGoodsTransfersByDepartmentReportDto>> GetFinishedGoodsTransfersByDepartment(
        FinishedGoodsTransfersByDepartmentFilter filter, Guid userId, CancellationToken cancellationToken = default)
    {
        if (!TransfersByDepartmentReport.Any((await CurrentPermissionSet.Load(context, userId)).Contains))
            return Error.Forbidden("Report.Permission", "The finished goods transfers by department report key is required.");
        if (filter.Year is not (>= 2000 and <= 2200) || filter.Month is not (>= 1 and <= 12) || filter.DepartmentId == Guid.Empty)
            return Error.Validation("Report.Scope", "Choose a month.");
        var scope = await ReportDepartment(userId, filter.DepartmentId, cancellationToken);
        if (scope.Error is not null) return scope.Error;

        var start = new DateTime(filter.Year.Value, filter.Month.Value, 1, 0, 0, 0, DateTimeKind.Utc);
        var report = await DepartmentMonths(start, scope.DepartmentId, cancellationToken);

        var refused = await StillAllowed(userId, TransfersByDepartmentReport, scope.ActorDepartment, scope.ActorType, cancellationToken);
        if (refused is not null) return refused;
        (report.Year, report.Month, report.DepartmentId, report.DepartmentName) = (filter.Year.Value, filter.Month.Value, scope.DepartmentId, scope.DepartmentName);
        report.GeneratedAt = DateTime.UtcNow;
        return report;
    }

    private static readonly string[] ReceiptEntries = ["FgReceipt", "FgReceiptAdjustment", "FgReceiptQuarantine",
        // Restricted stock is never part of what the store can sell.
        APP.Services.FinishedGoods.FinishedGoodsExceptions.Held, APP.Services.FinishedGoods.FinishedGoodsExceptions.Released];

    /// <summary>
    /// What the store received in the month, and earlier stock it still held or loaded in the month, with where it went. Loading, not
    /// dispatch, is when goods leave the store's report. A withdrawn loading is deleted, so its packs count as in the store again.
    /// The warehouse figure is worked back from today's stock, so it always agrees with the finished goods stock.
    /// </summary>
    private async Task<FinishedGoodsTransfersByDepartmentReportDto> DepartmentMonths(DateTime start, Guid? departmentId, CancellationToken cancellationToken)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var end = start.AddMonths(1);
        var loadedLines = context.LoadingRecordLines.AsNoTracking().Where(line => line.LoadingRecord.DeletedAt == null && line.LoadedPacks > 0);
        var query = TransfersInPacks.Where(note => note.IsApproved && (note.AcceptedAt ?? note.CreatedAt) < end
            && ((note.AcceptedAt ?? note.CreatedAt) >= start || note.QuantityReceived + note.AdjustmentQuantity + note.ReleasedReturnQuantity - note.DispatchedQuantity > 0
                || loadedLines.Any(line => line.FinishedGoodsTransferNoteId == note.Id && line.LoadingRecord.CompletedAt >= start)
                || context.InventoryLedgers.Any(entry => entry.FinishedGoodsTransferNoteId == note.Id && entry.CreatedAt >= start)));
        if (departmentId.HasValue) query = query.Where(note => note.BatchManufacturingRecord.ProductionScheduleProduct.Product.DepartmentId == departmentId);
        var all = await query.ToListAsync(cancellationToken);
        var notes = all.Select(note => (Note: note, Units: FinishedGoodsUnits.UnitsPerPack(note), Received: note.AcceptedAt ?? note.CreatedAt,
            note.BatchManufacturingRecord.ProductionScheduleProduct.Product)).Where(item => item.Units is > 0).ToList();
        var ids = notes.Select(item => item.Note.Id).ToList();

        var loads = (await loadedLines.Where(line => ids.Contains(line.FinishedGoodsTransferNoteId))
            .Select(line => new { NoteId = line.FinishedGoodsTransferNoteId, line.LoadingRecord.CustomerId, line.LoadingRecord.CompletedAt, Yield = line.LoadedPacks * line.UnitsPerPack,
                Dispatched = context.ShipmentWaybillLines.Any(sent => sent.LoadingRecordLineId == line.Id && sent.ShipmentWaybill.DispatchedAt != null) })
            .ToListAsync(cancellationToken)).ToLookup(line => line.NoteId);
        // Dispatching a loaded vehicle posts the packs already counted as loaded; every other entry changes what is in the store.
        var waybills = (await context.ShipmentWaybills.IgnoreQueryFilters().Where(item => item.DispatchedAt != null).Select(item => item.Id).ToListAsync(cancellationToken))
            .Select(id => id.ToString()).ToHashSet();
        var changes = (await context.InventoryLedgers.AsNoTracking().Where(entry => entry.FinishedGoodsTransferNoteId != null && ids.Contains(entry.FinishedGoodsTransferNoteId.Value)
                && entry.CreatedAt >= start && !ReceiptEntries.Contains(entry.TransactionType))
            .Select(entry => new { NoteId = entry.FinishedGoodsTransferNoteId.Value, entry.TransactionType, entry.ReferenceId, entry.ChangeAmount, entry.CreatedAt }).ToListAsync(cancellationToken))
            .Where(entry => entry.TransactionType != "FgDispatch" || !waybills.Contains(entry.ReferenceId)).ToLookup(entry => entry.NoteId);

        // Packs still in the store, not on a vehicle: today's stock, less what is loaded and not yet dispatched, with everything after the month undone.
        decimal HeldAtEnd(FinishedGoodsTransferNote note) => note.StockQuantity - note.DispatchedQuantity - loads[note.Id].Where(load => !load.Dispatched).Sum(load => load.Yield)
            + loads[note.Id].Where(load => load.CompletedAt >= end).Sum(load => load.Yield) - changes[note.Id].Where(entry => entry.CreatedAt >= end).Sum(entry => entry.ChangeAmount);
        decimal LoadedInMonth(FinishedGoodsTransferNote note) => loads[note.Id].Where(load => load.CompletedAt >= start && load.CompletedAt < end).Sum(load => load.Yield);
        decimal ChangedInMonth(FinishedGoodsTransferNote note) => changes[note.Id].Where(entry => entry.CreatedAt < end).Sum(entry => entry.ChangeAmount);
        // Earlier stock counts only if the store still held some when the month started.
        notes = notes.Where(item => item.Received >= start || LoadedInMonth(item.Note) != 0 || ChangedInMonth(item.Note) != 0 || HeldAtEnd(item.Note) != 0).ToList();

        var since = start.AddMonths(-11);
        return new FinishedGoodsTransfersByDepartmentReportDto
        {
            UnconvertedTransfers = all.Count - notes.Count,
            Customers = await context.Customers.IgnoreQueryFilters().AsNoTracking()
                .Where(customer => context.LoadingRecords.Any(record => record.CustomerId == customer.Id && record.CompletedAt >= since && record.CompletedAt < end))
                .OrderBy(customer => customer.Name).Select(customer => new FinishedGoodsReportCustomerDto { Id = customer.Id, Name = customer.Name }).ToListAsync(cancellationToken),
            Departments = notes.GroupBy(item => item.Product.DepartmentId).Select(department =>
            {
                var fromProduction = department.Where(item => item.Received >= start && item.Note.RepackagingId == null).Select(item => item.Received).ToList();
                return new FinishedGoodsDepartmentMonthDto
                {
                    DepartmentId = department.Key, DepartmentName = department.First().Product.Department?.Name,
                    FirstReceivedAt = fromProduction.Count > 0 ? fromProduction.Min() : null, LastReceivedAt = fromProduction.Count > 0 ? fromProduction.Max() : null,
                    Loadings = department.SelectMany(item => loads[item.Note.Id]).Where(load => load.CompletedAt >= start && load.CompletedAt < end).GroupBy(load => load.CustomerId)
                        .Select(group => new FinishedGoodsCustomerLoadingDto { CustomerId = group.Key, FirstLoadedAt = group.Min(load => load.CompletedAt), LastLoadedAt = group.Max(load => load.CompletedAt) }).ToList(),
                    Rows = department.GroupBy(item => (Section: item.Received < start ? FinishedGoodsMonthSection.EarlierStock
                            : item.Note.RepackagingId == null ? FinishedGoodsMonthSection.Received : FinishedGoodsMonthSection.Reworked, ProductId: item.Product.Id, item.Note.ProductPackingId))
                        .Select(group =>
                        {
                            var first = group.First();
                            var earlier = group.Key.Section == FinishedGoodsMonthSection.EarlierStock;
                            var loaded = group.SelectMany(item => loads[item.Note.Id].Where(load => load.CompletedAt >= start && load.CompletedAt < end)
                                    .Select(load => (load.CustomerId, Packs: load.Yield / item.Units.Value))).GroupBy(load => load.CustomerId)
                                .Select(load => new FinishedGoodsCustomerPacksDto { CustomerId = load.Key, Packs = load.Sum(item => item.Packs) }).ToList();
                            var row = new FinishedGoodsMonthRowDto
                            {
                                Section = group.Key.Section, ProductId = first.Product.Id, ProductCode = first.Product.Code, ProductName = first.Product.Name,
                                ProductPackingId = group.Key.ProductPackingId, PackingStyle = first.Note.ProductPacking?.Name ?? first.Note.PackingStyleSnapshot,
                                PacksPerShipper = FinishedGoodsUnits.PacksPerShipper(first.Note) is > 0 and var size ? size : null,
                                Batches = group.Select(item => item.Note.BatchManufacturingRecordId).Distinct().Count(), Loaded = loaded,
                                Packs = group.Sum(item => (earlier ? HeldAtEnd(item.Note) + LoadedInMonth(item.Note) - ChangedInMonth(item.Note) : item.Note.QuantityReceived) / item.Units.Value),
                                Warehouse = group.Sum(item => HeldAtEnd(item.Note) / item.Units.Value),
                            };
                            row.OtherChanges = row.Warehouse + loaded.Sum(load => load.Packs) - row.Packs;
                            return row;
                        })
                        .OrderBy(row => row.Section).ThenBy(row => row.ProductName, StringComparer.Ordinal).ThenBy(row => row.PackingStyle, StringComparer.Ordinal).ThenBy(row => row.ProductId).ToList(),
                };
            }).OrderBy(department => department.DepartmentName, StringComparer.Ordinal).ToList(),
        };
    }

    /// <summary>Transfer notes with what turning their base units into packs needs, and the department that made the goods.</summary>
    private IQueryable<FinishedGoodsTransferNote> TransfersInPacks => context.FinishedGoodsTransferNotes.IgnoreAutoIncludes().AsNoTracking().AsSplitQuery()
        .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
        .Include(note => note.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct).ThenInclude(batch => batch.Product).ThenInclude(product => product.Department)
        .Where(note => note.ReturnedAt == null);

    /// <summary>Packs sent to the store from <paramref name="start"/> up to, not including, <paramref name="end"/>.</summary>
    private async Task<(List<FinishedGoodsDepartmentTransferDto> Rows, int Unconverted)> DepartmentTransfers(DateTime? start, DateTime? end, Guid? departmentId,
        CancellationToken cancellationToken)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = TransfersInPacks.Where(note => note.TotalQuantity > 0);
        if (start.HasValue) query = query.Where(note => note.CreatedAt >= start);
        if (end.HasValue) query = query.Where(note => note.CreatedAt < end);
        if (departmentId.HasValue) query = query.Where(note => note.BatchManufacturingRecord.ProductionScheduleProduct.Product.DepartmentId == departmentId);
        var notes = (await query.ToListAsync(cancellationToken))
            .Select(note => (Note: note, Units: FinishedGoodsUnits.UnitsPerPack(note), note.BatchManufacturingRecord.ProductionScheduleProduct.Product)).ToList();

        var rows = notes.Where(item => item.Units is > 0)
            .GroupBy(item => (item.Product.DepartmentId, ProductId: item.Product.Id, item.Note.ProductPackingId))
            .Select(group =>
            {
                var first = group.First();
                var sent = group.Where(item => item.Note.RepackagingId == null).ToList();
                var received = sent.Where(item => item.Note.IsApproved).ToList();
                var row = new FinishedGoodsDepartmentTransferDto
                {
                    DepartmentId = group.Key.DepartmentId, DepartmentName = first.Product.Department?.Name, ProductId = group.Key.ProductId,
                    ProductCode = first.Product.Code, ProductName = first.Product.Name, ProductPackingId = group.Key.ProductPackingId,
                    PackingStyle = first.Note.ProductPacking?.Name ?? first.Note.PackingStyleSnapshot,
                    PacksPerShipper = FinishedGoodsUnits.PacksPerShipper(first.Note) is > 0 and var size ? size : null,
                    Batches = group.Select(item => item.Note.BatchManufacturingRecordId).Distinct().Count(), Transfers = group.Count(),
                    Transferred = sent.Sum(item => item.Note.TotalQuantity / item.Units.Value),
                    Received = received.Sum(item => item.Note.QuantityReceived / item.Units.Value),
                    SentBack = received.Sum(item => (item.Note.DamagedAtReceipt + item.Note.NoLabelAtReceipt) / item.Units.Value),
                    AwaitingReceipt = sent.Where(item => !item.Note.IsApproved).Sum(item => item.Note.TotalQuantity / item.Units.Value),
                    Resent = group.Where(item => item.Note.RepackagingId != null).Sum(item => item.Note.TotalQuantity / item.Units.Value),
                };
                row.NotReceived = row.Transferred - row.Received - row.SentBack - row.AwaitingReceipt;
                return row;
            })
            .OrderBy(row => row.DepartmentName, StringComparer.Ordinal).ThenBy(row => row.ProductName, StringComparer.Ordinal)
            .ThenBy(row => row.PackingStyle, StringComparer.Ordinal).ThenBy(row => row.ProductId).ToList();
        return (rows, notes.Count(item => item.Units is not > 0));
    }

    public async Task<Result<FinishedGoodsDashboardDto>> GetFinishedGoodsDashboard(FinishedGoodsDashboardFilter filter, CancellationToken cancellationToken = default)
    {
        if (filter.StartDate > filter.EndDate) return Error.Validation("Report.Scope", "The first day must not be after the last day.");
        using var allProducts = context.SeeProductsOfAllDepartments();
        var now = DateTime.UtcNow;
        DateTime? start = filter.StartDate is { } first ? DateTime.SpecifyKind(first.Date, DateTimeKind.Utc) : null;
        DateTime? end = filter.EndDate is { } last ? DateTime.SpecifyKind(last.Date, DateTimeKind.Utc).AddDays(1) : null;

        var waiting = await TransfersInPacks.Where(note => !note.IsApproved).ToListAsync(cancellationToken);
        var repackaging = await context.FinishedGoodsRepackagings.IgnoreAutoIncludes().AsNoTracking().Where(item => item.CompletedAt == null)
            .Select(item => new { item.UnitsPerPack, Left = item.DamagedQuantity + item.NoLabelQuantity
                - item.ResentNotes.Where(note => note.ReturnedAt == null).Sum(note => note.TotalQuantity) })
            .Where(item => item.Left > 0).ToListAsync(cancellationToken);
        var orders = await context.CommercialTransactions.AsNoTracking().GroupBy(item => item.Status)
            .Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);
        int Orders(params CommercialTransactionStatus[] statuses) => statuses.Sum(status => orders.GetValueOrDefault(status));
        var waybills = context.ShipmentWaybills.AsNoTracking();
        var dispatched = waybills.Where(item => item.DispatchedAt != null);
        if (start.HasValue) dispatched = dispatched.Where(item => item.DispatchedAt >= start);
        if (end.HasValue) dispatched = dispatched.Where(item => item.DispatchedAt < end);
        var (transfers, unconverted) = await DepartmentTransfers(start, end, null, cancellationToken);

        return new FinishedGoodsDashboardDto
        {
            GeneratedAt = now,
            TransfersAwaitingReceipt = waiting.Count,
            PacksAwaitingReceipt = waiting.Sum(note => FinishedGoodsUnits.UnitsPerPack(note) is > 0 and var units ? note.TotalQuantity / units : 0),
            OldestAwaitingReceiptDays = waiting.Count == 0 ? 0 : Math.Max(0, (int)(now - waiting.Min(note => note.CreatedAt)).TotalDays),
            RepackagingOpen = repackaging.Count,
            PacksToRepackage = repackaging.Sum(item => item.UnitsPerPack > 0 ? item.Left / item.UnitsPerPack : 0),
            PackingListsToCost = await new CommercialTransactionService(context).PendingPackingListCount(cancellationToken),
            OrdersToDocument = Orders(CommercialTransactionStatus.Priced),
            OrdersToCostAgain = Orders(CommercialTransactionStatus.RecostRequired, CommercialTransactionStatus.Rejected),
            OrdersAwaitingApproval = Orders(CommercialTransactionStatus.AwaitingApproval),
            OrdersToSend = Orders(CommercialTransactionStatus.Documented),
            OrdersAwaitingCustomerPo = Orders(CommercialTransactionStatus.PfiSent),
            OrdersReadyToLoad = (await new ShippingService(context).ReadyForLoading(null)).Count(item => item.OrderApproved),
            WaybillsToDispatch = await waybills.CountAsync(item => item.Status == ShipmentWaybillStatus.ReadyForDispatch, cancellationToken),
            WaybillsInTransit = await waybills.CountAsync(item => item.Status == ShipmentWaybillStatus.Dispatched && item.PodRecordedAt == null, cancellationToken),
            DispatchedPacks = await dispatched.SelectMany(item => item.Lines).SumAsync(line => line.LoadedPacks, cancellationToken),
            UnconvertedTransfers = unconverted, Transfers = transfers, Stock = await DepartmentStock(cancellationToken),
        };
    }

    private async Task<List<FinishedGoodsDepartmentStockDto>> DepartmentStock(CancellationToken cancellationToken)
    {
        var notes = await TransfersInPacks.Where(note => note.IsApproved
            && note.QuantityReceived + note.AdjustmentQuantity + note.ReleasedReturnQuantity - note.DispatchedQuantity > 0).ToListAsync(cancellationToken);
        return notes.Select(note => (Note: note, Units: FinishedGoodsUnits.UnitsPerPack(note), note.BatchManufacturingRecord.ProductionScheduleProduct.Product))
            .Where(item => item.Units is > 0).GroupBy(item => item.Product.DepartmentId)
            .Select(group =>
            {
                var held = group.Select(item => (Packs: (item.Note.StockQuantity - item.Note.DispatchedQuantity) / item.Units.Value,
                    Size: FinishedGoodsUnits.PacksPerShipper(item.Note) ?? 0)).ToList();
                var shippers = held.Sum(item => item.Size > 0 ? Math.Floor(item.Packs / item.Size) : 0);
                return new FinishedGoodsDepartmentStockDto
                {
                    DepartmentId = group.Key, DepartmentName = group.First().Product.Department?.Name,
                    Products = group.Select(item => item.Product.Id).Distinct().Count(),
                    Batches = group.Select(item => item.Note.BatchManufacturingRecordId).Distinct().Count(),
                    OnHand = held.Sum(item => item.Packs), Reserved = group.Sum(item => item.Note.ReservedQuantity / item.Units.Value),
                    Available = group.Sum(item => item.Note.AvailableQuantity / item.Units.Value), Shippers = shippers,
                    Loose = held.Sum(item => item.Size > 0 ? item.Packs - Math.Floor(item.Packs / item.Size) * item.Size : item.Packs),
                };
            }).OrderBy(row => row.DepartmentName, StringComparer.Ordinal).ToList();
    }
}
