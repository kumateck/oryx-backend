using APP.Services.Attendance;
using APP.Services.Authorization;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.OosInvestigations;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.QcWorksheets;
using DOMAIN.Entities.QualityAudits;
using DOMAIN.Entities.Reports.Kpis;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SHARED;
using static DOMAIN.Entities.Reports.Kpis.KpiBetter;
using static DOMAIN.Entities.Reports.Kpis.KpiUnit;

namespace APP.Services.Kpis;

/// <summary>
/// The whole company on one page: finance, safety, quality, production, supply and people. Finance and safety come from their
/// own reports and need their own permissions. See docs/kpi-reports.md for every definition.
/// </summary>
public sealed class GlobalKpis(ApplicationDbContext db, FinancialKpis finance, EhsKpis ehs, IOptions<FinanceLedgerOptions> ledger)
{
    internal const string LotAcceptance = "LotAcceptance", Invalidated = "InvalidatedOos", OosOpened = "OosOpened", Capa = "CapaOnTime", Recalls = "Recalls", Schedule = "ScheduleAdherence", Yield = "BatchYield",
        Batches = "BatchesPacked", CustomerOnTime = "CustomerOnTime", SupplierOnTime = "SupplierOnTime", SupplierRejected = "SupplierRejected", Headcount = "Headcount", Turnover = "Turnover", NewHires = "NewHires",
        Women = "WomenShare", Absence = "Absence";

    private const string Quality = "Quality", Production = "Production", Supply = "Supply and delivery", People = "People";
    private const string Fda = "FDA quality metrics", Scor = "SCOR, reliability";
    /// <summary>Attendance is read punch by punch, so a whole year would keep the report waiting.</summary>
    private const int MostAbsenceMonths = 3;

    private static readonly KpiDefinition[] Definitions =
    [
        new(LotAcceptance, Quality, "Lot acceptance rate", Percent, Higher, "Batches accepted", "Batches decided", "Batches accepted ÷ batches accepted or rejected, of those issued in the period", Fda),
        new(OosOpened, Quality, "Out-of-specification investigations", Count, Lower, null, null, "Investigations opened in the period", Fda),
        new(Invalidated, Quality, "Invalidated out-of-specification rate", Percent, Lower, "Results invalidated", "Results decided", "Out-of-specification results invalidated ÷ results decided in the period", Fda),
        new(Capa, Quality, "Corrective actions on time", Percent, Higher, "Closed by the due date", "Actions that were due", "Audit actions closed by their due date ÷ actions due in the period", "ICH Q10, 3.2"),
        new(Recalls, Quality, "Product recalls", Count, Lower, null, null, "Recalls opened in the period", "EU GMP chapter 8"),
        new(Schedule, Production, "Schedule adherence", Percent, Higher, "Finished on time", "Batches finished", "Batches finished by the planned end ÷ batches finished in the period", "Production planning, common practice"),
        new(Yield, Production, "Batch yield", Percent, Higher, null, null, "Median of packed ÷ expected quantity, batch by batch", "GMP yield reconciliation"),
        new(Batches, Production, "Batches packed", Count, Higher, null, null, "Batches with a final packing recorded in the period", "ISO 22400-2, production quantity"),
        new(CustomerOnTime, Supply, "Customer orders on time", Percent, Higher, "Delivered by the promised day", "Orders promised", "Approved orders delivered by the promised day ÷ orders promised for the period", Scor),
        new(SupplierOnTime, Supply, "Supplier deliveries on time", Percent, Higher, "Arrived by the expected day", "Deliveries with an expected day", "Deliveries that arrived by the expected day ÷ deliveries in the period", Scor),
        new(SupplierRejected, Supply, "Supplier batches rejected", Percent, Lower, "Batches rejected", "Batches decided", "Material batches rejected ÷ batches approved or rejected, of those received in the period", Scor),
        new(Headcount, People, "Headcount", Count, Neither, null, null, "People employed on the last day", "ISO 30414; GRI 2-7"),
        new(Turnover, People, "Staff turnover", Percent, Lower, "People who left", "Average headcount", "People who left ÷ average headcount", "ISO 30414; GRI 401-1"),
        new(NewHires, People, "New hire rate", Percent, Neither, "People who joined", "Average headcount", "People who joined ÷ average headcount", "GRI 401-1"),
        new(Women, People, "Share of women", Percent, Neither, "Women", "Headcount", "Women ÷ headcount, on the last day", "ISO 30414; GRI 405-1"),
        new(Absence, People, "Absence rate", Percent, Lower, "Shifts missed without leave", "Shifts planned", "Planned shifts missed without approved leave ÷ planned shifts", "ISO 30414"),
    ];

    private static readonly string[] FinanceHeadlines = [FinancialKpis.Revenues, FinancialKpis.Growth, FinancialKpis.GrossMargin, FinancialKpis.Ebitda, FinancialKpis.NetMargin, FinancialKpis.CurrentRatio, FinancialKpis.CashCycle, FinancialKpis.OverdueIn, FinancialKpis.DebtToEquity];
    private static readonly string[] EhsHeadlines = [EhsKpis.Fatalities, EhsKpis.RecordableRate, EhsKpis.LostTimeRate, EhsKpis.Severity, EhsKpis.ActionsOnTime, EhsKpis.Regulations, EhsKpis.Licences];

    /// <summary>What this person can choose in the three reports.</summary>
    public async Task<Result<KpiChoicesDto>> Choices(Guid actor)
    {
        var grants = await CurrentPermissionSet.Load(db, actor);
        return new KpiChoicesDto
        {
            Companies = ledger.Value.Enabled && grants.Contains(PermissionKeys.CanViewFinancialKpiReport) ? await finance.Companies(actor) : [],
            Sites = grants.Contains(PermissionKeys.CanViewEhsKpiReport) ? await ehs.Sites() : [],
        };
    }

    public async Task<Result<KpiReportDto>> Get(GlobalKpiQuery query, Guid actor)
    {
        var read = KpiPeriod.Read(query);
        if (read.IsFailure) return read.Error;
        var (period, before) = read.Value;
        var grants = await CurrentPermissionSet.Load(db, actor);
        var report = KpiSheet.Report(period, before, "Whole company");

        report.Groups.Add(await Part("Finance", FinanceHeadlines, async () =>
        {
            if (!ledger.Value.Enabled) return (null, "The finance ledger is not switched on.");
            if (!grants.Contains(PermissionKeys.CanViewFinancialKpiReport)) return (null, "You need the permission to see the financial KPI report.");
            if (query.CompanyId is not { } company) return (null, "Choose a finance company to see its figures.");
            var part = await finance.Get(company, query, actor);
            if (part.IsFailure) return (null, part.Error.Description);
            report.Currency = part.Value.Currency;
            return (part.Value, null);
        }, report));
        report.Groups.Add(await Part("Health and safety", EhsHeadlines, async () =>
        {
            if (!grants.Contains(PermissionKeys.CanViewEhsKpiReport)) return (null, "You need the permission to see the EHS KPI report.");
            var part = await ehs.Get(new EhsKpiQuery { Year = query.Year, Month = query.Month, Months = query.Months, Comparison = query.Comparison });
            return part.IsFailure ? (null, part.Error.Description) : (part.Value, null);
        }, report));
        report.Groups.AddRange(KpiSheet.Groups(Definitions, await Figures(period, query.Months), await Figures(before, query.Months)));
        report.Gaps.AddRange(
        [
            new() { Name = "Product quality complaint rate", Standard = Fda, Needs = "A register of customer complaints." },
            new() { Name = "Overall equipment effectiveness (OEE)", Standard = "ISO 22400-2", Needs = "Running time, stops and output for each machine." },
            new() { Name = "Equipment failures and repair time", Standard = "ISO 22400-2; EN 15341", Needs = "Maintenance work orders and breakdowns." },
            new() { Name = "Orders in full and without errors", Standard = "SCOR, perfect order", Needs = "Delivery discrepancies for each order line." },
            new() { Name = "Stock accuracy", Standard = "Common practice", Needs = "Planned stock counts with the counted quantity." },
        ]);
        return report;
    }

    /// <summary>The headlines of another report, or why they are not there.</summary>
    private static async Task<KpiGroupDto> Part(string name, string[] codes, Func<Task<(KpiReportDto Report, string Missing)>> get, KpiReportDto whole)
    {
        var (part, missing) = await get();
        if (part is null) return new() { Name = name, Missing = missing };
        whole.Warnings.AddRange(part.Warnings.Select(warning => $"{name}: {warning}"));
        whole.Gaps.AddRange(part.Gaps);
        var kpis = part.Groups.SelectMany(group => group.Kpis).ToDictionary(item => item.Code);
        return new() { Name = name, Kpis = codes.Select(code => kpis[code]).ToList() };
    }

    private async Task<Dictionary<string, KpiFigure>> Figures(KpiPeriod period, int months)
    {
        var (start, end, asOf) = (period.Start, period.End, period.AsOf.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        var lots = await db.BatchManufacturingRecords.AsNoTracking().Where(item => item.IssuedDate >= start && item.IssuedDate < end).GroupBy(item => item.Status)
            .Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(item => item.Key, item => item.Count);
        var accepted = lots.GetValueOrDefault(BatchManufacturingStatus.Approved) + lots.GetValueOrDefault(BatchManufacturingStatus.Available);
        var decided = accepted + lots.GetValueOrDefault(BatchManufacturingStatus.Rejected);
        var undecided = lots.Values.Sum() - decided;

        var cases = await db.Set<OosCase>().AsNoTracking().Where(item => item.DispositionAt >= start && item.DispositionAt < end && item.DispositionOutcome != null).Select(item => item.DispositionOutcome).ToListAsync();
        var opened = await db.Set<OosInvestigation>().AsNoTracking().CountAsync(item => item.CreatedAt >= start && item.CreatedAt < end);
        var openedCases = await db.Set<OosCase>().AsNoTracking().CountAsync(item => item.OpenedAt >= start && item.OpenedAt < end);
        var capa = await db.Set<AuditCorrectiveAction>().AsNoTracking().Where(item => item.DueDate >= start && item.DueDate < end && (item.DueDate < asOf || item.ClosedAt != null)).Select(item => new { item.DueDate, item.ClosedAt }).ToListAsync();

        // A finished batch stays in the count when its product or schedule is removed later.
        var finished = await db.ProductionActivities.IgnoreQueryFilters().AsNoTracking().Where(item => item.DeletedAt == null && item.Status == ProductionStatus.Completed && item.CompletedAt >= start && item.CompletedAt < end)
            .Select(item => new { item.CompletedAt, item.ProductionScheduleProduct.ProductionSchedule.ScheduledEndTime }).ToListAsync();
        var packed = await db.FinalPackings.IgnoreQueryFilters().AsNoTracking().Where(item => item.DeletedAt == null && item.CreatedAt >= start && item.CreatedAt < end)
            .Select(item => new { item.ProductionScheduleProductId, item.ExpectedYield, item.YieldTotalQuantityPacked }).ToListAsync();
        // Units differ between products, so quantities are never added up over batches.
        var yields = packed.Where(item => item.ExpectedYield > 0).GroupBy(item => item.ProductionScheduleProductId).Select(batch => batch.Sum(item => item.YieldTotalQuantityPacked) / batch.Max(item => item.ExpectedYield) * 100).ToList();
        var batches = packed.Select(item => item.ProductionScheduleProductId).Distinct().Count();

        var orders = await db.ProductionOrders.AsNoTracking().Where(item => item.Approved && item.PromisedDeliveryDate >= start && item.PromisedDeliveryDate < end && (item.PromisedDeliveryDate < asOf || item.DeliveredAt != null))
            .Select(item => new { item.PromisedDeliveryDate, item.DeliveredAt }).ToListAsync();
        var unpromised = await db.ProductionOrders.AsNoTracking().CountAsync(item => item.Approved && item.PromisedDeliveryDate == null && item.CreatedAt >= start && item.CreatedAt < end);
        // The same reading as the supplier performance page, for all suppliers together.
        var deliveries = await db.ShipmentDocuments.AsNoTracking().Where(item => item.ArrivedAt >= start && item.ArrivedAt < end)
            .SelectMany(item => item.ShipmentInvoice.Items.Select(line => new { ShipmentId = item.Id, line.PurchaseOrderId, item.ArrivedAt, line.PurchaseOrder.ExpectedDeliveryDate })).Distinct().ToListAsync();
        var expected = deliveries.Where(item => item.ExpectedDeliveryDate is not null).ToList();
        var materials = await db.MaterialBatches.AsNoTracking().Where(item => item.Checklist.SupplierId != null && item.DateReceived >= start && item.DateReceived < end)
            .Select(item => new { item.Status, Rejected = item.DateRejected != null, Approved = item.DateApproved != null }).ToListAsync();
        var refused = materials.Count(item => item.Rejected || item.Status == BatchStatus.Rejected);
        var passed = materials.Count(item => !item.Rejected && item.Status != BatchStatus.Rejected && item.Approved);
        var waiting = materials.Count - refused - passed;

        var staff = await db.Employees.IgnoreAutoIncludes().AsNoTracking().Where(item => item.DateEmployed < end && (item.ExitDate == null || item.ExitDate >= start))
            .Select(item => new { item.DateEmployed, item.ExitDate, item.Gender, item.Status }).ToListAsync();
        // Somebody marked as gone without a last day cannot be placed in a period.
        var undated = staff.Count(item => item.Status == EmployeeStatus.Inactive && item.ExitDate is null);
        var known = staff.Where(item => item.Status != EmployeeStatus.Inactive || item.ExitDate is not null).ToList();
        var atEnd = known.Where(item => item.ExitDate is null || item.ExitDate >= end).ToList();
        var average = (known.Count(item => item.DateEmployed < start) + atEnd.Count) / 2m;
        const string nobody = "No staff are recorded.";
        var staffNote = undated > 0 ? $"{undated} people who left have no last day and are left out." : null;

        return new()
        {
            [LotAcceptance] = KpiFigure.Share(accepted, decided, undecided > 0 ? $"{undecided} batches are not decided yet. The status follows the test requests." : "The status follows the test requests.", "No batch issued in this period is decided yet."),
            [OosOpened] = KpiFigure.Of(opened, openedCases > 0 ? $"{openedCases} more were opened in the new QC worksheets." : null),
            [Invalidated] = KpiFigure.Share(cases.Count(item => item == OosDispositionOutcome.Invalidated), cases.Count, missing: "No out-of-specification result was decided in the QC worksheets. The older investigations do not say whether a result was invalid."),
            [Capa] = KpiFigure.Share(capa.Count(item => item.ClosedAt is { } closed && closed.Date <= item.DueDate.Date), capa.Count, missing: "No audit action was due in this period."),
            [Recalls] = KpiFigure.Of(await db.FinishedGoodsRecalls.AsNoTracking().CountAsync(item => item.CreatedAt >= start && item.CreatedAt < end)),
            [Schedule] = KpiFigure.Share(finished.Count(item => item.CompletedAt <= item.ScheduledEndTime), finished.Count, missing: "No batch was finished in this period."),
            [Yield] = KpiFigure.Median(yields) is { } median ? KpiFigure.Of(Math.Round(median, 1), $"{yields.Count} batches{(batches > yields.Count ? $"; {batches - yields.Count} without an expected quantity are left out" : null)}.") : KpiFigure.None("No packed batch has an expected quantity."),
            [Batches] = KpiFigure.Of(batches),
            [CustomerOnTime] = KpiFigure.Share(orders.Count(item => item.DeliveredAt is { } delivered && delivered.Date <= item.PromisedDeliveryDate.Value.Date), orders.Count, unpromised > 0 ? $"{unpromised} orders have no promised day and are left out." : null, "No order was promised for this period."),
            [SupplierOnTime] = KpiFigure.Share(expected.Count(item => item.ArrivedAt.Value.Date <= item.ExpectedDeliveryDate.Value.Date), expected.Count, deliveries.Count > expected.Count ? $"{deliveries.Count - expected.Count} deliveries have no expected day and are left out." : null, "No delivery with an expected day arrived in this period."),
            [SupplierRejected] = KpiFigure.Share(refused, refused + passed, waiting > 0 ? $"{waiting} batches are not decided yet." : null, "No supplier batch received in this period is decided yet."),
            [Headcount] = known.Count == 0 ? KpiFigure.None(nobody) : KpiFigure.Of(atEnd.Count, staffNote),
            [Turnover] = KpiFigure.Share(known.Count(item => item.ExitDate >= start && item.ExitDate < end), average, staffNote, nobody),
            [NewHires] = KpiFigure.Share(known.Count(item => item.DateEmployed >= start), average, staffNote, nobody),
            [Women] = KpiFigure.Share(atEnd.Count(item => item.Gender == Gender.Female), atEnd.Count, staffNote, nobody),
            [Absence] = await Absent(period, months),
        };
    }

    private async Task<KpiFigure> Absent(KpiPeriod period, int months)
    {
        if (months > MostAbsenceMonths) return KpiFigure.None($"Choose {MostAbsenceMonths} months or fewer to see the absence rate.");
        var (first, last) = (period.Start, period.AsOf.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var days = AttendanceReports.Trend(await AttendanceBook.Load(db, first, last, DateTime.UtcNow), first, last);
        return KpiFigure.Share(days.Days.Sum(day => day.Absent), days.Days.Sum(day => day.ShiftsExpected), days.NotUploaded.Count > 0 ? $"{days.NotUploaded.Count} days without uploaded attendance are left out." : null, "No planned shift with attendance is recorded.");
    }
}
