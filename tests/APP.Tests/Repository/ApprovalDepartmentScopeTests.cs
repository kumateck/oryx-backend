using System.Security.Claims;
using API.Authorization;
using APP.Repository;
using APP.Services.Approvals;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.FullProcedures;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.StockAdjustments;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Checks department, division and current role boundaries for pending work.</summary>
public class ApprovalDepartmentScopeTests
{
    private readonly Department beta = new() { Id = Guid.NewGuid(), Name = "Beta", Type = DepartmentType.Production, Division = Division.BetaLactam };
    private readonly Department syrup = new() { Id = Guid.NewGuid(), Name = "Syrup", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
    private readonly Department tablet = new() { Id = Guid.NewGuid(), Name = "Tablet", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
    private readonly Department sales = new() { Id = Guid.NewGuid(), Name = "Sales", Type = DepartmentType.NonProduction };
    private readonly Role manager = new() { Id = Guid.NewGuid(), Name = "General Manager Production", Type = DepartmentType.Production };
    private readonly Role procurement = new() { Id = Guid.NewGuid(), Name = "Procurement Manager", Type = DepartmentType.NonProduction };

    [Fact]
    public async Task Existing_role_work_follows_membership_on_the_next_request_with_the_same_sign_in()
    {
        await using var db = Context();
        var reviewer = User(beta);
        var colleague = User(beta);
        var author = User(beta);
        var otherAuthor = User(syrup);
        var shared = Order(author, role: manager.Id);
        var personal = Order(author, user: colleague.Id);
        var outside = Order(otherAuthor, role: manager.Id);
        var previous = Order(author, role: procurement.Id);
        db.AddRange(beta, syrup, manager, procurement, reviewer, colleague, author, otherAuthor,
            shared, personal, outside, previous);
        db.UserRoles.AddRange(new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = procurement.Id },
            new IdentityUserRole<Guid> { UserId = colleague.Id, RoleId = manager.Id });
        await Save(db, (shared, author), (personal, author), (outside, otherAuthor), (previous, author));

        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, reviewer.Id.ToString()),
            new Claim(ClaimTypes.Role, procurement.Name!)
        ], "Bearer"));
        await using var services = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
        var repository = Repository(db);
        var queue = new ApprovalDelegationService(db);

        async Task<Guid[]> Waiting()
        {
            var http = new DefaultHttpContext { RequestServices = services };
            var validation = new TokenValidatedContext(http,
                new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions())
                { Principal = principal };
            await ActiveAccount.Require(validation);
            Assert.Null(validation.Result?.Failure);
            Assert.Equal(reviewer.Id.ToString(), http.Items["Sub"]);
            Assert.Equal(beta.Id.ToString(), http.Items["Department"]);
            var roles = Assert.IsType<List<Guid>>(http.Items["Roles"]);
            var rows = await queue.Pending(repository, reviewer.Id, roles, nameof(BillingSheet), DateTime.UtcNow);
            var counts = await queue.Statistics(repository, reviewer.Id, roles, DateTime.UtcNow);
            Assert.Equal(rows.Count, counts.GetValueOrDefault(nameof(BillingSheet)));
            return rows.Select(row => row.Entity.Id).ToArray();
        }

        Assert.Equal(previous.Id, Assert.Single(await Waiting()));
        db.UserRoles.Remove(await db.UserRoles.SingleAsync(link => link.UserId == reviewer.Id));
        var membership = new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = manager.Id };
        db.UserRoles.Add(membership);
        await db.SaveChangesAsync();
        Assert.Equal(shared.Id, Assert.Single(await Waiting()));
        Assert.True(await db.UserRoles.AnyAsync(link => link.UserId == colleague.Id && link.RoleId == manager.Id));

        db.UserRoles.Remove(membership);
        await db.SaveChangesAsync();
        Assert.Empty(await Waiting());
    }

    [Fact]
    public async Task Pending_work_follows_the_current_role_across_departments_and_divisions_and_revokes_old_decisions()
    {
        await using var db = Context();
        var reviewer = User(beta);
        var author = User(tablet);
        var product = Product(Division.NonBetaLactam, tablet);
        var sheet = Order(author, role: procurement.Id);
        var localAuthor = User(beta);
        var local = Order(localAuthor, role: procurement.Id);
        var personal = Order(author, user: reviewer.Id);
        var future = Order(author, role: procurement.Id);
        future.Approvals.Single().ActivatedAt = null;
        var note = Note(product);
        note.Approvals.Single().RoleId = procurement.Id;
        var order = CustomerOrder(product);
        order.Approvals.Single().RoleId = procurement.Id;
        var count = FinishedGoodsCount(reviewer, author, note);
        count.Approvals.Single().UserId = null;
        count.Approvals.Single().RoleId = procurement.Id;
        db.AddRange(beta, tablet, manager, procurement, reviewer, author, localAuthor, product, sheet, local, personal, future, note, order, count);
        await Save(db, (sheet, author), (local, localAuthor), (personal, author), (future, author),
            (note, author), (order, author), (count, author));
        var repo = Repository(db);
        async Task<HashSet<Guid>> Seen() =>
            (await repo.GetPendingApprovalKeys(reviewer.Id, [procurement.Id])).Select(x => x.Id).ToHashSet();

        Assert.Empty(await Seen());
        var link = new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = procurement.Id };
        db.UserRoles.Add(link);
        await db.SaveChangesAsync();
        Assert.Equal(new HashSet<Guid> { sheet.Id, local.Id, note.Id, order.Id, count.Id }, await Seen());
        Assert.Equal(2, (await repo.GetStatisticsOfEntitiesRequiringApproval(reviewer.Id, [procurement.Id]))[nameof(BillingSheet)]);
        Assert.Equal(2, (await repo.GetEntitiesRequiringApproval(reviewer.Id, [procurement.Id], nameof(BillingSheet))).Count);

        db.UserRoles.Remove(link);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = manager.Id });
        await db.SaveChangesAsync();
        Assert.Empty(await Seen());
        foreach (var decision in new[] { ApprovalStatus.Approved, ApprovalStatus.Rejected })
        {
            var result = await ApprovalDecision.Make(db, nameof(BillingSheet), sheet.Id, reviewer.Id, [procurement.Id], "Reviewed", decision);
            Assert.Equal("Approval.Unauthorized", result.Error.Code);
        }
        Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
    }

    [Fact]
    public async Task An_optional_shared_assignment_cannot_sign_a_personal_stage_outside_the_department()
    {
        await using var db = Context();
        var reviewer = User(beta);
        var author = User(syrup);
        var sheet = Order(author, user: reviewer.Id);
        sheet.Approvals.Single().Required = true;
        sheet.Approvals.Add(new BillingSheetApproval
        {
            Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), RoleId = procurement.Id, Order = 2, ActivatedAt = DateTime.UtcNow
        });
        db.AddRange(beta, syrup, procurement, reviewer, author, sheet,
            new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = procurement.Id });
        await Save(db, (sheet, author));

        var result = await ApprovalDecision.Make(db, nameof(BillingSheet), sheet.Id, reviewer.Id,
            [procurement.Id], "Checked", ApprovalStatus.Approved);
        Assert.True(result.IsSuccess, result.Error.Description);
        var stages = (await db.BillingSheets.Include(x => x.Approvals).SingleAsync()).Approvals;
        Assert.Equal(ApprovalStatus.Approved, stages.Single(stage => stage.RoleId == procurement.Id).Status);
        Assert.Equal(ApprovalStatus.Pending, stages.Single(stage => stage.UserId == reviewer.Id).Status);
        Assert.Empty(await Repository(db).GetPendingApprovalKeys(reviewer.Id, [procurement.Id]));
    }

    [Fact]
    public async Task Template_publication_across_departments_requires_the_actual_publishers_role()
    {
        await using var db = Context();
        var reviewer = User(beta);
        var author = User(syrup);
        var area = new TemplateArea { Id = Guid.NewGuid(), OwnerRoleId = manager.Id, Name = "Quality" };
        var revision = new TemplateQuestionRevision
        {
            Id = Guid.NewGuid(), Status = TemplateQuestionRevisionStatus.InReview, ReviewedById = author.Id,
            TemplateQuestion = new TemplateQuestion { Id = Guid.NewGuid(), TemplateArea = area }
        };
        var link = new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = procurement.Id };
        db.AddRange(beta, syrup, reviewer, author, procurement, manager, area, revision, link,
            new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = manager.Id });
        await Save(db, (revision, author));
        async Task<IReadOnlyList<PendingRevisionApprovalDto>> Waiting() => await PendingRevisionApprovals.GetAsync(
            db, reviewer.Id, [manager.Id, procurement.Id], new(false, false, false, true, false, false, false),
            default, "TemplateQuestionRevision");
        Assert.Empty(await Waiting());
        db.Add(new TemplateAreaRoleGrant { Id = Guid.NewGuid(), TemplateAreaId = area.Id,
            RoleId = procurement.Id, AccessLevel = TemplateAreaAccessLevel.Publisher });
        await db.SaveChangesAsync();
        Assert.Equal(revision.Id, Assert.Single(await Waiting()).RevisionId);
        db.Remove(link);
        await db.SaveChangesAsync();
        Assert.Empty(await Waiting());
    }

    [Fact]
    public async Task Certificate_assigned_to_a_nonproduction_role_reaches_its_members_in_production()
    {
        await using var db = Context();
        var quality = new Department { Id = Guid.NewGuid(), Name = "Quality control", Type = DepartmentType.NonProduction };
        var signer = new Role { Id = Guid.NewGuid(), Name = "Certificate signers", Type = DepartmentType.NonProduction };
        var reviewer = User(syrup);
        var colleague = User(quality);
        var analyst = User(quality);
        db.AddRange(quality, syrup, signer, manager, reviewer, colleague, analyst);
        db.UserRoles.AddRange(new IdentityUserRole<Guid> { UserId = colleague.Id, RoleId = signer.Id },
            new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = manager.Id });

        var form = new Form { Id = Guid.NewGuid(), Name = "Test result" };
        Response Certificate(Guid? role, Guid? person = null) => new()
        {
            Id = Guid.NewGuid(), Form = form, FormId = form.Id,
            Approvals = [new ResponseApproval {
                Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), RoleId = role, UserId = person,
                Order = 1, Required = true, ActivatedAt = DateTime.UtcNow
            }]
        };

        var shared = Certificate(signer.Id);
        var personal = Certificate(null, reviewer.Id);
        var production = Certificate(manager.Id);
        var own = Certificate(signer.Id);
        var held = Certificate(signer.Id);
        held.Approvals[0].ActivatedAt = null;
        var returned = Certificate(signer.Id);
        returned.CoaReturnKind = CertificateReturnKind.Review;
        var stale = Certificate(signer.Id);
        stale.Approvals.Add(new ResponseApproval {
            Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), ApprovalRound = 2,
            UserId = reviewer.Id, ActivatedAt = DateTime.UtcNow
        });
        db.AddRange(shared, personal, production, own, held, returned, stale);
        await Save(db, (shared, analyst), (personal, analyst), (production, analyst),
            (own, reviewer), (held, analyst), (returned, analyst), (stale, analyst));

        var repository = Repository(db);
        List<Guid> roles = [manager.Id, signer.Id];
        async Task<List<ApprovalEntity>> Queue() =>
            await repository.GetEntitiesRequiringApproval(reviewer.Id, roles, nameof(Response));

        // Every one of these follows the role, so nothing shows until the reviewer is a current member, not even their own.
        Assert.Empty(await Queue());
        var membership = new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = signer.Id };
        db.UserRoles.Add(membership);
        await db.SaveChangesAsync();

        Assert.Equal(new[] { shared.Id, own.Id }.Order(), (await Queue()).Select(item => item.Id).Order());
        Assert.Equal(2, (await repository.GetStatisticsOfEntitiesRequiringApproval(reviewer.Id, roles))[nameof(Response)]);
        Assert.Empty(await repository.GetEntitiesRequiringApproval(colleague.Id, [signer.Id], nameof(Response), viewerId: reviewer.Id));

        db.UserRoles.Remove(membership);
        await db.SaveChangesAsync();
        Assert.Empty(await Queue());
    }

    [Fact]
    public async Task Production_roles_and_unverified_role_ids_do_not_cross_departments()
    {
        await using var db = Context();
        var reviewer = User(beta);
        var betaAuthor = User(beta);
        var syrupAuthor = User(syrup);
        var salesAuthor = User(sales);
        var noDepartment = User(null);
        db.AddRange(beta, syrup, sales, manager, procurement, reviewer, betaAuthor, syrupAuthor, salesAuthor, noDepartment);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = reviewer.Id, RoleId = manager.Id });
        var own = Order(betaAuthor, role: manager.Id);
        var otherDepartment = Order(syrupAuthor, role: manager.Id);
        var namedInOther = Order(syrupAuthor, user: reviewer.Id);
        var openRoleInOther = Order(syrupAuthor, role: procurement.Id);
        var fromSales = Order(salesAuthor, role: manager.Id);
        var unowned = Order(noDepartment, role: manager.Id);
        db.BillingSheets.AddRange(own, otherDepartment, namedInOther, openRoleInOther, fromSales, unowned);
        await Save(db, (own, betaAuthor), (otherDepartment, syrupAuthor), (namedInOther, syrupAuthor),
            (openRoleInOther, syrupAuthor), (fromSales, salesAuthor), (unowned, noDepartment));

        var keys = await Repository(db).GetPendingApprovalKeys(reviewer.Id, [manager.Id, procurement.Id]);

        var ids = keys.Select(key => key.Id).ToHashSet();
        Assert.Contains(own.Id, ids);
        Assert.DoesNotContain(namedInOther.Id, ids);
        Assert.DoesNotContain(openRoleInOther.Id, ids);
        Assert.DoesNotContain(fromSales.Id, ids);
        Assert.DoesNotContain(unowned.Id, ids);
        Assert.DoesNotContain(otherDepartment.Id, ids);
        Assert.Equal(1, (await Repository(db).GetStatisticsOfEntitiesRequiringApproval(reviewer.Id, [manager.Id, procurement.Id]))[nameof(BillingSheet)]);
    }

    [Fact]
    public async Task Holders_outside_production_departments_are_unaffected()
    {
        await using var db = Context();
        var head = User(sales);
        var syrupAuthor = User(syrup);
        db.AddRange(syrup, sales, manager, head, syrupAuthor);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = head.Id, RoleId = manager.Id });
        var order = Order(syrupAuthor, role: manager.Id);
        db.BillingSheets.Add(order);
        await Save(db, (order, syrupAuthor));

        var keys = await Repository(db).GetPendingApprovalKeys(head.Id, [manager.Id]);

        Assert.Contains(keys, key => key.Id == order.Id);
    }


    [Fact]
    public async Task A_delegation_cannot_bypass_the_viewers_department()
    {
        await using var db = Context();
        var viewer = User(beta);
        var delegateFromSales = User(sales);
        var delegateFromSyrup = User(syrup);
        var ownAuthor = User(beta);
        var foreignAuthor = User(syrup);
        db.AddRange(beta, syrup, sales, viewer, delegateFromSales, delegateFromSyrup, ownAuthor, foreignAuthor);
        var own = Order(ownAuthor, user: delegateFromSales.Id);
        var foreign = Order(foreignAuthor, user: delegateFromSales.Id);
        var otherDelegate = Order(foreignAuthor, user: delegateFromSyrup.Id);
        db.AddRange(own, foreign, otherDelegate);
        await Save(db, (own, ownAuthor), (foreign, foreignAuthor), (otherDelegate, foreignAuthor));

        var repo = Repository(db);
        var keys = await repo.GetPendingApprovalKeys(delegateFromSales.Id, [], viewerId: viewer.Id);
        Assert.Equal(own.Id, Assert.Single(keys).Id);
        Assert.Empty(await repo.GetPendingApprovalKeys(delegateFromSyrup.Id, [], viewerId: viewer.Id));
    }

    [Fact]
    public async Task Stock_adjustments_follow_the_warehouse_instead_of_the_author()
    {
        await using var db = Context();
        var reviewer = User(beta);
        var betaAuthor = User(beta);
        var syrupAuthor = User(syrup);
        var localStock = Adjustment(reviewer, beta, syrupAuthor);
        var foreignStock = Adjustment(reviewer, syrup, betaAuthor);
        db.AddRange(reviewer, betaAuthor, syrupAuthor, localStock, foreignStock);
        await db.SaveChangesAsync();
        localStock.CreatedById = syrupAuthor.Id;
        foreignStock.CreatedById = betaAuthor.Id;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repo = Repository(db);
        var keys = await repo.GetPendingApprovalKeys(reviewer.Id, []);
        Assert.Equal(localStock.Id, Assert.Single(keys).Id);
        var records = await repo.GetEntitiesRequiringApproval(reviewer.Id, [], nameof(StockAdjustment));
        Assert.Equal(localStock.Id, Assert.Single(records).Id);
    }

    private static StockAdjustment Adjustment(User reviewer, Department owner, User author) => new()
    {
        Id = Guid.NewGuid(), AdjustmentNumber = "COUNT", TargetType = StockAdjustmentTarget.Material, CreatedBy = author,
        Lines = [new()
        {
            ReasonCode = "Count", ShelfMaterialBatch = new ShelfMaterialBatch
            {
                WarehouseLocationShelf = new WarehouseLocationShelf
                {
                    WarehouseLocationRack = new WarehouseLocationRack
                    {
                        WarehouseLocation = new WarehouseLocation { Warehouse = new Warehouse { Department = owner } },
                    },
                },
            },
        }],
        Approvals = [new() { UserId = reviewer.Id, ActivatedAt = DateTime.UtcNow }],
    };

    [Fact]
    public void PostgreSql_translates_every_scoped_queue()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=sql_translation_only;Username=unused").Options, new Actor());
        var user = Guid.NewGuid();
        var scope = new ApprovalDepartmentScope(Guid.NewGuid()) { Division = Division.BetaLactam };
        var role = Guid.NewGuid();
        var queries = new PendingApprovalQueries(db, user, [role], scope, sharedRoleIds: [role]).Keys().ToList();
        Assert.Equal(28, queries.Count);
        foreach (var query in queries) Assert.Contains("EXISTS", query.ToQueryString());
        foreach (var query in FinishedGoodsDivision.Queries(db, Division.NonBetaLactam)) Assert.Contains("EXISTS", query.ToQueryString());
    }

    /// <summary>Saving stamps the signed-in user as author, so the real authors are set afterwards.</summary>
    private static async Task Save(ApplicationDbContext db, params (DOMAIN.Entities.Base.BaseEntity order, User author)[] authors)
    {
        await db.SaveChangesAsync();
        foreach (var (order, author) in authors) order.CreatedById = author.Id;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static User User(Department department) => new()
    {
        Id = Guid.NewGuid(), UserName = Guid.NewGuid().ToString(), DepartmentId = department?.Id, Department = department,
    };

    /// <summary>A billing sheet belongs to its author's department.</summary>
    private static BillingSheet Order(User author, Guid? role = null, Guid? user = null) => new()
    {
        Id = Guid.NewGuid(), Code = "SCOPE", InvoiceId = Guid.NewGuid(), CreatedById = author.Id,
        Approvals = [new BillingSheetApproval {
            Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), RoleId = role, UserId = user,
            ActivatedAt = DateTime.UtcNow, Status = ApprovalStatus.Pending,
        }],
    };

    [Fact]
    public async Task Finished_goods_follow_the_division_instead_of_the_department()
    {
        await using var db = Context();
        var syrupReviewer = User(syrup);
        var betaReviewer = User(beta);
        var salesReviewer = User(sales);
        var author = User(sales);
        var betaProduct = Product(Division.BetaLactam, beta);
        var tabletProduct = Product(Division.NonBetaLactam, tablet);
        db.AddRange(beta, syrup, tablet, sales, manager, syrupReviewer, betaReviewer, salesReviewer, author, betaProduct, tabletProduct);
        foreach (var person in new[] { syrupReviewer, betaReviewer, salesReviewer })
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = person.Id, RoleId = manager.Id });
        var tabletNote = Note(tabletProduct);
        var betaNote = Note(betaProduct);
        var mixedOrder = CustomerOrder(betaProduct, tabletProduct);
        var betaOrder = CustomerOrder(betaProduct);
        db.AddRange(tabletNote, betaNote, mixedOrder, betaOrder);
        await Save(db, (tabletNote, author), (betaNote, author), (mixedOrder, author), (betaOrder, author));
        var repo = Repository(db);

        async Task<HashSet<Guid>> Seen(User reviewer) =>
            (await repo.GetPendingApprovalKeys(reviewer.Id, [manager.Id])).Select(key => key.Id).ToHashSet();

        // Non-Beta: a syrup approver handles the tablet department's finished goods.
        Assert.Equal(new HashSet<Guid> { tabletNote.Id, mixedOrder.Id }, await Seen(syrupReviewer));
        // Beta sees only Beta; an order with both divisions reaches both.
        Assert.Equal(new HashSet<Guid> { betaNote.Id, mixedOrder.Id, betaOrder.Id }, await Seen(betaReviewer));
        // Outside production, an approver sees every division.
        Assert.Equal(new HashSet<Guid> { tabletNote.Id, betaNote.Id, mixedOrder.Id, betaOrder.Id }, await Seen(salesReviewer));
        var records = await repo.GetEntitiesRequiringApproval(syrupReviewer.Id, [manager.Id], nameof(FinishedGoodsTransferNote));
        Assert.Equal(tabletNote.Id, Assert.Single(records).Id);
    }

    [Fact]
    public async Task A_delegation_reaches_finished_goods_only_inside_one_division()
    {
        await using var db = Context();
        var syrupViewer = User(syrup);
        var tabletDelegate = User(tablet);
        var betaViewer = User(beta);
        var author = User(sales);
        var product = Product(Division.NonBetaLactam, tablet);
        db.AddRange(beta, syrup, tablet, sales, syrupViewer, tabletDelegate, betaViewer, author, product);
        var note = Note(product, user: tabletDelegate.Id);
        var sheet = Order(User(tablet), user: tabletDelegate.Id);
        db.AddRange(note, sheet);
        await Save(db, (note, author));
        var repo = Repository(db);

        var keys = await repo.GetPendingApprovalKeys(tabletDelegate.Id, [], viewerId: syrupViewer.Id);
        Assert.Equal(note.Id, Assert.Single(keys).Id);
        Assert.Empty(await repo.GetPendingApprovalKeys(tabletDelegate.Id, [], viewerId: betaViewer.Id));
    }

    [Fact]
    public async Task Finished_goods_stock_adjustments_follow_the_division_of_every_counted_note()
    {
        await using var db = Context();
        var reviewer = User(syrup);
        var author = User(tablet);
        var tabletProduct = Product(Division.NonBetaLactam, tablet);
        var betaProduct = Product(Division.BetaLactam, beta);
        db.AddRange(beta, syrup, tablet, reviewer, author, tabletProduct, betaProduct);
        var local = FinishedGoodsCount(reviewer, author, Note(tabletProduct));
        var mixed = FinishedGoodsCount(reviewer, author, Note(tabletProduct), Note(betaProduct));
        db.AddRange(local, mixed);
        await db.SaveChangesAsync();
        local.CreatedById = mixed.CreatedById = author.Id;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var keys = await Repository(db).GetPendingApprovalKeys(reviewer.Id, []);
        Assert.Equal(local.Id, Assert.Single(keys, key => key.ModelType == nameof(StockAdjustment)).Id);
    }

    private static Product Product(Division division, Department department) => new()
    {
        Id = Guid.NewGuid(), Name = division.ToString(), Code = Guid.NewGuid().ToString(), Division = division, DepartmentId = department.Id,
    };

    private FinishedGoodsTransferNote Note(Product product, Guid? user = null) => new()
    {
        Id = Guid.NewGuid(), TransferNoteNumber = "FGTN",
        BatchManufacturingRecord = new BatchManufacturingRecord
        {
            Id = Guid.NewGuid(), BatchNumber = "B1",
            ProductionScheduleProduct = new ProductionScheduleProduct
            {
                Id = Guid.NewGuid(), ProductId = product.Id,
                ProductionSchedule = new ProductionSchedule { Id = Guid.NewGuid(), Code = "PS" },
            },
        },
        Approvals = [new FinishedGoodsTransferNoteApproval {
            Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), RoleId = user is null ? manager.Id : null, UserId = user,
            ActivatedAt = DateTime.UtcNow, Status = ApprovalStatus.Pending,
        }],
    };

    private ProductionOrder CustomerOrder(params Product[] products) => new()
    {
        Id = Guid.NewGuid(), Code = "ORDER", CustomerId = Guid.NewGuid(),
        Products = products.Select(product => new ProductionOrderProducts { ProductId = product.Id, TotalOrderQuantity = 1 }).ToList(),
        Approvals = [new ProductionOrderApprovals {
            Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), RoleId = manager.Id,
            ActivatedAt = DateTime.UtcNow, Status = ApprovalStatus.Pending,
        }],
    };

    private static StockAdjustment FinishedGoodsCount(User reviewer, User author, params FinishedGoodsTransferNote[] notes) => new()
    {
        Id = Guid.NewGuid(), AdjustmentNumber = "FG-COUNT", TargetType = StockAdjustmentTarget.Product, CreatedBy = author,
        DepartmentId = author.DepartmentId,
        Lines = notes.Select(note => new StockAdjustmentLine { ReasonCode = "Count", FinishedGoodsTransferNote = note }).ToList(),
        Approvals = [new() { UserId = reviewer.Id, ActivatedAt = DateTime.UtcNow }],
    };

    private static ApplicationDbContext Context() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());

    private static ApprovalRepository Repository(ApplicationDbContext db) => new(
        db, new MapperConfiguration(config =>
        {
            config.CreateMap<Department, DepartmentDto>();
            config.CreateMap<Department, DepartmentListDto>();
            config.CreateMap<User, UserDto>();
        }).CreateMapper(), null!, null!,
        NullLogger<ApprovalRepository>.Instance, null!, null!);

    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }
}
