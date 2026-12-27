using System.Data;
using API.Controllers;
using API.Filters;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Items;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Materials.Batch;
using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.Reporting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Reporting;

public sealed class LocalReportHistoryFactAttribute : FactAttribute
{
    public LocalReportHistoryFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORYX_REPORT_HISTORY_TEST_CONNECTION")))
            Skip = "Set the explicitly local disposable report-history PostgreSQL fixture connection.";
    }
}

public class ReportHistoryPostgresTests
{
    private sealed class User : ICurrentUserService
    { public Guid? UserId => null; public Guid? DepartmentId => null; public string DepartmentType => "NonProduction"; }
    private static string Connection()
    {
        var value = Environment.GetEnvironmentVariable("ORYX_REPORT_HISTORY_TEST_CONNECTION") ?? throw new InvalidOperationException("Missing local fixture.");
        var parsed = new NpgsqlConnectionStringBuilder(value);
        if (parsed.Host is not ("127.0.0.1" or "localhost") || !parsed.Database.StartsWith("oryx_report_history_test", StringComparison.Ordinal))
            throw new InvalidOperationException("These tests refuse non-loopback or non-fixture databases.");
        return value;
    }
    private static async Task Execute(NpgsqlConnection connection, string sql)
    { await using var command = new NpgsqlCommand(sql, connection); await command.ExecuteNonQueryAsync(); }
    private static async Task<DateTime> Clock(NpgsqlConnection connection)
    { await using var command = new NpgsqlCommand("SELECT clock_timestamp()", connection); return (await command.ExecuteScalarAsync()) is DateTime value ? value : throw new InvalidOperationException("Missing database clock."); }
    private static ApplicationDbContext Context(string connection) => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new User());

    [Fact]
    public void Dates_are_UTC_bounded_and_never_claim_a_future_day()
    {
        var now = new DateTime(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now, ReportHistoryScope.Cutoff(new DateTimeOffset(now.Date.AddDays(1).AddTicks(-1)), now));
        Assert.Throws<ArgumentException>(() => ReportHistoryScope.Cutoff(new DateTimeOffset(now.AddDays(1)), now));
        Assert.Equal(now.AddDays(-1), ReportHistoryScope.Cutoff(new DateTimeOffset(now.AddDays(-1)), now));
    }

    private sealed class Reader(Guid id) : ICurrentUserService
    { public Guid? UserId => id; public Guid? DepartmentId => null; public string DepartmentType => "Production"; }

    /// <summary>Runs GET /warehouse through the history filter, as a request does after its token is accepted.</summary>
    private static async Task<(int Status, string[] Names)> Warehouses(string connection, Guid reader, Guid role, Guid department, DateTime? asOf, WarehouseType? type = null)
    {
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new Reader(reader));
        var http = new DefaultHttpContext(); http.Request.Method = "GET";
        if (asOf is { } date) http.Request.QueryString = new QueryString("?asOfDate=" + Uri.EscapeDataString(date.ToString("O")));
        http.Items["Sub"] = reader.ToString(); http.Items["Department"] = department.ToString(); http.Items["Roles"] = new List<Guid> { role };
        var controller = new WarehouseController(new WarehouseRepository(context, Repository.PurchaseUnitTestData.Mapper(context), null!, NullLogger<WarehouseRepository>.Instance))
        { ControllerContext = new ControllerContext { HttpContext = http } };
        var method = typeof(WarehouseController).GetMethod(nameof(WarehouseController.GetWarehouses)) ?? throw new InvalidOperationException();
        var action = new ActionExecutingContext(new ActionContext(http, new RouteData(), new ControllerActionDescriptor { MethodInfo = method }), [], new Dictionary<string, object?>(), controller);
        ActionExecutedContext? executed = null; IResult? result = null;
        await new ReportHistoryFilter(context, new Reader(reader)).OnActionExecutionAsync(action, async () =>
        {
            executed = new ActionExecutedContext(action, [], controller);
            try { result = await controller.GetWarehouses(1, 30, null, type); }
            catch (ReportHistoryUnavailableException error) { executed.Exception = error; }
            return executed;
        });
        var refused = executed?.Result ?? action.Result;
        if (refused is not null) return (Assert.IsAssignableFrom<Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult>(refused).StatusCode ?? 0, []);
        var page = Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.Ok<Paginateable<IEnumerable<WarehouseDto>>>>(result);
        return (200, page.Value!.Data.Select(row => $"{row.Name}: {string.Join(",", row.Locations.Select(location => location.Name))}").Order().ToArray());
    }

    [LocalReportHistoryFact]
    public async Task Warehouse_lookup_replays_warehouses_but_reads_the_callers_role_and_department_live()
    {
        var connection = Connection();
        await using var database = new NpgsqlConnection(connection); await database.OpenAsync();
        await Execute(database, "DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await using var context = Context(connection);
        await context.Database.EnsureCreatedAsync();
        var own = new Department { Id = Guid.NewGuid(), Name = "Own", Type = DepartmentType.Production, Division = DOMAIN.Entities.Products.Division.BetaLactam };
        var other = new Department { Id = Guid.NewGuid(), Name = "Other", Type = DepartmentType.Production, Division = DOMAIN.Entities.Products.Division.NonBetaLactam };
        var unit = new DOMAIN.Entities.Base.UnitOfMeasure { Id = Guid.NewGuid(), Name = "Pieces", Symbol = "pcs" };
        // A lot on a shelf: the lookup must not need its history.
        var shelf = new WarehouseLocationShelf { Id = Guid.NewGuid(), Name = "Shelf", WarehouseLocationRack = new WarehouseLocationRack { Id = Guid.NewGuid(), Name = "Rack",
            WarehouseLocation = new WarehouseLocation { Id = Guid.NewGuid(), Name = "Bay", Warehouse = new Warehouse { Id = Guid.NewGuid(), Name = "Raw", Type = WarehouseType.RawMaterialStorage, Department = own } } } };
        context.ShelfMaterialBatches.Add(new ShelfMaterialBatch { Id = Guid.NewGuid(), WarehouseLocationShelf = shelf, Quantity = 10, UoM = unit, MaterialBatch = new MaterialBatch { Id = Guid.NewGuid(),
            Material = new DOMAIN.Entities.Materials.Material { Id = Guid.NewGuid(), Name = "Raw fixture", Code = "RAW-FIX", Kind = DOMAIN.Entities.Materials.MaterialKind.Raw }, UoM = unit, BatchNumber = "HISTORY-1", TotalQuantity = 10 } });
        context.Warehouses.AddRange(
            new Warehouse { Id = Guid.NewGuid(), Name = "Other raw", Type = WarehouseType.RawMaterialStorage, Department = other },
            new Warehouse { Id = Guid.NewGuid(), Name = "Goods beta", Type = WarehouseType.FinishedGoodsStorage, Division = DOMAIN.Entities.Products.Division.BetaLactam },
            new Warehouse { Id = Guid.NewGuid(), Name = "Goods other", Type = WarehouseType.FinishedGoodsStorage, Division = DOMAIN.Entities.Products.Division.NonBetaLactam },
            new Warehouse { Id = Guid.NewGuid(), Name = "Floor", Type = WarehouseType.Production, Department = own });
        var role = new Role { Id = Guid.NewGuid(), Name = "Report reader", Type = DepartmentType.Production };
        var user = new DOMAIN.Entities.Users.User { Id = Guid.NewGuid(), UserName = "reader", FirstName = "Report", LastName = "Reader", Department = own };
        context.Roles.Add(role); context.Users.Add(user);
        await context.SaveChangesAsync();
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        context.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 9001, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = PermissionKeys.CanViewWarehouseReport });
        await context.SaveChangesAsync();
        context.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = 9001, Key = PermissionKeys.CanViewWarehouseReport, Type = "View" });
        await context.SaveChangesAsync(); context.ChangeTracker.Clear();
        await using (var setup = await database.BeginTransactionAsync())
        { await Execute(database, ReportHistorySchema.InstallSql); await setup.CommitAsync(); }
        var past = await Clock(database);
        await Execute(database, "UPDATE public.\"Warehouses\" SET \"Name\"='Raw renamed' WHERE \"Name\"='Raw'; UPDATE public.\"WarehouseLocations\" SET \"Name\"='Bay renamed';");
        Task<(int Status, string[] Names)> Read(DateTime? asOf, WarehouseType? type = null) => Warehouses(connection, user.Id, role.Id, own.Id, asOf, type);

        // A production reader sees their own stores and their division's finished goods, on both dates.
        var (status, names) = await Read(null);
        Assert.Equal(200, status); Assert.Equal(["Goods beta: ", "Raw renamed: Bay renamed"], names);
        (status, names) = await Read(past);
        Assert.Equal(200, status); Assert.Equal(["Goods beta: ", "Raw: Bay"], names);
        Assert.Equal(["Raw: Bay"], (await Read(past, WarehouseType.RawMaterialStorage)).Names);

        // What the reader may see follows their access today, not on the chosen date.
        await Execute(database, "UPDATE public.\"Departments\" SET \"Division\"=" + (int)DOMAIN.Entities.Products.Division.NonBetaLactam + " WHERE \"Name\"='Own'");
        Assert.Equal(["Goods other: ", "Raw: Bay"], (await Read(past)).Names);
        await Execute(database, "UPDATE public.roles SET \"Type\"=" + (int)DepartmentType.NonProduction);
        Assert.Equal(["Goods beta: ", "Goods other: ", "Other raw: ", "Raw: Bay"], (await Read(past)).Names);
        await Execute(database, "DELETE FROM public.\"PermissionTypes\"");
        Assert.Equal(403, (await Read(past)).Status);
        await Execute(database, ReportHistorySchema.RemoveSql);
    }

    [LocalReportHistoryFact]
    public async Task Temporal_views_replay_committed_stock_and_names_then_restore_current_queries()
    {
        var connection = Connection();
        await using var database = new NpgsqlConnection(connection); await database.OpenAsync();
        await Execute(database, "DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await Execute(database, """
            CREATE TABLE public."Departments" ("Id" uuid PRIMARY KEY,"Name" text,"DeletedAt" timestamptz);
            CREATE TABLE public."Items" ("Id" uuid PRIMARY KEY,"Name" text,"Code" text,"AvailableQuantity" integer,"DeletedAt" timestamptz);
            CREATE TABLE public."Employees" ("Id" uuid PRIMARY KEY,"DepartmentId" uuid REFERENCES public."Departments"("Id"),"Level" integer,"Type" integer,"Gender" integer,"DeletedAt" timestamptz);
            CREATE TABLE public."users" ("Id" uuid PRIMARY KEY,"PasswordHash" text,"SecurityStamp" text,"FirstName" text);
            INSERT INTO public."Departments" VALUES('00000000-0000-0000-0000-000000000001','Original department',NULL);
            INSERT INTO public."Employees" VALUES('00000000-0000-0000-0000-000000000004','00000000-0000-0000-0000-000000000001',0,1,0,NULL);
            INSERT INTO public."Items" VALUES('00000000-0000-0000-0000-000000000002','Item','ITEM-1',10,NULL);
            INSERT INTO public."users" VALUES('00000000-0000-0000-0000-000000000003','fixture-hash','fixture-stamp','Original');
            """);
        await using (var setup = await database.BeginTransactionAsync())
        { await Execute(database, ReportHistorySchema.InstallSql); await setup.CommitAsync(); }
        var first = await Clock(database);
        await Execute(database, """
            BEGIN;
            UPDATE public."Items" SET "AvailableQuantity"=25;
            UPDATE public."Employees" SET "Level"=2;
            UPDATE public."Departments" SET "Name"='Renamed department';
            COMMIT;
            """);
        await using var context = Context(connection);
        Assert.Equal(25, await context.Items.Select(item => item.AvailableQuantity).SingleAsync());
        await using (await ReportHistoryScope.Open(context, first))
        {
            Assert.Equal(EmployeeLevel.JuniorStaff, await context.Employees.Select(employee=>employee.Level).SingleAsync());
            Assert.Equal("Original department", await context.Employees.Select(employee=>employee.Department.Name).SingleAsync());
            Assert.Equal(10, await context.Items.Select(item => item.AvailableQuantity).SingleAsync());
            var grades = await new APP.Repository.ReportRepository(context,null!,null!,Microsoft.Extensions.Logging.Abstractions.NullLogger<APP.Repository.ReportRepository>.Instance).GetPermanentStaffGradeReport(null);
            Assert.Equal(1, grades.Value.Totals.JuniorStaffMale);
            Assert.Equal(0, grades.Value.Totals.SeniorMgtMale);
            Assert.Equal("Original department", await context.Departments.Select(item => item.Name).SingleAsync());
            context.Items.Add(new Item { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
            context.ChangeTracker.Clear();
            await Assert.ThrowsAsync<ReportHistoryUnavailableException>(() => context.Database.ExecuteSqlRawAsync("UPDATE \"Items\" SET \"AvailableQuantity\"=99"));
        }
        Assert.Equal(25, await context.Items.Select(item => item.AvailableQuantity).SingleAsync());
        Assert.Equal("Renamed department", await context.Departments.Select(item => item.Name).SingleAsync());
        Assert.Equal(EmployeeLevel.SeniorManagement, await context.Employees.Select(employee=>employee.Level).SingleAsync());
        Assert.Null(context.ReportAsOfUtc);
        await Execute(database, "BEGIN; UPDATE public.\"Items\" SET \"AvailableQuantity\"=99; ROLLBACK;");
        await using (await ReportHistoryScope.Open(context, await Clock(database))) Assert.Equal(25, await context.Items.Select(item=>item.AvailableQuantity).SingleAsync());
        await using var secrets = new NpgsqlCommand("SELECT count(*) FROM public.\"ReportHistoryVersions\" WHERE \"TableName\"='users' AND (\"Payload\" ? 'PasswordHash' OR \"Payload\" ? 'SecurityStamp')", database);
        Assert.Equal(0L, await secrets.ExecuteScalarAsync());
        await Assert.ThrowsAsync<PostgresException>(() => Execute(database, "UPDATE public.\"ReportHistoryVersions\" SET \"Payload\"='{}'"));
        await Assert.ThrowsAsync<PostgresException>(() => Execute(database, "TRUNCATE public.\"ReportHistoryVersions\""));
        await Assert.ThrowsAsync<PostgresException>(() => Execute(database, "TRUNCATE public.\"Items\""));
        await Assert.ThrowsAsync<ReportHistoryUnavailableException>(async () => { await using var ignored = await ReportHistoryScope.Open(context, first.AddYears(-1)); });
        var beforeDelete = await Clock(database);
        await Execute(database, "DELETE FROM public.\"Items\"");
        await using (await ReportHistoryScope.Open(context, beforeDelete)) Assert.Equal(25, await context.Items.Select(item => item.AvailableQuantity).SingleAsync());
        await using (await ReportHistoryScope.Open(context, await Clock(database))) Assert.Empty(await context.Items.Select(item => item.AvailableQuantity).ToListAsync());
        await Execute(database, ReportHistorySchema.RemoveSql);
    }
    [LocalReportHistoryFact]
    public async Task Full_model_report_dependencies_are_captured_and_queries_remain_read_only()
    {
        var connection = Connection();
        await using var database = new NpgsqlConnection(connection); await database.OpenAsync();
        await Execute(database, "DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await using var context = Context(connection);
        await context.Database.EnsureCreatedAsync();
        Seed(context);
        await context.SaveChangesAsync(); context.ChangeTracker.Clear();
        await using (var setup = await database.BeginTransactionAsync())
        { await Execute(database, ReportHistorySchema.InstallSql); await setup.CommitAsync(); }
        var captured = await Clock(database);
        await Execute(database, "BEGIN; UPDATE public.\"Items\" SET \"AvailableQuantity\"=25; UPDATE public.\"ShelfMaterialBatches\" SET \"Quantity\"=25; UPDATE public.\"ProductPrices\" SET \"Price\"=20; COMMIT;");
        await using (await ReportHistoryScope.Open(context, captured))
        {
            // Exercise collection/owned joins even with no batch rows: missing history must fail closed.
            Assert.Single(await context.Materials.AsSplitQuery().ToListAsync());
            Assert.Equal(10, Assert.Single(await context.Products.IgnoreQueryFilters().AsSplitQuery().ToListAsync()).Price);
            var reports = new APP.Repository.ReportRepository(context, null!, null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<APP.Repository.ReportRepository>.Instance);
            Assert.True((await reports.GetPermanentStaffGradeReport(null)).IsSuccess);
            Assert.Equal(10, Assert.Single((await reports.GetMaterialsStockSummary()).Value).TotalQuantity);
            Assert.Equal(10, Assert.Single((await reports.GetMaterialsStockBatchDetail()).Value).QuantityAvailable);
            Assert.True((await reports.GetInventoryValuationDetail()).IsSuccess);
            Assert.True((await reports.GetProductStockSummaryReport()).IsSuccess);
            Assert.True((await reports.GetProductStockDetailedReport()).IsSuccess);
            var stock = await reports.GetStockSummaryPerStoreType();
            Assert.Equal(10, Assert.Single(stock.Value).TotalQuantity);
            var master = await reports.GetItemsPerStoreType(Store.ItStore,null,null,null);
            var row = Assert.Single(master.Value);
            Assert.Equal("FIX-1",row.Code); Assert.Equal(10,row.AvailableQuantity); Assert.Equal("pcs",row.UnitOfMeasure.Symbol);
            Assert.Equal(2,row.MinimumLevel); Assert.Equal(100,row.MaximumLevel); Assert.Equal(5,row.ReorderLevel); Assert.True(row.IsActive);
            Assert.True((await reports.GetVendorItemMapping(null,null,null,null,null)).IsSuccess);
            Assert.True((await reports.GetVendorItemMappingPerStoreTypeSummary(null,null,null,null)).IsSuccess);
            // Explicit qualification must not bypass the connection-local historical views.
            await Assert.ThrowsAsync<ReportHistoryUnavailableException>(() => context.Database.SqlQueryRaw<int>("SELECT count(*)::integer AS \"Value\" FROM \"public\".\"Items\"").ToListAsync());
            // New unversioned report joins must fail instead of mixing historical and current facts.
            await Assert.ThrowsAsync<ReportHistoryUnavailableException>(() => context.Roles.Select(role=>role.Name).ToListAsync());
        }
        var current = new APP.Repository.ReportRepository(context,null!,null!,Microsoft.Extensions.Logging.Abstractions.NullLogger<APP.Repository.ReportRepository>.Instance);
        Assert.Equal(25,Assert.Single((await current.GetMaterialsStockSummary()).Value).TotalQuantity);
        Assert.Equal(20,Assert.Single(await context.Products.IgnoreQueryFilters().AsSplitQuery().ToListAsync()).Price);
        await Execute(database, ReportHistorySchema.RemoveSql);
    }

    /// <summary>What servers began to record when 20261027170000_ReportHistoryCapture ran. Never add to this list.</summary>
    private static readonly string[] FirstRecorded = [
        "Attachments", "AttendanceRecords", "BatchManufacturingRecords", "Checklists", "CompanyWorkingDays", "Countries",
        "Currencies", "Customers", "DeliveryModes", "Departments", "Designations", "DistributedFinishedProducts",
        "DistributedRequisitionMaterials", "Employees", "Equipments", "FinishedGoodsTransferNotes", "FinishedProducts",
        "FormRevisions", "Forms", "Grns", "Holidays", "ItemCategories", "Items", "ItemTransactionLogs", "LeaveEntitlements",
        "LeaveRequests", "LeaveTypes", "ManufacturerMaterials", "Manufacturers", "MaterialBatches", "MaterialBatchEvents",
        "MaterialBatchReservedQuantities", "MaterialCategories", "MaterialDepartments", "Materials", "MaterialSamplings",
        "MaterialSpecifications", "MaterialTypes", "Operations", "OvertimeRequests", "PackageStyles", "ProductCategories",
        "ProductionActivities", "ProductionActivitySteps", "ProductionScheduleProducts", "ProductionSchedules", "ProductPackages",
        "ProductPackageSubstitutes", "ProductPackings", "ProductPrices", "Products", "ProductSpecifications", "PurchaseOrderItems",
        "PurchaseOrders", "Responses", "RndFormulations", "RndProjects", "RndTrialBatches", "RoutineArds", "RoutineDefinitions",
        "RoutineExecutions", "RoutineSamples", "RoutineTracks", "ShelfMaterialBatches", "ShiftAssignments", "ShiftCategories",
        "ShiftSchedules", "ShiftTypes", "ShipmentInvoices", "SourceRequisitions", "StockTransfers", "SupplierManufacturers",
        "Suppliers", "TermsOfPayments", "UnitOfMeasures", "users", "VendorItems", "Vendors", "WarehouseArrivalLocations",
        "WarehouseLocationRacks", "WarehouseLocations", "WarehouseLocationShelves", "Warehouses"
    ];

    // The other tests install capture against today's tables, so they cannot show a table that servers never began to record.
    [LocalReportHistoryFact]
    public async Task Migrated_servers_record_every_table_the_historical_reports_read()
    {
        var connection = Connection();
        await using var database = new NpgsqlConnection(connection); await database.OpenAsync();
        await Execute(database, "DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await using var context = Context(connection);
        context.Database.SetCommandTimeout(600);
        await context.GetService<IMigrator>().MigrateAsync("20261027170000_ReportHistoryCapture");
        // That migration reads today's catalogue. Servers ran it with the first one, so anything added since needs its own migration.
        await context.Database.ExecuteSqlAsync($"DELETE FROM \"ReportHistoryCoverage\" WHERE NOT \"TableName\" = ANY({FirstRecorded})");
        await context.Database.MigrateAsync();
        var (materialId, _) = Seed(context);
        await context.SaveChangesAsync(); context.ChangeTracker.Clear();
        // Versions recorded before a required column was added do not hold it, as on servers for Materials.IsWhitePlacebo.
        await Execute(database, """
            ALTER TABLE public."ReportHistoryVersions" DISABLE TRIGGER oryx_report_immutable;
            UPDATE public."ReportHistoryVersions" v SET "Payload"=v."Payload" - ARRAY(SELECT a.attname::text FROM pg_attribute a
              JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
              WHERE a.attrelid=format('public.%I',v."TableName")::regclass AND a.attnotnull);
            ALTER TABLE public."ReportHistoryVersions" ENABLE TRIGGER oryx_report_immutable;
            """);
        await Execute(database, ReportHistorySchema.RecordAddedColumns);
        var departmentId = await context.Departments.Where(row => row.Name == "Warehouse owner").Select(row => row.Id).SingleAsync();
        var mapper = Repository.PurchaseUnitTestData.Mapper(context);
        var reports = Reports(context);
        var materials = new APP.Repository.MaterialRepository(context, mapper);
        var collections = new APP.Repository.CollectionRepository(context, mapper);
        var reads = new Dictionary<string, Func<Task<bool>>>
        {
            ["materials stock summary"] = async () => (await reports.GetMaterialsStockSummary(departmentId)).Value.Count == 1,
            ["materials stock batch detail"] = async () => (await reports.GetMaterialsStockBatchDetail(departmentId)).Value.Count == 1,
            ["approved materials"] = async () => (await materials.GetApprovedMaterialsByDepartmentV2(null, departmentId, null)).Value.Count == 1,
            ["inventory valuation"] = async () => (await reports.GetInventoryValuationDetail()).IsSuccess,
            ["product stock summary"] = async () => (await reports.GetProductStockSummaryReport()).IsSuccess,
            ["product stock detail"] = async () => (await reports.GetProductStockDetailedReport()).IsSuccess,
            ["store items"] = async () => (await reports.GetItemsPerStoreType(Store.ItStore, null, null, null)).IsSuccess,
            ["store stock"] = async () => (await reports.GetStockSummaryPerStoreType()).IsSuccess,
            ["vendor items"] = async () => (await reports.GetVendorItemMapping(null, null, null, null, null)).IsSuccess,
            ["vendor item summary"] = async () => (await reports.GetVendorItemMappingPerStoreTypeSummary(null, null, null, null)).IsSuccess,
            ["staff grades"] = async () => (await reports.GetPermanentStaffGradeReport(null)).IsSuccess,
            ["employee master list"] = async () => (await reports.GetEmployeeMasterList(new())).IsSuccess,
            ["attendance"] = async () => (await new APP.Repository.AttendanceRepository(context).GeneralAttendanceReport()).IsSuccess,
            ["material"] = async () => (await materials.GetMaterial(materialId)).IsSuccess,
            ["materials"] = async () => (await materials.GetMaterials()).IsSuccess,
            ["materials page"] = async () => (await materials.GetMaterials(1, 10, null, DOMAIN.Entities.Materials.MaterialKind.Raw)).IsSuccess,
            ["products"] = async () => (await new APP.Repository.ProductRepository(context, mapper).GetProducts(1, 10, null, null, null, null)).IsSuccess,
            ["departments"] = async () => (await new APP.Repository.DepartmentRepository(context, mapper).GetDepartments(1, 10, null, null)).IsSuccess,
            ["item categories"] = async () => (await collections.GetItemCollection("ItemCategory", null)).IsSuccess,
            ["product categories"] = async () => (await collections.GetItemCollection("ProductCategory", null)).IsSuccess,
            ["material categories"] = async () => (await collections.GetItemCollection("MaterialCategory", null)).IsSuccess,
            ["vendors"] = async () => (await context.Vendors.AsNoTracking().ToListAsync()).Count >= 0,
        };
        var failed = new List<string>();
        await using (await ReportHistoryScope.Open(context, await Clock(database)))
            foreach (var (name, read) in reads)
                try { if (!await read()) failed.Add(name); }
                catch (Exception error) when (error is ReportHistoryUnavailableException or InvalidCastException or InvalidOperationException) { failed.Add($"{name}: {error.Message}"); }
        Assert.Empty(failed);
    }

    [LocalReportHistoryFact]
    public async Task Material_stock_replays_holds_and_expiry_and_starts_when_its_own_tables_do()
    {
        var connection = Connection();
        await using var database = new NpgsqlConnection(connection); await database.OpenAsync();
        await Execute(database, "DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await using var context = Context(connection);
        await context.Database.EnsureCreatedAsync();
        await context.Database.OpenConnectionAsync();
        // The hold belongs to a batch whose own schedule and product do not matter here, so its foreign keys are not checked.
        await context.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
        var (materialId, stock) = Seed(context);
        var productionBatch = Guid.NewGuid(); var now = DateTime.UtcNow;
        stock.MaterialBatch.Status = BatchStatus.Available;
        stock.MaterialBatch.ExpiryDate = now.AddDays(-1);
        context.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity { Id = Guid.NewGuid(), MaterialBatch = stock.MaterialBatch, WarehouseLocationShelf = stock.WarehouseLocationShelf,
            Warehouse = stock.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse, UoM = stock.UoM, Quantity = 4, ProductionScheduleProductId = productionBatch });
        context.Requisitions.Add(new DOMAIN.Entities.Requisitions.Requisition { Id = Guid.NewGuid(), Code = "REQ-FIX", RequisitionType = DOMAIN.Entities.Requisitions.RequisitionType.Stock,
            Status = DOMAIN.Entities.Requisitions.RequestStatus.Pending, ProductionScheduleProductId = productionBatch,
            Items = [new() { Id = Guid.NewGuid(), MaterialId = materialId, Quantity = 4, Status = DOMAIN.Entities.Requisitions.RequestStatus.Pending }] });
        await context.SaveChangesAsync(); context.ChangeTracker.Clear();
        await context.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
        await context.Database.CloseConnectionAsync();
        await using (var setup = await database.BeginTransactionAsync())
        { await Execute(database, ReportHistorySchema.InstallSql); await setup.CommitAsync(); }
        // Age the recording: everything from ten days ago, the requisition tables from five, in a migration (transaction) of their own.
        await Execute(database, """
            ALTER TABLE public."ReportHistoryVersions" DISABLE TRIGGER oryx_report_immutable;
            UPDATE public."ReportHistoryVersions" SET "RecordedAt"="RecordedAt" - CASE WHEN "TableName" IN ('Requisitions','RequisitionItems','StockRequisitionIssues') THEN interval '5 days' ELSE interval '10 days' END,
              "TransactionId"=CASE WHEN "TableName" IN ('Requisitions','RequisitionItems','StockRequisitionIssues') THEN 0 ELSE "TransactionId" END;
            ALTER TABLE public."ReportHistoryVersions" ENABLE TRIGGER oryx_report_immutable;
            UPDATE public."ReportHistoryCoverage" SET "AvailableFrom"="AvailableFrom" - CASE WHEN "TableName" IN ('Requisitions','RequisitionItems','StockRequisitionIssues') THEN interval '5 days' ELSE interval '10 days' END;
            """);
        await Execute(database, "UPDATE public.\"Requisitions\" SET \"Status\"=3");
        var coverage = await ReportHistoryScope.Coverage(context);
        Assert.Equal(coverage["Items"], ReportHistoryScope.AvailableFrom(coverage));

        // Before the requisition tables were recorded: other reports work, material stock says when its own history starts.
        await using (await ReportHistoryScope.Open(context, now.AddDays(-7)))
        {
            Assert.Equal(10, Assert.Single((await Reports(context).GetStockSummaryPerStoreType()).Value).TotalQuantity);
            var refused = await Assert.ThrowsAsync<ReportHistoryUnavailableException>(() => Reports(context).GetMaterialsStockSummary());
            Assert.Equal(coverage["Requisitions"], refused.AvailableFrom);
            await Assert.ThrowsAsync<ReportHistoryUnavailableException>(() => Reports(context).GetMaterialsStockBatchDetail());
        }
        // Then: not yet issued, so held, and not yet expired.
        await using (await ReportHistoryScope.Open(context, now.AddDays(-3)))
        {
            var row = Assert.Single((await Reports(context).GetMaterialsStockSummary()).Value);
            Assert.Equal((10m, 0m, 4m, 6m), (row.TotalQuantity, row.ExpiredQuantity, row.ReservedQuantity, row.FreeQuantity));
            var lot = Assert.Single((await Reports(context).GetMaterialsStockBatchDetail()).Value);
            Assert.Equal(("Usable", 4m), (lot.StockState, lot.ReservedQuantity));
        }
        // Now: issued, and past its expiry date.
        var today = Assert.Single((await Reports(context).GetMaterialsStockSummary()).Value);
        Assert.Equal((10m, 10m, 0m, 0m), (today.TotalQuantity, today.ExpiredQuantity, today.ReservedQuantity, today.FreeQuantity));
        await Assert.ThrowsAsync<ReportHistoryUnavailableException>(async () => { await using var ignored = await ReportHistoryScope.Open(context, now.AddDays(-20)); });
    }

    private static APP.Repository.ReportRepository Reports(ApplicationDbContext context) =>
        new(context, null!, null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<APP.Repository.ReportRepository>.Instance);

    private static (Guid MaterialId, ShelfMaterialBatch Stock) Seed(ApplicationDbContext context)
    {
        var unit = new DOMAIN.Entities.Base.UnitOfMeasure { Id=Guid.NewGuid(),Name="Pieces",Symbol="pcs" };
        var item = new Item { Id=Guid.NewGuid(),Name="Fixture item",Code="FIX-1",UnitOfMeasure=unit,Store=Store.ItStore,AvailableQuantity=10,MinimumLevel=2,MaximumLevel=100,ReorderLevel=5,IsActive=true };
        context.Items.Add(item);
        var material = new DOMAIN.Entities.Materials.Material { Id=Guid.NewGuid(),Name="Raw fixture",Code="RAW-FIX",Kind=DOMAIN.Entities.Materials.MaterialKind.Raw };
        var department = new DOMAIN.Entities.Departments.Department {Id=Guid.NewGuid(),Name="Warehouse owner"};
        var shelf = new WarehouseLocationShelf {Id=Guid.NewGuid(),Name="Shelf",WarehouseLocationRack=new WarehouseLocationRack {Id=Guid.NewGuid(),Name="Rack",WarehouseLocation=new WarehouseLocation {Id=Guid.NewGuid(),Name="Location",Warehouse=new Warehouse {Id=Guid.NewGuid(),Name="Raw warehouse",Type=WarehouseType.RawMaterialStorage,Department=department}}}};
        var stock = new ShelfMaterialBatch {Id=Guid.NewGuid(),WarehouseLocationShelf=shelf,Quantity=10,UoM=unit,MaterialBatch=new MaterialBatch {Id=Guid.NewGuid(),Material=material,UoM=unit,BatchNumber="HISTORY-1",TotalQuantity=10}};
        context.ShelfMaterialBatches.Add(stock);
        context.Products.Add(new DOMAIN.Entities.Products.Product { Id=Guid.NewGuid(),Name="Product fixture",Code="PROD-FIX",Prices=[new DOMAIN.Entities.Products.ProductPrices {Price=10,PriceUoM="box",Date=DateTime.UtcNow}] });
        return (material.Id, stock);
    }
}
