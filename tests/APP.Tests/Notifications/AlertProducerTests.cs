using APP.IRepository;
using APP.Repository;
using APP.Services.Background;
using APP.Services.NotificationService;
using APP.Tests.Repository;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Tickets;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Notifications;

public class AlertProducerTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; set; }
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }
    private static ApplicationDbContext Context(Actor actor) => new(Options(), actor);
    private static DbContextOptions<ApplicationDbContext> Options() => new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    private static User Person(string name) => new() { Id = Guid.NewGuid(), UserName = $"{name}-{Guid.NewGuid():N}", FirstName = name, LastName = "Mensah" };
    private static IBackgroundWorkerService Alerts(ApplicationDbContext context) =>
        new BackgroundWorkerService(null!, null!, null!, null!, null!, null!, null!, new AlertRequestStager(context));

    [Fact]
    public async Task An_arrived_shipment_is_one_alert_naming_each_requester_once()
    {
        var actor = new Actor();
        await using var context = Context(actor);
        var requester = Person("Ama"); var bystander = Person("Kofi");
        context.Users.AddRange(requester, bystander); await context.SaveChangesAsync();
        actor.UserId = requester.Id;
        var asked = new[] { "REQ-1", "REQ-2" }.Select(code => new Requisition { Id = Guid.NewGuid(), Code = code, DepartmentId = Guid.NewGuid() }).ToList();
        var source = new SourceRequisition { Id = Guid.NewGuid(), Code = "SR-1", Items = asked.Select(item => new SourceRequisitionItem { Id = Guid.NewGuid(), RequisitionId = item.Id }).ToList() };
        var order = new PurchaseOrder { Id = Guid.NewGuid(), Code = "PO-1", SourceRequisitionId = source.Id };
        var invoice = new ShipmentInvoice { Id = Guid.NewGuid(), Code = "INV-1", Items = [new ShipmentInvoiceItem { Id = Guid.NewGuid(), PurchaseOrderId = order.Id }] };
        var shipment = new ShipmentDocument { Id = Guid.NewGuid(), Code = "SH-1", ShipmentInvoiceId = invoice.Id, ShipmentInvoice = invoice };
        context.AddRange(asked); context.AddRange(source, order, invoice, shipment); await context.SaveChangesAsync();

        var repository = new ProcurementRepository(context, null!, null!, null!, HrTestWorld.Stub<IApprovalRepository>(), Alerts(context), null!);
        Assert.True((await repository.MarkShipmentAsArrived(shipment.Id, requester.Id)).IsSuccess);

        var alert = await context.Set<AlertDispatchRequest>().SingleAsync(item => item.RelatedEntityId == shipment.Id);
        Assert.Equal([requester.Id], alert.AssignedUserIds);
        Assert.Null(alert.DepartmentId); Assert.Equal(shipment.Id, alert.ShipmentDocumentId);
    }

    [Fact]
    public async Task A_ticket_alert_is_stored_for_delivery_instead_of_sent_in_the_request()
    {
        await using var context = Context(new Actor());
        var reporter = Person("Ama"); var agent = Person("Kofi");
        var ticket = new Ticket { Id = Guid.NewGuid(), TicketNumber = "IT-000001", Title = "Printer", Description = "Jammed", ReportedById = reporter.Id, AssignedToId = agent.Id };
        context.Users.AddRange(reporter, agent); context.Add(ticket); await context.SaveChangesAsync();

        Assert.True((await new TicketRepository(context, null!, null!, Alerts(context)).AddComment(ticket.Id, "Still jammed", reporter.Id)).IsSuccess);

        var alert = Assert.Single(context.Set<AlertDispatchRequest>());
        Assert.Equal(NotificationType.TicketCommentAdded, alert.Type); Assert.Equal([agent.Id], alert.AssignedUserIds);
    }
}
