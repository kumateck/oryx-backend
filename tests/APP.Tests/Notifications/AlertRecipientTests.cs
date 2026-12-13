using APP.Services.NotificationService;
using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Notifications;
public class AlertRecipientTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }
    private sealed class Capture : INotificationService
    {
        public List<(NotificationDto Event, List<AlertType> Channels)> Sent { get; } = [];
        public Task SendNotification(NotificationDto notification, List<AlertType> alertTypes) { Sent.Add((notification, alertTypes)); return Task.CompletedTask; }
    }
    private static ApplicationDbContext Context() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());
    private static User User(Guid? department = null, bool disabled = false) => new() {
        Id = Guid.NewGuid(), UserName = Guid.NewGuid().ToString(), FirstName = "Reviewer", LastName = "One", DepartmentId = department, IsDisabled = disabled,
    };
    private static Department Department(DepartmentType type) => new() { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString(), Type = type };
    private static Task Send(ApplicationDbContext context, Capture capture, Guid? department, List<User> assigned, string type = null, Guid? id = null) =>
        new AlertProcessor(context, null!, capture).Process("Event", NotificationType.BmrBprRequested, department, assigned, null, type, id, null, null, null, null);
    private static async Task<List<Guid>> Told(ApplicationDbContext context, Guid? department, List<User> assigned, string type = null, Guid? id = null)
    {
        var capture = new Capture(); await Send(context, capture, department, assigned, type, id);
        return Assert.Single(capture.Sent).Event.Recipients.Select(user => user.Id).Order().ToList();
    }
    private static List<Guid> Ids(params User[] users) => users.Select(user => user.Id).Order().ToList();
    private static Alert Rule(params User[] users) => new() {
        Title = "Review", NotificationType = NotificationType.BmrBprRequested, AlertTypes = [AlertType.InApp],
        Users = users.Select(user => new AlertUser { UserId = user.Id, User = user }).ToList(),
    };
    [Fact]
    public async Task Every_active_configuration_contributes_without_duplicate_recipients()
    {
        await using var context = Context();
        var first = User(); var second = User(); var disabled = User(disabled: true);
        context.Users.AddRange(first, second, disabled); context.Alerts.AddRange(Rule(first), Rule(first, second, disabled));
        await context.SaveChangesAsync(); var capture = new Capture();
        await new AlertProcessor(context, null!, capture).Process("Actual event", NotificationType.BmrBprRequested, null, [], null, null, null, null, null, null, null);
        var sent = Assert.Single(capture.Sent);
        Assert.Equal(2, sent.Event.Recipients.Count);
        Assert.Contains(sent.Event.Recipients, user => user.Id == first.Id);
        Assert.Contains(sent.Event.Recipients, user => user.Id == second.Id);
    }
    [Fact]
    public async Task Production_people_get_only_their_own_department_and_everyone_else_gets_all()
    {
        await using var context = Context();
        var beta = Department(DepartmentType.Production); var syrup = Department(DepartmentType.Production);
        var stores = Department(DepartmentType.NonProduction); var it = Department(DepartmentType.NonProduction);
        var own = User(beta.Id); var other = User(syrup.Id); var keeper = User(stores.Id); var support = User(it.Id); var none = User();
        var assigned = User(syrup.Id);
        context.AddRange(beta, syrup, stores, it);
        context.Users.AddRange(own, other, keeper, support, none, assigned); context.Alerts.Add(Rule(own, other, keeper, support, none));
        await context.SaveChangesAsync();

        Assert.Equal(Ids(own, keeper, support, none), await Told(context, beta.Id, []));
        // An alert from a team outside production is not for production people, but still reaches every other team.
        Assert.Equal(Ids(keeper, support, none), await Told(context, it.Id, []));
        // With no department it cannot be shown to be theirs, so production people are left out. People it names are always told.
        Assert.Equal(Ids(keeper, support, none), await Told(context, null, []));
        Assert.Equal(Ids(own, keeper, support, none, assigned), await Told(context, beta.Id, [assigned]));
    }
    [Fact]
    public async Task A_request_is_scoped_by_the_department_on_its_record()
    {
        await using var context = Context();
        var beta = Department(DepartmentType.Production); var syrup = Department(DepartmentType.Production); var hr = Department(DepartmentType.NonProduction);
        var own = User(beta.Id); var other = User(syrup.Id); var officer = User(hr.Id);
        var overtime = new OvertimeRequest { Id = Guid.NewGuid(), Code = "OT-1", DepartmentId = beta.Id, StartTime = "08:00 AM", EndTime = "10:00 AM", Justification = "Backlog" };
        context.AddRange(beta, syrup, hr, overtime);
        context.Users.AddRange(own, other, officer); context.Alerts.Add(Rule(own, other, officer));
        await context.SaveChangesAsync();
        Assert.Equal(Ids(own, officer), await Told(context, null, [], nameof(OvertimeRequest), overtime.Id));
    }
    [Fact]
    public async Task A_shipment_for_two_departments_is_one_alert_for_both()
    {
        await using var context = Context();
        var beta = Department(DepartmentType.Production); var syrup = Department(DepartmentType.Production); var tablets = Department(DepartmentType.Production);
        var first = User(beta.Id); var second = User(syrup.Id); var outside = User(tablets.Id); var stores = User();
        var asked = new[] { beta, syrup }.Select(item => new Requisition { Id = Guid.NewGuid(), Code = item.Name, DepartmentId = item.Id }).ToList();
        var source = new SourceRequisition { Id = Guid.NewGuid(), Code = "SR-1", Items = asked.Select(item => new SourceRequisitionItem { Id = Guid.NewGuid(), RequisitionId = item.Id }).ToList() };
        var order = new PurchaseOrder { Id = Guid.NewGuid(), Code = "PO-1", SourceRequisitionId = source.Id };
        var invoice = new ShipmentInvoice { Id = Guid.NewGuid(), Code = "INV-1", Items = [new ShipmentInvoiceItem { Id = Guid.NewGuid(), PurchaseOrderId = order.Id }] };
        var shipment = new ShipmentDocument { Id = Guid.NewGuid(), Code = "SH-1", ShipmentInvoiceId = invoice.Id, ShipmentInvoice = invoice };
        context.AddRange(beta, syrup, tablets); context.AddRange(asked); context.AddRange(source, order, invoice, shipment);
        context.Users.AddRange(first, second, outside, stores); context.Alerts.Add(Rule(first, second, outside, stores));
        await context.SaveChangesAsync();
        Assert.Equal(Ids(first, second, stores), await Told(context, null, [first], nameof(ShipmentDocument), shipment.Id));
    }
    [Fact]
    public async Task Expired_stock_reaches_the_production_departments_holding_it_and_every_other_team()
    {
        await using var context = Context();
        var beta = Department(DepartmentType.Production); var syrup = Department(DepartmentType.Production); var quality = Department(DepartmentType.NonProduction);
        var supervisor = User(beta.Id); var manager = User(syrup.Id); var qa = User(quality.Id);
        context.AddRange(beta, syrup, quality);
        context.Users.AddRange(supervisor, manager, qa); context.Alerts.Add(Rule(supervisor, manager, qa));
        var batch = new MaterialBatch { Id = Guid.NewGuid(), BatchNumber = "RM-1" };
        WarehouseLocationShelf Shelf(Department owner) => new() { Id = Guid.NewGuid(), WarehouseLocationRack = new WarehouseLocationRack { Id = Guid.NewGuid(),
            WarehouseLocation = new WarehouseLocation { Id = Guid.NewGuid(), Warehouse = new Warehouse { Id = Guid.NewGuid(), Name = owner.Name, DepartmentId = owner.Id } } } };
        var inBeta = new ShelfMaterialBatch { Id = Guid.NewGuid(), MaterialBatchId = batch.Id, Quantity = 5, WarehouseLocationShelf = Shelf(beta) };
        var inSyrup = new ShelfMaterialBatch { Id = Guid.NewGuid(), MaterialBatchId = batch.Id, Quantity = 0, WarehouseLocationShelf = Shelf(syrup) };
        context.AddRange(batch, inBeta, inSyrup); await context.SaveChangesAsync();
        Task<List<Guid>> Reached() => Told(context, null, [], nameof(MaterialBatch), batch.Id);

        Assert.Equal(Ids(supervisor, qa), await Reached()); // Syrup's shelf is empty.
        inSyrup.Quantity = 2; await context.SaveChangesAsync();
        Assert.Equal(Ids(supervisor, manager, qa), await Reached()); // Both departments hold some.
        inBeta.Quantity = inSyrup.Quantity = 0; await context.SaveChangesAsync();
        Assert.Equal(Ids(qa), await Reached()); // Nobody holds it.
    }
    [Theory]
    [InlineData("MaterialBatch")] [InlineData("BatchManufacturingRecord")] [InlineData("BatchPackagingRecord")] [InlineData("ProductionActivityStep")] [InlineData("StepException")]
    [InlineData("LeaveRequest")] [InlineData("OvertimeRequest")] [InlineData("StaffRequisition")] [InlineData("ShiftSchedule")]
    [InlineData("ShiftSwapRequest")] [InlineData("ShiftHandover")] [InlineData("TrainingRecord")] [InlineData("LeaverCase")]
    [InlineData("EmploymentContract")] [InlineData("ShipmentDocument")]
    public void Department_lookups_run_on_postgres(string type)
    {
        // Building the SQL needs no server, and fails when PostgreSQL cannot run the query.
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=unused").Options, new Actor());
        Assert.Contains("DepartmentId", new AlertDepartments(context).Of(type, Guid.NewGuid()).Distinct().ToQueryString());
    }
    [Fact]
    public async Task The_people_an_alert_names_are_told_without_a_rule_but_not_when_it_is_disabled()
    {
        await using var context = Context(); var assignee = User();
        context.Users.Add(assignee); await context.SaveChangesAsync();
        var capture = new Capture();
        await Send(context, capture, null, [assignee]);
        var sent = Assert.Single(capture.Sent);
        Assert.Equal(assignee.Id, Assert.Single(sent.Event.Recipients).Id);
        Assert.Equal([AlertType.InApp], sent.Channels);

        var rule = Rule(); rule.IsDisabled = true; context.Alerts.Add(rule); await context.SaveChangesAsync();
        capture.Sent.Clear();
        await Send(context, capture, null, [assignee]);
        Assert.Empty(capture.Sent);
    }
    [Fact]
    public async Task A_delay_is_kept_and_someone_in_two_rules_is_told_once_at_the_earlier_time()
    {
        await using var context = Context(); var both = User(); var late = User();
        var prompt = Rule(both); var delayed = Rule(both, late); delayed.TimeFrame = TimeSpan.FromHours(2);
        context.Users.AddRange(both, late); context.Alerts.AddRange(prompt, delayed); await context.SaveChangesAsync();
        var capture = new Capture(); var before = DateTime.UtcNow;
        await Send(context, capture, null, []);
        Assert.Equal(2, capture.Sent.Count);
        var now = capture.Sent.Single(item => item.Event.Recipients.Any(user => user.Id == both.Id)).Event;
        var later = capture.Sent.Single(item => item.Event.Recipients.Any(user => user.Id == late.Id)).Event;
        Assert.Single(now.Recipients); Assert.Single(later.Recipients);
        Assert.True(now.SentAt < before.AddMinutes(1)); Assert.True(later.SentAt >= before.AddHours(2));
    }
    [Fact]
    public async Task Production_alert_skips_other_production_departments_but_keeps_other_teams()
    {
        await using var context = Context();
        var beta = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "Beta", Type = SHARED.DepartmentType.Production };
        var syrup = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "Syrup", Type = SHARED.DepartmentType.Production };
        var qa = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "QA", Type = SHARED.DepartmentType.NonProduction };
        var product = new DOMAIN.Entities.Products.Product { Id = Guid.NewGuid(), Name = "Amoxicillin", DepartmentId = beta.Id };
        var batch = new DOMAIN.Entities.ProductionSchedules.ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = product.Id, Product = product };
        var record = new DOMAIN.Entities.Products.Production.BatchManufacturingRecord { Id = Guid.NewGuid(), BatchNumber = "B-1", ProductionScheduleProductId = batch.Id, ProductionScheduleProduct = batch };
        var own = User(beta.Id); var other = User(syrup.Id); var reviewer = User(qa.Id);
        context.AddRange(beta, syrup, qa, product, batch, record);
        context.Users.AddRange(own, other, reviewer); context.Alerts.Add(Rule(own, other, reviewer));
        await context.SaveChangesAsync(); var capture = new Capture();
        await new AlertProcessor(context, null!, capture).Process("Batch manufacturing record created", NotificationType.BmrBprRequested, null, [],
            null, nameof(DOMAIN.Entities.Products.Production.BatchManufacturingRecord), record.Id, null, null, null, null);
        var recipients = Assert.Single(capture.Sent).Event.Recipients;
        Assert.Contains(recipients, user => user.Id == own.Id);
        Assert.Contains(recipients, user => user.Id == reviewer.Id);
        Assert.DoesNotContain(recipients, user => user.Id == other.Id);
    }
}
