using APP.Services.Production.Reports;
using APP.Tests.Costing;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Reports.Production;
using DOMAIN.Entities.Requisitions;
using Xunit;

namespace APP.Tests.ProductionReports;

/// <summary>Every expected figure here was worked out by hand first; the sums are in the comments.</summary>
public sealed class PackagingUseReportTests : ProductionReportWorld
{
    private readonly UnitOfMeasure kilogram = new() { Id = Guid.NewGuid(), Name = "Kilogram", Symbol = "kg" }, milligram = new() { Id = Guid.NewGuid(), Name = "Milligram", Symbol = "mg" }, piece = new() { Id = Guid.NewGuid(), Name = "Piece", Symbol = "pcs" };
    private readonly Material foil = new() { Id = Guid.NewGuid(), Name = "Foil", Code = "PM-1", Kind = MaterialKind.Package }, carton = new() { Id = Guid.NewGuid(), Name = "Carton", Code = "PM-2", Kind = MaterialKind.Package };

    private static PackagingUseFilter August => new() { From = new(2026, 8, 1), To = new(2026, 8, 31) };
    private Task<PackagingUseReportDto> Uses(Guid reader, PackagingUseFilter filter = null) => Read(() => new PackagingUseReport(Db, Source()).Get(filter ?? August, reader));

    private static FinalPackingMaterial Line(FinalPacking packing, Material material, decimal received, decimal extra, decimal used, decimal rejected, decimal sampled, decimal returned, string reason = null) => new()
    {
        Id = Guid.NewGuid(), FinalPackingId = packing.Id, MaterialId = material.Id, ReceivedQuantity = received, SubsequentDeliveredQuantity = extra, TotalReceivedQuantity = received + extra,
        PackedQuantity = used, RejectedQuantity = rejected, SampledQuantity = sampled, ReturnedQuantity = returned, PercentageVarianceDescription = reason,
    };

    private async Task Batches()
    {
        await Base();
        Db.AddRange(kilogram, milligram, piece, foil, carton);
        var batch = await Plan("P-1", Painkiller, Boxes, At(2026, 8, 5));
        var packing = await Pack(batch, Boxes, At(2026, 8, 5, 9), 97_000);
        Db.AddRange(Line(packing, foil, 10_000_000, 500_000, 9_900_000, 315_000, 0, 285_000, "Torn roll"), Line(packing, carton, 1_000, 0, 945, 20, 5, 20));

        // Quantities of a batch are in the smallest unit although the line says kg. A rejected request does not count as required.
        var request = new Requisition { Id = Guid.NewGuid(), ProductionScheduleProductId = batch, RequisitionType = RequisitionType.Stock, Status = RequestStatus.Completed, Items = [
            new() { Id = Guid.NewGuid(), MaterialId = foil.Id, UoMId = kilogram.Id, Quantity = 9_800_000, IssueAdjustmentReason = "Sealed rolls" }, new() { Id = Guid.NewGuid(), MaterialId = carton.Id, UoMId = piece.Id, Quantity = 1_000 }] };
        var refused = new Requisition { Id = Guid.NewGuid(), ProductionScheduleProductId = batch, RequisitionType = RequisitionType.Stock, Status = RequestStatus.Rejected, Items = [new() { Id = Guid.NewGuid(), MaterialId = foil.Id, UoMId = kilogram.Id, Quantity = 7 }] };
        var (rolls, others, boxes) = (Lot(foil, kilogram), Lot(foil, milligram), Lot(carton, piece));
        Db.AddRange(request, refused, rolls, others, boxes,
            // 9,000,000 in the unit of the line, and 1,000,000,000,000 in one a million times smaller = 1,000,000: together the 10,000,000 received.
            Card(rolls, kilogram, 9_000_000, request), Card(others, milligram, 1_000_000_000_000, request), Card(boxes, piece, 1_020, request),
            // Received again by production, and issued for something else.
            new BinCardInformation { Id = Guid.NewGuid(), MaterialBatchId = rolls.Id, UoMId = kilogram.Id, QuantityReceived = 9_000_000, RequisitionId = request.Id }, Card(rolls, kilogram, 55, null),
            new MaterialReturnNote { Id = Guid.NewGuid(), ProductionScheduleProductId = batch, ReturnDate = At(2026, 8, 6), PartialReturns = [new() { Id = Guid.NewGuid(), MaterialId = foil.Id, MaterialBatchId = rolls.Id, Quantity = 200_000, UoMId = kilogram.Id, DestinationWarehouseId = Guid.NewGuid() }] });

        // One batch with foil that nobody requested in ORYX, and one whose record names no material.
        Db.Add(Line(await Pack(await Plan("P-2", Painkiller, Boxes, At(2026, 8, 9)), Boxes, At(2026, 8, 9), 100), foil, 100, 0, 100, 0, 0, 0));
        await Pack(await Plan("S-1", Syrup, Bottles, At(2026, 8, 10)), Bottles, At(2026, 8, 10), 100);
        await Db.SaveChangesAsync();
    }

    private static MaterialBatch Lot(Material material, UnitOfMeasure unit) => new() { Id = Guid.NewGuid(), MaterialId = material.Id, BatchNumber = Guid.NewGuid().ToString("N"), UoMId = unit.Id };
    private static BinCardInformation Card(MaterialBatch lot, UnitOfMeasure unit, decimal issued, Requisition request) => new() { Id = Guid.NewGuid(), MaterialBatchId = lot.Id, UoMId = unit.Id, QuantityIssued = issued, RequisitionId = request?.Id };

    private static void Check(PackagingUseReportDto report)
    {
        Assert.Equal([("P-2", "Foil"), ("P-1", "Carton"), ("P-1", "Foil")], report.Rows.Select(row => (row.BatchNumber, row.MaterialName)));
        var roll = report.Rows[2];
        // 10,000,000 + 500,000 = 9,900,000 used + 315,000 rejected + 285,000 returned. Rejected: 315,000 ÷ 10,500,000 = 3%.
        Assert.Equal((9_800_000m, 10_000_000m, 500_000m, 10_500_000m, "mg"), (roll.Required, roll.Received, roll.Extra, roll.Total, roll.Unit));
        Assert.Equal((9_900_000m, 315_000m, 0m, 285_000m, 0m), (roll.Used, roll.Rejected, roll.Sampled, roll.Returned, roll.NotAccounted));
        Assert.Equal((94.29m, 3m, true, "Torn roll", "Sealed rolls"), (roll.UsedPercent, roll.RejectedPercent, roll.OverLimit, roll.Reason, roll.IssueReason));
        Assert.Equal((10_000_000m, 0m, 200_000m, 85_000m), (roll.StoreIssued, roll.StoreDifference, roll.ReturnNote, roll.NotReturned));
        // 1,000 − 945 − 20 − 5 − 20 = 10 missing. The store issued 1,020. 20 ÷ 1,000 is exactly the limit. Nothing is on a return note.
        var box = report.Rows[1];
        Assert.Equal((10m, 2m, false, 1_020m, -20m, 0m, 20m, "pcs"), (box.NotAccounted, box.RejectedPercent, box.OverLimit, box.StoreIssued, box.StoreDifference, box.ReturnNote, box.NotReturned, box.Unit));
        var loose = report.Rows[0];
        Assert.Equal((null, null, null, null, null, null, 100m), (loose.Unit, loose.Required, loose.StoreIssued, loose.StoreDifference, loose.ReturnNote, loose.NotReturned, loose.UsedPercent));

        var totals = report.Totals;
        Assert.Equal((3, 1, 3, 1, 1, 1, 2), (totals.Batches, totals.BatchesWithoutMaterials, totals.Lines, totals.OverLimit, totals.NotAccounted, totals.DiffersFromStore, totals.NotReturned));
        Assert.Equal([("Foil", "mg", 3m, 1), ("Carton", "pcs", 2m, 0), ("Foil", null, 0m, 0)], report.ByMaterial.Select(item => (item.MaterialName, item.Unit, item.RejectedPercent!.Value, item.OverLimit)));
        Assert.Equal((10_500_000m, 9_900_000m, 285_000m, 0m), (report.ByMaterial[0].Total, report.ByMaterial[0].Used, report.ByMaterial[0].Returned, report.ByMaterial[0].NotAccounted));
    }

    [Fact]
    public async Task Packaging_is_followed_from_the_store_to_the_pack()
    {
        await Batches();
        Check(await Uses(await Person(Office, PermissionKeys.CanViewPackagingUseReport)));
    }

    [CostingPostgresFact]
    public Task The_same_figures_come_from_PostgreSQL() => OnPostgres(async () =>
    {
        await Batches();
        Check(await Uses(await Person(Office, PermissionKeys.CanViewPackagingUseReport)));
        Assert.Equal(2, (await Uses(await Person(Tablets, PermissionKeys.CanViewPackagingUseReport))).Totals.Batches);
    });

    [Fact]
    public async Task The_limit_is_a_choice()
    {
        await Batches();
        var office = await Person(Office, PermissionKeys.CanViewPackagingUseReport);
        Assert.Equal(0, (await Uses(office, new() { From = August.From, To = August.To, Limit = 3 })).Totals.OverLimit);
        // With 0 percent every rejected piece counts.
        Assert.Equal(2, (await Uses(office, new() { From = August.From, To = August.To, Limit = 0 })).Totals.OverLimit);
        Assert.Equal("PackagingUse.Limit", (await new PackagingUseReport(Db, Source()).Get(new() { Limit = 51 }, office)).Error.Code);
    }

    [Fact]
    public async Task Only_the_key_and_the_own_department_open_it()
    {
        await Base();
        await CheckAccess(PermissionKeys.CanViewPackagingUseReport, (filter, person) => new PackagingUseReport(Db, Source()).Get(new() { From = filter.From, To = filter.To, DepartmentId = filter.DepartmentId }, person));
    }
}
