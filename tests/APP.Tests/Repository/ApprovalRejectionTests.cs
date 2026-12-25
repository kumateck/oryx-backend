using APP.Repository;
using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Whoever raised a document decides it only with their own stage, a rejection is marked and reported, and a rejected document can be sent again.</summary>
public sealed class ApprovalRejectionTests
{
    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private static readonly Guid Raiser = Guid.NewGuid(), Approver = Guid.NewGuid(), Optional = Guid.NewGuid();

    private static ApplicationDbContext Db() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(item => item.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new Nobody());

    private static ApprovalRepository Repository(ApplicationDbContext db, Guid? caller = null)
    {
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        if (caller is { } person) http.HttpContext.Items["Sub"] = person.ToString();
        return new(db, null!, null!, null!, NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher(), null, http);
    }

    /// <summary>Saving stamps whoever is signed in as the creator, so the raiser is set afterwards.</summary>
    private static async Task Save(ApplicationDbContext db, DOMAIN.Entities.Base.BaseEntity document, Guid raiser)
    {
        db.Add(document);
        await db.SaveChangesAsync();
        document.CreatedById = raiser;
        await db.SaveChangesAsync();
    }

    private static void People(ApplicationDbContext db) => db.Users.AddRange(
        new User { Id = Raiser, UserName = "kofi", FirstName = "Kofi", LastName = "Boateng" }, new User { Id = Approver, UserName = "ama", FirstName = "Ama", LastName = "Mensah" });

    private static async Task Workflow(ApplicationDbContext db, string type, params (int Order, Guid User, bool Required)[] stages)
    {
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = type };
        db.Add(approval);
        db.AddRange(stages.Select(stage => new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = stage.Order, UserId = stage.User, Required = stage.Required }));
        await db.SaveChangesAsync();
    }

    private static async Task<JobRequest> Job(ApplicationDbContext db, Guid? raiser = null)
    {
        var job = new JobRequest { Id = Guid.NewGuid(), Code = "J1" };
        await Save(db, job, raiser ?? Raiser);
        await Repository(db).CreateInitialApprovalsAsync(nameof(JobRequest), job.Id);
        return job;
    }

    [Fact]
    public async Task Requester_is_told_the_open_role_then_the_next_named_approver()
    {
        await using var db = Db();
        People(db);
        var role = new Role { Id = Guid.NewGuid(), Name = "qa", DisplayName = "QA Manager" };
        var configuration = new Approval { Id = Guid.NewGuid(), ItemType = nameof(JobRequest) };
        db.AddRange(role, configuration, new IdentityUserRole<Guid> { UserId = Optional, RoleId = role.Id });
        var requesterRole = new Role { Id = Guid.NewGuid(), Name = "Requesters" };
        const string key = PermissionKeys.CanViewOwnApprovalRouting;
        db.AddRange(requesterRole,
            new IdentityUserRole<Guid> { UserId = Raiser, RoleId = requesterRole.Id },
            new IdentityUserRole<Guid> { UserId = Approver, RoleId = requesterRole.Id },
            new IdentityRoleClaim<Guid> { Id = 1, RoleId = requesterRole.Id, ClaimType = AppConstants.Permission, ClaimValue = key },
            new PermissionType { Id = Guid.NewGuid(), RoleClaimId = 1, Key = key, Type = "Access" });
        db.ApprovalStages.AddRange(
            new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = configuration.Id, Order = 1, RoleId = role.Id, Required = true },
            new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = configuration.Id, Order = 2, UserId = Approver, Required = true },
            new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = configuration.Id, Order = 3, UserId = Optional });
        await db.SaveChangesAsync();

        var job = await Job(db);
        var repository = Repository(db);
        await repository.CreateInitialApprovalsAsync(nameof(JobRequest), job.Id);
        var initial = await db.Notifications.SingleAsync();
        Assert.Equal(NotificationType.ApprovalRouted, initial.Type);
        Assert.Equal("Job request J1 is awaiting approval from QA Manager (role).", initial.Message);
        Assert.Equal(Raiser, Assert.Single(initial.Recipients));
        Assert.Equal(job.Id, initial.RelatedEntityId);
        Assert.Equal(initial.Id, (await db.Set<NotificationDelivery>().SingleAsync()).NotificationId);
        var routing = new ApprovalRoutingQuery(db);
        var firstAssignment = await routing.Read(nameof(JobRequest), job.Id, Raiser);
        Assert.True(firstAssignment.Value.Pending);
        Assert.Equal("QA Manager (role)", Assert.Single(firstAssignment.Value.Assignees));
        Assert.Equal("ApprovalRouting.NotFound", (await routing.Read(nameof(JobRequest), job.Id, Approver)).Error.Code);
        Assert.Equal("ApprovalRouting.Permission", (await routing.Read(nameof(JobRequest), job.Id, Optional)).Error.Code);

        var early = await repository.ApproveItem(nameof(JobRequest), job.Id, Approver, []);
        Assert.False(early.IsSuccess);
        Assert.Equal(1, await db.Notifications.CountAsync());
        var first = await repository.ApproveItem(nameof(JobRequest), job.Id, Optional, [role.Id]);
        Assert.True(first.IsSuccess, first.Error.Description);
        var next = await db.Notifications.SingleAsync(item => item.Id != initial.Id);
        Assert.Equal("Job request J1 is awaiting approval from Ama Mensah.", next.Message);
        Assert.Equal(Raiser, Assert.Single(next.Recipients));
        var nextAssignment = await routing.Read(nameof(JobRequest), job.Id, Raiser);
        Assert.Equal("Ama Mensah", Assert.Single(nextAssignment.Value.Assignees));
        var done = await repository.ApproveItem(nameof(JobRequest), job.Id, Approver, []);
        Assert.True(done.IsSuccess, done.Error.Description);
        Assert.Equal(2, await db.Notifications.CountAsync());
        Assert.False((await routing.Read(nameof(JobRequest), job.Id, Raiser)).Value.Pending);
    }

    [Fact]
    public async Task An_automatically_approved_request_has_no_pending_approver_notice()
    {
        await using var db = Db();
        var job = await Job(db);
        Assert.True(job.Approved);
        Assert.Empty(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task A_raiser_named_on_the_open_stage_approves_or_rejects_their_own_document()
    {
        foreach (var approve in new[] { true, false })
        {
            await using var db = Db();
            await Workflow(db, nameof(JobRequest), (1, Raiser, true));
            var job = await Job(db);
            Assert.Equal(job.Id, Assert.Single(await Repository(db).GetPendingApprovalKeys(Raiser, [])).Id);
            var decided = approve ? await Repository(db, Raiser).ApproveItem(nameof(JobRequest), job.Id, Raiser, [])
                : await Repository(db, Raiser).RejectItem(nameof(JobRequest), job.Id, Raiser, [], "No");
            Assert.True(decided.IsSuccess, decided.IsSuccess ? "" : decided.Error.ToString());
            Assert.Equal((approve, !approve), (job.Approved, job.ApprovalRejectedAt.HasValue));
            Assert.Equal(Raiser, Assert.Single(db.ApprovalActionLogs).UserId);
        }
    }

    [Fact]
    public async Task A_raiser_the_workflow_does_not_name_cannot_decide_even_through_a_delegation()
    {
        await using var db = Db();
        await Workflow(db, nameof(JobRequest), (1, Approver, true));
        var job = await Job(db);
        Assert.Empty(await Repository(db).GetPendingApprovalKeys(Raiser, []));
        Assert.False((await Repository(db, Raiser).ApproveItem(nameof(JobRequest), job.Id, Raiser, [])).IsSuccess);

        // The approver handed their approvals to the person who raised it.
        Assert.Equal("Approval.OwnWork", (await Repository(db, Raiser).ApproveItem(nameof(JobRequest), job.Id, Approver, [])).Error.Code);
        Assert.Equal("Approval.OwnWork", (await Repository(db, Raiser).RejectItem(nameof(JobRequest), job.Id, Approver, [], "No")).Error.Code);
        Assert.Empty(await Repository(db).GetPendingApprovalKeys(Approver, [], Raiser));
        Assert.False(job.Approved);
        Assert.Empty(db.ApprovalActionLogs);
    }

    [Fact]
    public async Task Production_order_submitter_needs_the_active_assignment_and_current_approval_grant()
    {
        await using var db = Db();
        People(db);
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-SELF" };
        await Save(db, order, Raiser);
        await Workflow(db, nameof(ProductionOrder), (1, Raiser, true));
        var repository = Repository(db, Raiser);
        await repository.CreateInitialApprovalsAsync(nameof(ProductionOrder), order.Id);
        Assert.Contains(await repository.GetPendingApprovalKeys(Raiser, []), entry => entry.Id == order.Id);
        Assert.Equal("Approval.Permission", (await repository.ApproveItem(nameof(ProductionOrder), order.Id, Raiser, [])).Error.Code);
        Assert.False(order.Approved);
        Assert.DoesNotContain(await repository.GetPendingApprovalKeys(Raiser, [], Approver), entry => entry.Id == order.Id);

        var role = new Role { Id = Guid.NewGuid(), Name = "Production approver" };
        var claim = new IdentityRoleClaim<Guid> { Id = 1, RoleId = role.Id, ClaimType = AppConstants.Permission,
            ClaimValue = PermissionKeys.CanApprovePendingApproval };
        db.AddRange(role, claim, new IdentityUserRole<Guid> { UserId = Raiser, RoleId = role.Id },
            new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = claim.ClaimValue, Type = "Access" });
        await db.SaveChangesAsync();

        var approved = await repository.ApproveItem(nameof(ProductionOrder), order.Id, Raiser, []);
        Assert.True(approved.IsSuccess, approved.Error.Description);
        Assert.True(order.Approved);
        Assert.Equal(Raiser, (await db.ApprovalActionLogs.SingleAsync()).UserId);
    }

    [Fact]
    public async Task The_person_who_prepared_payroll_may_take_it_back_when_named()
    {
        await using var db = Db();
        var run = new PayrollRun
        {
            Id = Guid.NewGuid(), Status = PayrollRunStatus.PendingApproval,
            Approvals = [new PayrollRunApproval { Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), Order = 1, Required = true, UserId = Raiser, ActivatedAt = DateTime.UtcNow }],
        };
        await Save(db, run, Raiser);
        Assert.True((await Repository(db, Raiser).RejectItem(nameof(PayrollRun), run.Id, Raiser, [], "Wrong month")).IsSuccess);
        Assert.Equal(PayrollRunStatus.Draft, run.Status);
        // They rejected it themselves, so nothing is sent to them.
        Assert.Empty(db.Set<AlertDispatchRequest>());
    }

    [Fact]
    public async Task An_optional_stage_never_holds_the_document_up_and_may_still_be_signed_first()
    {
        foreach (var optionalSigns in new[] { false, true })
        {
            await using var db = Db();
            await Workflow(db, nameof(JobRequest), (1, Optional, false), (2, Approver, true));
            var job = await Job(db);
            if (optionalSigns) Assert.True((await Repository(db).ApproveItem(nameof(JobRequest), job.Id, Optional, [])).IsSuccess);
            Assert.False(job.Approved);
            Assert.True((await Repository(db).ApproveItem(nameof(JobRequest), job.Id, Approver, [])).IsSuccess);
            Assert.True(job.Approved);
            Assert.Empty(await Repository(db).GetPendingApprovalKeys(Optional, []));
            Assert.Equal("Approval.Unauthorized", (await Repository(db).RejectItem(nameof(JobRequest), job.Id, Optional, [], "Late")).Error.Code);
            Assert.True(job.Approved);
        }
    }

    [Fact]
    public async Task A_comment_too_long_to_keep_is_refused_and_formatting_is_left_out_of_the_alert()
    {
        await using var db = Db();
        await Workflow(db, nameof(JobRequest), (1, Approver, true));
        People(db);
        var job = await Job(db);
        Assert.Equal("Approval.Comments", (await Repository(db).RejectItem(nameof(JobRequest), job.Id, Approver, [], new string('x', 1001))).Error.Code);
        Assert.Null(job.ApprovalRejectedAt);
        Assert.True((await Repository(db).RejectItem(nameof(JobRequest), job.Id, Approver, [], "<p>Add a drawing &amp; a date</p>")).IsSuccess);
        var alert = Assert.Single(db.Set<AlertDispatchRequest>());
        Assert.Contains("Reason: Add a drawing & a date", alert.Message);
    }

    [Fact]
    public async Task A_rejection_is_marked_reported_and_sent_again_by_someone_with_the_edit_key()
    {
        await using var db = Db();
        await Workflow(db, nameof(JobRequest), (1, Approver, true));
        People(db);
        var job = await Job(db);
        Assert.Equal("Approval.NotRejected", (await Repository(db).Resubmit(nameof(JobRequest), job.Id, Raiser, null)).Error.Code);
        Assert.Null((await Repository(db).GetRejection(nameof(JobRequest), job.Id, Raiser)).Value.RejectedAt);

        Assert.True((await Repository(db).RejectItem(nameof(JobRequest), job.Id, Approver, [], " Add a drawing ")).IsSuccess);
        Assert.NotNull(job.ApprovalRejectedAt);
        var alert = Assert.Single(db.Set<AlertDispatchRequest>());
        Assert.Equal((NotificationType.ApprovalRejected, "Job request J1 was rejected. Reason: Add a drawing"), (alert.Type, alert.Message));
        Assert.Equal([Raiser], alert.AssignedUserIds);
        Assert.Equal((nameof(JobRequest), job.Id), (alert.RelatedEntityType, alert.RelatedEntityId));

        // Deny: seeing why is open to whoever opens the record, sending it again is not.
        var refused = await Repository(db).GetRejection(nameof(JobRequest), job.Id, Raiser);
        Assert.Equal(("Ama Mensah", "Add a drawing", false), (refused.Value.RejectedBy, refused.Value.Reason, refused.Value.CanResubmit));
        Assert.Equal("Approval.Permission", (await Repository(db).Resubmit(nameof(JobRequest), job.Id, Raiser, null)).Error.Code);
        Assert.NotNull(job.ApprovalRejectedAt);

        // Allow.
        await SharedDensityTransferTests.Grant(db, Raiser, PermissionKeys.CanEditJobRequest);
        Assert.True((await Repository(db).GetRejection(nameof(JobRequest), job.Id, Raiser)).Value.CanResubmit);
        Assert.True((await Repository(db).Resubmit(nameof(JobRequest), job.Id, Raiser, "Drawing attached")).IsSuccess);
        Assert.Null(job.ApprovalRejectedAt);
        Assert.Contains(db.ApprovalActionLogs, log => log.UserId == Raiser && log.Comments == "Sent for approval again. Drawing attached");
        Assert.Equal("Approval.NotRejected", (await Repository(db).Resubmit(nameof(JobRequest), job.Id, Raiser, null)).Error.Code);
        Assert.Single(await Repository(db).GetPendingApprovalKeys(Approver, []));
        Assert.True((await Repository(db).ApproveItem(nameof(JobRequest), job.Id, Approver, [])).IsSuccess);
        Assert.True(job.Approved);
    }

    [Theory]
    [InlineData(MaterialKind.Raw, PermissionKeys.CanEditRawMaterialPurchaseRequisition, PermissionKeys.CanEditPackageMaterialPurchaseRequisition)]
    [InlineData(MaterialKind.Package, PermissionKeys.CanEditPackageMaterialPurchaseRequisition, PermissionKeys.CanEditRawMaterialPurchaseRequisition)]
    public async Task A_purchase_requisition_is_sent_again_with_the_key_of_its_materials(MaterialKind kind, string key, string other)
    {
        await using var db = Db();
        People(db);
        var request = new Requisition
        {
            Id = Guid.NewGuid(), Code = "PR1", RequisitionType = RequisitionType.Purchase, RequestedById = Raiser, ApprovalRejectedAt = DateTime.UtcNow,
            Items = [new RequisitionItem { Id = Guid.NewGuid(), Material = new Material { Id = Guid.NewGuid(), Code = "M1", Name = "Item", Kind = kind }, Quantity = 1 }],
        };
        db.Add(request);
        await db.SaveChangesAsync();
        await SharedDensityTransferTests.Grant(db, Raiser, other);
        Assert.Equal("Approval.Permission", (await Repository(db).Resubmit("PurchaseRequisition", request.Id, Raiser, null)).Error.Code);
        await SharedDensityTransferTests.Grant(db, Raiser, key);
        Assert.True((await Repository(db).GetRejection("PurchaseRequisition", request.Id, Raiser)).Value.CanResubmit);
        // The stored type decides, not the one in the address.
        Assert.Equal("Approval.NotFound", (await Repository(db).Resubmit("TrialRequisition", request.Id, Raiser, null)).Error.Code);
    }

    [Fact]
    public async Task A_rejected_purchase_order_goes_back_to_its_check_before_its_approvers()
    {
        await using var db = Db();
        People(db);
        var supplier = new Supplier { Id = Guid.NewGuid(), Name = "Supplier" };
        var order = new PurchaseOrder { Id = Guid.NewGuid(), Code = "PO1", Status = PurchaseOrderStatus.Pending, Supplier = supplier,
            SourceRequisition = new SourceRequisition { Id = Guid.NewGuid(), Supplier = supplier }, ApprovalRejectedAt = DateTime.UtcNow };
        db.Add(order);
        await db.SaveChangesAsync();
        Assert.Equal("Approval.Permission", (await Repository(db).Resubmit(nameof(PurchaseOrder), order.Id, Raiser, null)).Error.Code);
        var target = await APP.Services.Reviews.ReviewDocumentTypes.LoadAsync(db, nameof(PurchaseOrder), order.Id);
        await SharedDensityTransferTests.Grant(db, Raiser, [.. target.ResubmitKeys]);
        Assert.True((await Repository(db).Resubmit(nameof(PurchaseOrder), order.Id, Raiser, null)).IsSuccess);
        Assert.Equal((PurchaseOrderStatus.PendingCheck, (DateTime?)null), (order.Status, order.ApprovalRejectedAt));
        Assert.Equal(DocumentReviewStatus.AwaitingReview, Assert.Single(db.DocumentReviews).Status);
        Assert.False(order.Approved);
    }

    [Fact]
    public async Task Whoever_raised_a_requisition_may_approve_it_with_their_own_stage()
    {
        await using var db = Db();
        People(db);
        await Workflow(db, "RawStockRequisition", (1, Raiser, true));
        await Workflow(db, "PurchaseRequisition", (1, Raiser, true));
        var stock = new Requisition { Id = Guid.NewGuid(), Code = "RM1", RequisitionType = RequisitionType.Stock, RequestedById = Raiser };
        var purchase = new Requisition { Id = Guid.NewGuid(), Code = "PR1", RequisitionType = RequisitionType.Purchase, RequestedById = Raiser };
        await Save(db, stock, Raiser);
        await Save(db, purchase, Raiser);
        await Repository(db).CreateInitialApprovalsAsync("RawStockRequisition", stock.Id);
        await Repository(db).CreateInitialApprovalsAsync("PurchaseRequisition", purchase.Id);

        Assert.Equal(new[] { stock.Id, purchase.Id }.Order(), (await Repository(db).GetPendingApprovalKeys(Raiser, [])).Select(key => key.Id).Order());
        Assert.True((await Repository(db, Raiser).ApproveItem("PurchaseRequisition", purchase.Id, Raiser, [])).IsSuccess);
        var approved = await Repository(db, Raiser).ApproveItem("StockRequisition", stock.Id, Raiser, []);
        Assert.True(approved.IsSuccess, approved.IsSuccess ? "" : approved.Error.ToString());
        Assert.True(stock.Approved);
        Assert.True(purchase.Approved);
    }

    [Fact]
    public async Task A_rejected_stock_requisition_is_final()
    {
        await using var db = Db();
        var request = new Requisition { Id = Guid.NewGuid(), Code = "SR1", RequisitionType = RequisitionType.Stock, ApprovalRejectedAt = DateTime.UtcNow };
        db.Add(request);
        await db.SaveChangesAsync();
        foreach (var type in new[] { "StockRequisition", "PurchaseRequisition", "TrialRequisition" })
            Assert.Equal("Approval.NotFound", (await Repository(db).Resubmit(type, request.Id, Raiser, null)).Error.Code);
    }

    /// <summary>The documents that moved onto the shared step, as submitted, and how their own state reads.</summary>
    private static (DOMAIN.Entities.Base.BaseEntity Document, Func<string> State) Make(string type, Guid id)
    {
        switch (type)
        {
            case nameof(StaffRequisition):
                var staff = new StaffRequisition { Id = id, DepartmentId = Guid.NewGuid(), DesignationId = Guid.NewGuid(), Approvals = Stages<StaffRequisitionApproval>() };
                return (staff, () => $"{staff.Approved} {staff.StaffRequisitionStatus}");
            case nameof(ProductionOrder):
                var order = new ProductionOrder { Id = id, Code = "P1", CustomerId = Guid.NewGuid(), Approvals = Stages<ProductionOrderApprovals>() };
                return (order, () => $"{order.Approved} {order.ApprovalRejectedAt.HasValue}");
            case nameof(AllocateProductionOrder):
                var allocation = new AllocateProductionOrder { Id = id, ProductionOrderId = Guid.NewGuid(), Approvals = Stages<AllocateProductionOrderApprovals>() };
                return (allocation, () => $"{allocation.Approved} {allocation.ApprovalRejectedAt.HasValue}");
            case nameof(RndProject):
                var project = new RndProject { Id = id, Code = "R1", RequestedById = Raiser, Approvals = Stages<RndProjectApprovals>() };
                return (project, () => $"{project.Approved} {project.Status} {project.ApprovalRejectedAt.HasValue}");
            default:
                var formulation = new RndFormulation { Id = id, Status = RndFormulationStatus.InReview, Approvals = Stages<RndFormulationApprovals>() };
                return (formulation, () => $"{formulation.Approved} {formulation.Status}");
        }
    }

    private static List<T> Stages<T>() where T : ResponsibleApprovalStage, new()
    {
        T Row(int order, Guid user, DateTime? active)
        {
            var row = new T { Order = order, Required = true, UserId = user, ActivatedAt = active };
            typeof(T).GetProperty("Id")!.SetValue(row, Guid.NewGuid());
            typeof(T).GetProperty("ApprovalId")!.SetValue(row, Guid.NewGuid());
            return row;
        }
        return [Row(1, Optional, DateTime.UtcNow), Row(2, Approver, null)];
    }

    [Theory]
    [InlineData(nameof(StaffRequisition), "False Pending", "True Approved", "False Rejected")]
    [InlineData(nameof(ProductionOrder), "False False", "True False", "False True")]
    [InlineData(nameof(AllocateProductionOrder), "False False", "True False", "False True")]
    [InlineData(nameof(RndProject), "False Intake False", "True InDevelopment False", "False Intake True")]
    [InlineData(nameof(RndFormulation), "False InReview", "True Approved", "False Draft")]
    public async Task A_moved_document_keeps_its_own_effects(string type, string waiting, string approved, string rejected)
    {
        foreach (var approve in new[] { true, false })
        {
            await using var db = Db();
            var id = Guid.NewGuid();
            var (document, state) = Make(type, id);
            await Save(db, document, Raiser);
            Assert.Equal("Approval.OwnWork", (await Repository(db, Raiser).ApproveItem(type, id, Optional, [])).Error.Code);
            var first = await Repository(db).ApproveItem(type, id, Optional, []);
            Assert.True(first.IsSuccess, first.IsSuccess ? "" : first.Error.ToString());
            Assert.Equal(waiting, state());
            var last = approve ? await Repository(db).ApproveItem(type, id, Approver, []) : await Repository(db).RejectItem(type, id, Approver, [], "No");
            Assert.True(last.IsSuccess, last.IsSuccess ? "" : last.Error.ToString());
            Assert.Equal(approve ? approved : rejected, state());
            Assert.Equal(approve ? 0 : 1, await db.Set<AlertDispatchRequest>().CountAsync());
        }
    }
}
