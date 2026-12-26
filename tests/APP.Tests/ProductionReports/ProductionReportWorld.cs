using APP.Services.Production.Reports;
using APP.Tests.ApprovedVendorLists;
using APP.Tests.Costing;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Reports.Production;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using DepartmentType = SHARED.DepartmentType;

namespace APP.Tests.ProductionReports;

/// <summary>Two production departments with invented products and batches, in memory or on a database of its own.</summary>
public abstract class ProductionReportWorld
{
    private readonly AvlActor actor = new();
    protected ApplicationDbContext Db { get; private set; }
    private int claim;
    protected readonly Department Tablets = new() { Id = Guid.NewGuid(), Name = "Tablets", Type = DepartmentType.Production }, Liquids = new() { Id = Guid.NewGuid(), Name = "Liquids", Type = DepartmentType.Production },
        Office = new() { Id = Guid.NewGuid(), Name = "Office", Type = DepartmentType.NonProduction };
    protected readonly UnitOfMeasure Tablet = new() { Id = Guid.NewGuid(), Name = "Tablet", Symbol = "tab" }, Bottle = new() { Id = Guid.NewGuid(), Name = "Bottle", Symbol = "btl" };
    protected readonly Product Painkiller, Syrup;
    protected readonly ProductPacking Boxes, Bottles;

    protected ProductionReportWorld()
    {
        Db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);
        Painkiller = new() { Id = Guid.NewGuid(), Code = "FG-1", Name = "Painkiller", DepartmentId = Tablets.Id };
        Syrup = new() { Id = Guid.NewGuid(), Code = "FG-2", Name = "Cough syrup", DepartmentId = Liquids.Id };
        Boxes = new() { Id = Guid.NewGuid(), Name = "10 × 10", ProductId = Painkiller.Id, ExpectedYield = 110_000, BasePackingUomId = Tablet.Id };
        Bottles = new() { Id = Guid.NewGuid(), Name = "100 ml", ProductId = Syrup.Id, ExpectedYield = 2_000, BasePackingUomId = Bottle.Id };
    }

    protected static DateTime At(int year, int month, int day, int hour = 0) => new(year, month, day, hour, 0, 0, DateTimeKind.Utc);

    /// <summary>A box holds 100 tablets. A batch should give 100,000 tablets until 10 November 2026 and 110,000 after it.</summary>
    protected async Task Base()
    {
        Db.AddRange(Tablets, Liquids, Office, Tablet, Bottle, Painkiller, Syrup, Boxes, Bottles);
        Db.AddRange(Version(1, 100_000, At(2026, 1, 1)), Version(2, 110_000, At(2026, 11, 10)));
        await Db.SaveChangesAsync();
    }

    private ProductPackingRevision Version(int number, decimal yield, DateTime since) => new()
    {
        Id = Guid.NewGuid(), ProductId = Painkiller.Id, ProductPackingId = Boxes.Id, RevisionNumber = number, Name = Boxes.Name, ExpectedYield = yield, BasePackingUomSymbol = "tab", UnitsPerPack = 100, UnitRows = "[]", Reason = "Test data", ChangedAt = since,
    };

    protected async Task<Guid> Person(Department department, params string[] keys)
    {
        var (id, role) = (Guid.NewGuid(), Guid.NewGuid());
        Db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Report", LastName = "Reader", DepartmentId = department?.Id });
        Db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys)
        {
            var number = ++claim;
            Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = number, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            Db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = number, Key = key, Type = "View" });
        }
        await Db.SaveChangesAsync();
        return id;
    }

    /// <summary>A planned batch in a schedule of its own.</summary>
    protected async Task<Guid> Plan(string number, Product product, ProductPacking style, DateTime end, bool half = false, string cancelled = null, string schedule = null)
    {
        var plan = new ProductionSchedule { Id = Guid.NewGuid(), Code = schedule ?? "PLAN-" + number, ScheduledStartTime = end.AddDays(-3), ScheduledEndTime = end };
        var batch = new ProductionScheduleProduct
        {
            Id = Guid.NewGuid(), ProductionScheduleId = plan.Id, ProductId = product.Id, ProductPackingId = style?.Id, BatchNumber = number, BatchSize = half ? BatchSize.Half : BatchSize.Full, Cancelled = cancelled != null, ReasonForCancellation = cancelled,
        };
        Db.AddRange(plan, batch);
        await Db.SaveChangesAsync();
        return batch.Id;
    }

    protected async Task<FinalPacking> Pack(Guid batch, ProductPacking style, DateTime at, decimal packed, decimal weight = 0, decimal bulk = 0, decimal whole = 0, decimal quality = 0, decimal retained = 0, decimal stability = 0, string reason = null)
    {
        var packing = new FinalPacking
        {
            Id = Guid.NewGuid(), ProductionScheduleProductId = batch, ProductPackingId = style?.Id, YieldTotalQuantityPacked = packed, TotalWeightReceived = weight, ExpectedYield = bulk, TotalQuantityPacked = whole,
            QualityControlAnalyticalSample = quality, RetainedSamples = retained, StabilitySamples = stability, PercentageVarianceDescription = reason,
        };
        Db.Add(packing);
        await Db.SaveChangesAsync();
        // Saving a new record sets the time to now.
        packing.CreatedAt = at;
        await Db.SaveChangesAsync();
        return packing;
    }

    protected ProductionReportSource Source() => new(Db);

    protected async Task<T> Read<T>(Func<Task<Result<T>>> report)
    {
        Db.ChangeTracker.Clear();
        var result = await report();
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : "");
        return result.Value;
    }

    /// <summary>Only the person's own department, the right key and sensible days open a report.</summary>
    protected async Task CheckAccess<T>(string key, Func<ProductionReportFilter, Guid, Task<Result<T>>> report) where T : ProductionReportDto
    {
        async Task Refused(string code, ProductionReportFilter filter, Guid person) => Assert.Equal("ProductionReport." + code, (await report(filter, person)).Error.Code);
        var own = await Person(Tablets, key);
        var office = await Person(Office, key);
        await Refused("Permission", new(), await Person(Tablets, PermissionKeys.CanViewProductionBatchValueReport));
        await Refused("Permission", new(), Guid.NewGuid());
        await Refused("Department", new(), await Person(null, key));
        await Refused("Department", new() { DepartmentId = Liquids.Id }, own);
        await Refused("Department", new() { DepartmentId = Office.Id }, office);
        await Refused("Days", new() { From = new(2026, 1, 1) }, own);
        await Refused("Days", new() { From = new(2026, 1, 2), To = new(2026, 1, 1) }, own);
        await Refused("Days", new() { From = new(2026, 1, 1), To = new(2027, 1, 2) }, own);
        var mine = await Read(() => report(new() { From = new(2026, 1, 1), To = new(2027, 1, 1) }, own));
        Assert.Equal((true, Tablets.Id, "Tablets"), (mine.OwnDepartmentOnly, mine.DepartmentId, mine.DepartmentName));
        Assert.Equal("Tablets", Assert.Single(mine.Departments).Name);
        var all = await Read(() => report(new(), office));
        Assert.Equal((false, null), (all.OwnDepartmentOnly, all.DepartmentId));
        Assert.Equal(["Liquids", "Tablets"], all.Departments.Select(item => item.Name));
        // Without days: this month and the two before it.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal((new DateOnly(today.Year, today.Month, 1).AddMonths(-2), today), (all.From, all.To));
    }

    /// <summary>Runs on a real database, because the in-memory one does not prove that the queries can be translated.</summary>
    protected async Task OnPostgres(Func<Task> test)
    {
        var name = "oryx_production_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION"));
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = name, Pooling = false }.ConnectionString;
            Db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, actor);
            await Db.Database.EnsureCreatedAsync();
            await Db.Database.OpenConnectionAsync();
            // Only the records a report reads are seeded, so their unrelated parents are not enforced.
            await Db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            await test();
        }
        finally
        {
            await Db.DisposeAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }
}
