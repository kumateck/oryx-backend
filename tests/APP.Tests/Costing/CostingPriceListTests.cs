using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Services.Costing;
using APP.Services.Reviews;
using APP.Tests.ApprovedVendorLists;
using APP.Tests.Repository;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using Xunit;

namespace APP.Tests.Costing;

public class CostingPriceListTests
{
    private readonly AvlActor actor = new();
    private readonly ApplicationDbContext db;
    private int claim;
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    public CostingPriceListTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);
    private ApprovalRepository Approvals() => new(db, null!, null!, null!, NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher());
    private CostingPriceListService Lists() => new(db, Approvals());
    private DocumentReviewService Reviews() => new(db, Approvals(), null!);
    private async Task<Guid> Person(params string[] keys)
    {
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Price", LastName = "Officer" });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys) {
            var cid = ++claim;
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = cid, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = cid, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync(); actor.Current = id; return id;
    }
    private async Task<(Product Product, ProductPacking A, ProductPacking B, Guid Currency)> Masters()
    {
        var product = new Product { Id = Guid.NewGuid(), Code = "PR001", Name = "Suspension", Division = (Division)0 };
        var a = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "100 ml bottle" };
        var b = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "24 x 100 ml carton" };
        var currency = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GHS", IsBaseCurrency = true };
        db.Products.Add(product); db.ProductPackings.AddRange(a,b); db.Currencies.Add(currency);
        await db.SaveChangesAsync(); return (product,a,b,currency.Id);
    }
    private static PrepareCostingPriceListRequest Header(int revision = 0, Guid? previous = null) => new() {
        Division = null, DocumentNumber = "FIN/PL/001", RevisionNumber = revision,
        PreviousRevisionId = previous, EffectiveFrom = Today.AddDays(revision), RevisionReason = "Updated pack prices" };
    private async Task<Guid> Draft(Guid user) => (await Lists().Prepare(Header(), user, false)).Value;

    [Fact]
    public void Endpoints_name_specific_registered_keys()
    {
        var expected = new Dictionary<string,string> {
            ["GetPriceListProducts"] = PermissionKeys.CanViewCostingPriceList, ["GetPriceLists"] = PermissionKeys.CanViewCostingPriceList,
            ["GetPriceList"] = PermissionKeys.CanViewCostingPriceList, ["GetPriceListLines"] = PermissionKeys.CanViewCostingPriceList,
            ["GetPriceListPrint"] = PermissionKeys.CanPrintCostingPriceList, ["PreparePriceList"] = PermissionKeys.CanCreateCostingPriceList,
            ["RevisePriceList"] = PermissionKeys.CanReviseCostingPriceList, ["UpdatePriceList"] = PermissionKeys.CanEditCostingPriceList,
            ["SavePriceListLine"] = PermissionKeys.CanEditCostingPriceList, ["SubmitPriceList"] = PermissionKeys.CanSubmitCostingPriceList,
            ["ReturnPriceListFromApproval"] = PermissionKeys.CanReturnCostingPriceListApproval,
            ["DeletePriceList"] = PermissionKeys.CanDeleteCostingPriceList, ["CorrectPriceList"] = PermissionKeys.CanCorrectCostingPriceList };
        foreach (var (name,key) in expected) {
            var method = typeof(CostingPriceListController).GetMethod(name)!;
            Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
            Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        }
        var catalog = PermissionUtils.GeneratePermissions().Select(item => item.Key).ToList();
        foreach (var key in typeof(PermissionKeys).GetFields().Where(field => field.Name.EndsWith("CostingPriceList")).Select(field => (string)field.GetRawConstantValue()!))
            Assert.Single(catalog, key);
        Assert.Single(catalog, PermissionKeys.CanReturnCostingPriceListApproval);
    }

    [Fact]
    public async Task An_approver_returns_a_revision_for_correction_and_it_is_checked_and_approved_again()
    {
        const string type = CostingPriceListService.ModelType;
        var f = await Masters();
        var author = await Person(PermissionKeys.CanCreateCostingPriceList, PermissionKeys.CanEditCostingPriceList, PermissionKeys.CanSubmitCostingPriceList);
        var checker = await Person(PermissionKeys.CanReviewCostingPriceList, PermissionKeys.CanReturnCostingPriceList);
        var first = await Person(PermissionKeys.CanApproveCostingPriceList);
        var second = await Person(PermissionKeys.CanApproveCostingPriceList, PermissionKeys.CanReturnCostingPriceListApproval);
        var unassigned = await Person(PermissionKeys.CanReturnCostingPriceListApproval);
        db.Approvals.Add(new Approval { Id = Guid.NewGuid(), ItemType = type, ApprovalStages = [
            new ApprovalStage { Id = Guid.NewGuid(), UserId = first, Order = 1, Required = true },
            new ApprovalStage { Id = Guid.NewGuid(), UserId = second, Order = 2, Required = true }] });
        await db.SaveChangesAsync();
        actor.Current = author;
        var id = await Draft(author);
        SaveCostingPriceListLineRequest Line(int version, decimal price) => new()
            { Version = version, ProductId = f.Product.Id, ProductPackingId = f.A.Id, Price = price, CurrencyId = f.Currency };
        Assert.True((await Lists().SaveLine(id, Line(1, 12m), author)).IsSuccess);
        Assert.True((await Lists().Submit(id, new() { Version = 2 }, author)).IsSuccess);
        async Task<Error> Return(Guid user, string comments = "Price the carton in dollars", int? version = null)
        {
            actor.Current = user;
            var result = await Lists().ReturnFromApproval(id, new() { Version = version ?? (await Lists().Get(id)).Value.Version, Comments = comments }, user);
            return result.IsFailure ? result.Errors[0] : null;
        }

        // Before the check it is the checker who returns it.
        Assert.Equal(ErrorType.Conflict, (await Return(second)).Type);
        actor.Current = checker;
        Assert.True((await Reviews().Confirm(type, id, new(), checker)).IsSuccess);

        // Only the approver whose turn it is, with the permission.
        Assert.Equal("Approval.Unauthorized", (await Return(second)).Code);
        Assert.Equal("Approval.Unauthorized", (await Return(unassigned)).Code);
        Assert.Equal("CostingPriceList.Permission", (await Return(first)).Code);
        actor.Current = first;
        Assert.True((await Approvals().ApproveItem(type, id, first, [], "OK", null)).IsSuccess);
        Assert.True((await Lists().Get(id, second)).Value.CanReturnFromApproval);
        Assert.False((await Lists().Get(id, unassigned)).Value.CanReturnFromApproval);
        Assert.False((await Lists().Get(id, first)).Value.CanReturnFromApproval);
        Assert.Equal(ErrorType.Validation, (await Return(second, "  ")).Type);
        Assert.Equal("CostingPriceList.Stale", (await Return(second, version: 1)).Code);
        Assert.Null(await Return(second));

        db.ChangeTracker.Clear();
        var returned = (await Lists().Get(id, second)).Value;
        Assert.Equal("Returned for correction", returned.Stage);
        Assert.False(returned.CanReturnFromApproval);
        Assert.Null(returned.CheckedBy);
        Assert.Empty(await db.CostingPriceListApprovals.ToListAsync());
        Assert.Equal(12m, (await Lists().Lines(id, 1, 30, null)).Value.Data.Single(line => line.ProductPackingId == f.A.Id).Price);
        Assert.Equal(ErrorType.Conflict, (await Return(second)).Type);
        actor.Current = second;
        Assert.Equal("CostingPriceList.Review", (await Approvals().ApproveItem(type, id, second, [], "OK", null)).Errors[0].Code);

        // The preparer corrects it and sends it back; nobody's earlier signature carries over.
        actor.Current = author;
        Assert.True((await Lists().SaveLine(id, Line(returned.Version, 15m), author)).IsSuccess);
        Assert.True((await Reviews().Resubmit(type, id, new(), author)).IsSuccess);
        actor.Current = checker;
        Assert.True((await Reviews().Confirm(type, id, new(), checker)).IsSuccess);
        Assert.Equal("Awaiting approval", (await Lists().Get(id)).Value.Stage);
        actor.Current = second;
        Assert.True((await Approvals().ApproveItem(type, id, second, [], "OK", null)).IsFailure);
        foreach (var person in new[] { first, second })
        {
            actor.Current = person;
            Assert.True((await Approvals().ApproveItem(type, id, person, [], "OK", null)).IsSuccess);
        }
        db.ChangeTracker.Clear();
        Assert.Equal("Current", (await Lists().Get(id)).Value.Stage);
        Assert.Equal(15m, (await EffectiveCostingPrice.Resolve(db, f.Product.Id, f.A.Id, DateTime.UtcNow)).Price);
        Assert.Equal([DOMAIN.Entities.Reviews.DocumentReviewAction.Submitted, DOMAIN.Entities.Reviews.DocumentReviewAction.Confirmed,
            DOMAIN.Entities.Reviews.DocumentReviewAction.Returned, DOMAIN.Entities.Reviews.DocumentReviewAction.Edited,
            DOMAIN.Entities.Reviews.DocumentReviewAction.Resubmitted, DOMAIN.Entities.Reviews.DocumentReviewAction.Confirmed],
            await db.DocumentReviewEvents.OrderBy(item => item.At).Select(item => item.Action).ToListAsync());
    }

    [Fact]
    public async Task A_price_list_reaches_its_checker_and_approver_whatever_department_prepared_it()
    {
        const string type = CostingPriceListService.ModelType;
        var f = await Masters();
        var author = await Person(PermissionKeys.CanCreateCostingPriceList, PermissionKeys.CanEditCostingPriceList, PermissionKeys.CanSubmitCostingPriceList);
        var checker = await Person(PermissionKeys.CanViewCostingPriceList, PermissionKeys.CanReviewCostingPriceList);
        var approver = await Person(PermissionKeys.CanApproveCostingPriceList);
        var syrup = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "Syrup", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
        var beta = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "Beta", Type = DepartmentType.Production, Division = Division.BetaLactam };
        db.AddRange(syrup, beta);
        (await db.Users.SingleAsync(user => user.Id == author)).DepartmentId = syrup.Id;
        (await db.Users.SingleAsync(user => user.Id == checker)).DepartmentId = beta.Id;
        (await db.Users.SingleAsync(user => user.Id == approver)).DepartmentId = beta.Id;
        await SharedDensityTransferTests.Grant(db, author, PermissionKeys.CanApproveCostingPriceList);
        db.Approvals.Add(new Approval { Id = Guid.NewGuid(), ItemType = type, ApprovalStages = [
            new ApprovalStage { Id = Guid.NewGuid(), UserId = approver, Order = 1, Required = true },
            new ApprovalStage { Id = Guid.NewGuid(), UserId = author, Order = 2, Required = true }] });
        await db.SaveChangesAsync();
        actor.Current = author;
        var id = await Draft(author);
        await Lists().SaveLine(id, new() { Version = 1, ProductId = f.Product.Id, ProductPackingId = f.A.Id, Price = 12m, CurrencyId = f.Currency }, author);
        Assert.True((await Lists().Submit(id, new() { Version = 2 }, author)).IsSuccess);
        actor.Current = checker;
        var confirmed = await Reviews().Confirm(type, id, new(), checker);
        Assert.True(confirmed.IsSuccess, confirmed.IsSuccess ? "" : confirmed.Errors[0].ToString());

        actor.Current = approver;
        Assert.Equal(id, Assert.Single(await Approvals().GetEntitiesRequiringApproval(approver, [], type)).Id);
        Assert.True((await Approvals().ApproveItem(type, id, approver, [], "OK", null)).IsSuccess);
        // The preparer is named on the next stage, so it waits for them too and they may approve it.
        Assert.Equal(id, Assert.Single(await Approvals().GetEntitiesRequiringApproval(author, [], type)).Id);
        actor.Current = author;
        Assert.True((await Approvals().ApproveItem(type, id, author, [], "OK", null)).IsSuccess);
        Assert.Equal(CostingPriceListStatus.Approved, (await db.CostingPriceLists.AsNoTracking().SingleAsync(list => list.Id == id)).Status);
    }

    [Fact]
    public async Task A_delegate_returns_a_revision_for_the_approver_and_the_reason_says_so()
    {
        const string type = CostingPriceListService.ModelType;
        var f = await Masters();
        var author = await Person(PermissionKeys.CanCreateCostingPriceList, PermissionKeys.CanEditCostingPriceList, PermissionKeys.CanSubmitCostingPriceList);
        var checker = await Person(PermissionKeys.CanReviewCostingPriceList);
        var approver = await Person(PermissionKeys.CanApproveCostingPriceList);
        var deputy = await Person(PermissionKeys.CanReturnCostingPriceListApproval);
        db.Approvals.Add(new Approval { Id = Guid.NewGuid(), ItemType = type,
            ApprovalStages = [new ApprovalStage { Id = Guid.NewGuid(), UserId = approver, Order = 1, Required = true }] });
        db.ApprovalDelegations.Add(new ApprovalDelegation { Id = Guid.NewGuid(), DelegatorId = approver, DelegateId = deputy,
            StartsAt = DateTime.UtcNow.AddDays(-1), EndsAt = DateTime.UtcNow.AddDays(1) });
        await db.SaveChangesAsync();
        actor.Current = author;
        var id = await Draft(author);
        await Lists().SaveLine(id, new() { Version = 1, ProductId = f.Product.Id, ProductPackingId = f.A.Id, Price = 12m, CurrencyId = f.Currency }, author);
        Assert.True((await Lists().Submit(id, new() { Version = 2 }, author)).IsSuccess);
        actor.Current = checker;
        Assert.True((await Reviews().Confirm(type, id, new(), checker)).IsSuccess);
        actor.Current = deputy;
        Assert.True((await Lists().ReturnFromApproval(id, new() { Version = (await Lists().Get(id)).Value.Version, Comments = "Wrong currency" }, deputy)).IsSuccess);
        var review = await db.DocumentReviews.SingleAsync(item => item.ModelId == id);
        Assert.Equal(deputy, review.ReviewedById);
        Assert.Contains("on behalf of", review.Comments);
        Assert.EndsWith("Wrong currency", review.Comments);
    }

    [Fact]
    public async Task Draft_seeds_each_pack_separately_and_writes_require_fresh_specific_grants()
    {
        var f = await Masters(); var outsider = await Person(PermissionKeys.CanManageCosting);
        Assert.Equal(ErrorType.Forbidden, (await Lists().Prepare(Header(), outsider, false)).Errors[0].Type);
        var author = await Person(PermissionKeys.CanCreateCostingPriceList, PermissionKeys.CanEditCostingPriceList);
        var id = await Draft(author);
        var lines = (await Lists().Lines(id,1,30,null)).Value.Data.ToList();
        Assert.Equal(2, lines.Count); Assert.All(lines,line => Assert.Null(line.Price));
        var save = new SaveCostingPriceListLineRequest { Version = 1, ProductId = f.Product.Id, ProductPackingId = f.A.Id, Price = 12m, CurrencyId = f.Currency };
        Assert.Equal(ErrorType.Forbidden, (await Lists().SaveLine(id,save,outsider)).Errors[0].Type);
        Assert.True((await Lists().SaveLine(id,save,author)).IsSuccess);
        Assert.Equal(ErrorType.Conflict, (await Lists().SaveLine(id,save,author)).Errors[0].Type);
        var grant = await db.RoleClaims.SingleAsync(item => item.ClaimValue == PermissionKeys.CanEditCostingPriceList);
        db.RoleClaims.Remove(grant); await db.SaveChangesAsync(); save.Version=2;
        Assert.Equal(ErrorType.Forbidden,(await Lists().SaveLine(id,save,author)).Errors[0].Type);
        Assert.Null((await Lists().Lines(id,1,30,null)).Value.Data.Single(line => line.ProductPackingId == f.B.Id).Price);
        Assert.Equal(ErrorType.Conflict,(await Lists().Prepare(Header(1),author,false)).Errors[0].Type);
    }

    [Fact]
    public async Task Submission_requires_a_human_approval_workflow_and_review_before_decision()
    {
        var f = await Masters(); var author = await Person(PermissionKeys.CanCreateCostingPriceList,PermissionKeys.CanEditCostingPriceList,PermissionKeys.CanSubmitCostingPriceList);
        var id = await Draft(author);
        await Lists().SaveLine(id,new() { Version=1,ProductId=f.Product.Id,ProductPackingId=f.A.Id,Price=12m,CurrencyId=f.Currency },author);
        Assert.Equal("CostingPriceList.Workflow",(await Lists().Submit(id,new() { Version=2 },author)).Errors[0].Code);
        var manager = await Person(PermissionKeys.CanApproveCostingPriceList,PermissionKeys.CanRejectCostingPriceList);
        db.Approvals.Add(new Approval { Id=Guid.NewGuid(),ItemType="CostingPriceList",ApprovalStages=[new ApprovalStage { Id=Guid.NewGuid(),UserId=manager,Order=1,Required=true }] });
        await db.SaveChangesAsync(); actor.Current=author;
        Assert.Equal(ErrorType.Forbidden,(await Lists().Submit(id,new() { Version=2 },manager)).Errors[0].Type);
        Assert.True((await Lists().Submit(id,new() { Version=2 },author)).IsSuccess);
        Assert.Equal("CostingPriceList.Review",(await Approvals().ApproveItem("CostingPriceList",id,manager,[],"OK",null)).Errors[0].Code);
        var checker=await Person(PermissionKeys.CanReviewCostingPriceList,PermissionKeys.CanReturnCostingPriceList);
        Assert.True((await Reviews().Confirm("CostingPriceList",id,new(),checker)).IsSuccess);
        actor.Current=manager;
        Assert.True((await Approvals().ApproveItem("CostingPriceList",id,manager,[],"OK",null)).IsSuccess);
        db.ChangeTracker.Clear();
        var revision=(await Lists().Get(id)).Value; Assert.Equal("Current",revision.Stage);
        Assert.Equal("Price Officer",revision.CheckedBy.Name); Assert.Equal("Price Officer",revision.ApprovedBy.Name);
        // The list names the final approver of approved revisions only, as the detail signs it.
        Assert.Equal("Price Officer",revision.ApprovedByName);
        var page=await Lists().List(revision.Division,1,20,null);
        Assert.Equal("Price Officer",page.Data.Single(row=>row.Id==id).ApprovedByName);
        Assert.Equal("Price Officer",page.LatestApproved.ApprovedByName);
        Assert.All(page.Data.Where(row=>row.Status!=CostingPriceListStatus.Approved),row=>Assert.Null(row.ApprovedByName));
        Assert.Equal(ErrorType.Conflict,(await Lists().SaveLine(id,new() { Version=revision.Version,ProductId=f.Product.Id,ProductPackingId=f.A.Id,Price=20m,CurrencyId=f.Currency },author)).Errors[0].Type);
        var print=(await Lists().Print(id)).Value; Assert.Equal(2,print.Lines.Count);
        Assert.Equal("100 ml bottle",print.Lines.Single(line => line.Price.HasValue).PackingStyle);
    }

    [Fact]
    public async Task Returned_revision_requires_correct_task_grants_and_rejection_is_final()
    {
        var f=await Masters();var author=await Person(PermissionKeys.CanCreateCostingPriceList,PermissionKeys.CanEditCostingPriceList,PermissionKeys.CanSubmitCostingPriceList);
        var id=await Draft(author);await Lists().SaveLine(id,new() {Version=1,ProductId=f.Product.Id,ProductPackingId=f.A.Id,Price=10m,CurrencyId=f.Currency},author);
        var checker=await Person(PermissionKeys.CanReviewCostingPriceList,PermissionKeys.CanReturnCostingPriceList);
        var manager=await Person(PermissionKeys.CanApproveCostingPriceList,PermissionKeys.CanRejectCostingPriceList);
        db.Approvals.Add(new() {Id=Guid.NewGuid(),ItemType="CostingPriceList",ApprovalStages=[new() {Id=Guid.NewGuid(),UserId=manager,Order=1,Required=true}]});
        await db.SaveChangesAsync();actor.Current=author;await Lists().Submit(id,new() {Version=2},author);
        Assert.Equal(ErrorType.Forbidden,(await Reviews().Confirm("CostingPriceList",id,new(),author)).Errors[0].Type);
        Assert.Equal(ErrorType.Forbidden,(await Reviews().Return("CostingPriceList",id,new() {Comments="Correction"},author)).Errors[0].Type);
        actor.Current=checker;Assert.True((await Reviews().Return("CostingPriceList",id,new() {Comments="Check the currency"},checker)).IsSuccess);
        Assert.Equal(ErrorType.Forbidden,(await Reviews().Resubmit("CostingPriceList",id,new(),checker)).Errors[0].Type);
        actor.Current=author;Assert.True((await Reviews().Resubmit("CostingPriceList",id,new(),author)).IsSuccess);
        actor.Current=checker;Assert.True((await Reviews().Confirm("CostingPriceList",id,new(),checker)).IsSuccess);
        Assert.Equal(ErrorType.Forbidden,(await Approvals().RejectItem("CostingPriceList",id,checker,[],"Refused",null)).Errors[0].Type);
        actor.Current=manager;Assert.True((await Approvals().RejectItem("CostingPriceList",id,manager,[],"Revise the prices",null)).IsSuccess);
        db.ChangeTracker.Clear();var closed=(await Lists().Get(id)).Value;
        Assert.Equal(CostingPriceListStatus.Rejected,closed.Status);
        Assert.Equal(ErrorType.Conflict,(await Lists().Update(id,new() {Version=closed.Version,Division=null,DocumentNumber="FIN/PL",RevisionReason="Change",EffectiveFrom=Today},author)).Errors[0].Type);
    }

    [Fact]
    public async Task Currency_is_required_snapshot_per_pack_and_not_borrowed_from_another_style()
    {
        var f=await Masters(); var author=await Person(PermissionKeys.CanCreateCostingPriceList,PermissionKeys.CanEditCostingPriceList);
        var id=await Draft(author); var dollars=new Currency {Id=Guid.NewGuid(),Name="US Dollar",Symbol="$"};
        var removed=new Currency {Id=Guid.NewGuid(),Name="Retired",Symbol="OLD",DeletedAt=DateTime.UtcNow};
        db.Currencies.AddRange(dollars,removed);await db.SaveChangesAsync();
        var line=new SaveCostingPriceListLineRequest {Version=1,ProductId=f.Product.Id,ProductPackingId=f.A.Id,Price=12m};
        Assert.Equal("CostingPriceList.Price",(await Lists().SaveLine(id,line,author)).Errors[0].Code);
        line.CurrencyId=removed.Id;
        Assert.Equal("CostingPriceList.Currency",(await Lists().SaveLine(id,line,author)).Errors[0].Code);
        line.CurrencyId=f.Currency;Assert.True((await Lists().SaveLine(id,line,author)).IsSuccess);
        line.Version=2;line.ProductPackingId=f.B.Id;line.Price=8m;line.CurrencyId=dollars.Id;
        Assert.True((await Lists().SaveLine(id,line,author)).IsSuccess);
        dollars.Symbol="Changed after save";await db.SaveChangesAsync();
        var printed=(await Lists().Print(id)).Value.Lines;
        Assert.Equal("$",printed.Single(item=>item.ProductPackingId==f.B.Id).CurrencySymbol);
        Assert.Equal("GHS",printed.Single(item=>item.ProductPackingId==f.A.Id).CurrencySymbol);
        var stored=await db.CostingPriceLists.SingleAsync(item=>item.Id==id); stored.Status=CostingPriceListStatus.Approved;stored.ApprovedAt=Today;
        await db.SaveChangesAsync();
        var selected=await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.B.Id,Today.AddHours(1));
        Assert.Equal(8m,selected.Price);Assert.Equal(dollars.Id,selected.CurrencyId);
    }

    [Fact]
    public async Task Revision_source_and_open_state_are_independent_of_search_and_pagination()
    {
        await Masters();var author=await Person(PermissionKeys.CanCreateCostingPriceList,PermissionKeys.CanReviseCostingPriceList);
        var first=await Draft(author);var stored=await db.CostingPriceLists.SingleAsync(item=>item.Id==first);
        stored.Status=CostingPriceListStatus.Approved;stored.ApprovedAt=Today;await db.SaveChangesAsync();
        var page=await Lists().List(null,2,1,"nothing matches");
        Assert.Empty(page.Data);Assert.Equal(first,page.LatestApproved.Id);Assert.Equal("Current",page.LatestApproved.Stage);Assert.Equal(1,page.NextRevisionNumber);
        var outsider=await Person(PermissionKeys.CanCreateCostingPriceList);
        Assert.Equal(ErrorType.Forbidden,(await Lists().Prepare(Header(1,first),outsider,true)).Errors[0].Type);
        actor.Current=author;
        Assert.True((await Lists().Prepare(Header(1,first),author,true)).IsSuccess);
        var filtered=await Lists().List(null,1,20,"nothing matches");
        Assert.NotNull(filtered.OpenRevisionId);Assert.Equal(2,filtered.NextRevisionNumber);
    }

    [Fact]
    public async Task Correction_keeps_the_revision_number_and_publishes_only_after_review_and_approval()
    {
        var masters = await Masters();
        var editor = await Person(PermissionKeys.CanEditCostingPriceList);
        var author = await Person(PermissionKeys.CanCreateCostingPriceList, PermissionKeys.CanCorrectCostingPriceList,
            PermissionKeys.CanEditCostingPriceList, PermissionKeys.CanSubmitCostingPriceList, PermissionKeys.CanReviseCostingPriceList);
        var id = await Draft(author);
        var lists = Lists();
        var line = new SaveCostingPriceListLineRequest
        {
            Version = 1, ProductId = masters.Product.Id, ProductPackingId = masters.A.Id, CurrencyId = masters.Currency, Price = 12m,
        };
        Assert.True((await lists.SaveLine(id, line, author)).IsSuccess);
        var original = await db.CostingPriceLists.SingleAsync(item => item.Id == id);
        original.Status = CostingPriceListStatus.Approved;
        original.EffectiveFrom = Today.AddDays(-10);
        original.ApprovedAt = Today.AddDays(-10);
        var manager = await Person(PermissionKeys.CanApproveCostingPriceList);
        var reviewer = await Person(PermissionKeys.CanReviewCostingPriceList);
        db.Approvals.Add(new Approval
        {
            Id = Guid.NewGuid(), ItemType = CostingPriceListService.ModelType,
            ApprovalStages = [new ApprovalStage { Id = Guid.NewGuid(), UserId = manager, Order = 1, Required = true }],
        });
        await db.SaveChangesAsync();
        actor.Current = author;

        Assert.Equal(ErrorType.Forbidden, (await lists.Correct(id, 2, editor)).Errors[0].Type);
        var correction = (await lists.Correct(id, 2, author)).Value;
        Assert.Equal(correction, (await lists.Get(id)).Value.OpenCorrectionId);
        Assert.Equal(original.RevisionNumber, (await lists.Get(correction)).Value.RevisionNumber);
        var visible = await lists.List(null, 1, 20, null);
        Assert.Equal(id, Assert.Single(visible.Data).Id);
        Assert.Equal(1, visible.NextRevisionNumber);
        Assert.Equal(ErrorType.Conflict, (await lists.Correct(id, original.Version, author)).Errors[0].Type);

        var header = new UpdateCostingPriceListRequest
        {
            Version = 1, RevisionNumber = 1, Division = null, EffectiveFrom = original.EffectiveFrom,
            DocumentNumber = "FIN/CORRECTED", RevisionReason = "Corrected pack price",
        };
        Assert.Equal(ErrorType.Validation, (await lists.Update(correction, header, author)).Errors[0].Type);
        header.RevisionNumber = original.RevisionNumber;
        Assert.True((await lists.Update(correction, header, author)).IsSuccess);
        line.Version = 2;
        line.Price = 20m;
        Assert.True((await lists.SaveLine(correction, line, author)).IsSuccess);
        Assert.True((await lists.Submit(correction, new() { Version = 3 }, author)).IsSuccess);
        Assert.Equal(12m, Assert.Single((await lists.Print(id)).Value.Lines, item => item.Price.HasValue).Price);
        Assert.Equal(ErrorType.Conflict, (await Approvals().ApproveItem(CostingPriceListService.ModelType, correction, manager, [], "OK", null)).Errors[0].Type);
        actor.Current = reviewer;
        Assert.True((await Reviews().Confirm(CostingPriceListService.ModelType, correction, new(), reviewer)).IsSuccess);
        actor.Current = manager;
        Assert.True((await Approvals().ApproveItem(CostingPriceListService.ModelType, correction, manager, [], "OK", null)).IsSuccess);

        var print = (await lists.Print(id)).Value;
        Assert.Equal(id, print.Revision.Id);
        Assert.Equal(original.RevisionNumber, print.Revision.RevisionNumber);
        Assert.Equal(original.EffectiveFrom, print.Revision.EffectiveFrom);
        Assert.Equal("FIN/CORRECTED", print.Revision.DocumentNumber);
        Assert.Null(print.Revision.OpenCorrectionId);
        Assert.Equal(20m, Assert.Single(print.Lines, item => item.Price.HasValue).Price);
        var now = DateTime.UtcNow;
        var resolved = await EffectiveCostingPrice.Resolve(db, masters.Product.Id, masters.A.Id, now);
        Assert.Equal(id, resolved.RevisionId);
        Assert.Equal(20m, resolved.Price);
        var history = await EffectiveCostingPrice.Load(db, [masters.Product.Id], now);
        Assert.Equal(12m, history(masters.Product.Id, masters.A.Id, Today.AddDays(-1)).Price);
        Assert.Equal(resolved, history(masters.Product.Id, masters.A.Id, now));
        Assert.Equal(id, Assert.Single((await lists.List(null, 1, 20, "corrected")).Data).Id);
        actor.Current = author;
        var next = (await lists.Prepare(Header(1, id), author, true)).Value;
        Assert.Equal(20m, Assert.Single((await lists.Lines(next, 1, 20, null)).Value.Data, item => item.Price.HasValue).Price);
    }

    [Fact]
    public async Task Deleting_approved_revisions_preserves_their_prices_history_and_revision_numbers()
    {
        var masters = await Masters();
        var viewer = await Person(PermissionKeys.CanViewCostingPriceList, PermissionKeys.CanEditCostingPriceList);
        var remover = await Person(PermissionKeys.CanDeleteCostingPriceList);
        var prior = AddRevision(1, Today.AddDays(-2), 10m, null);
        var current = AddRevision(2, Today.AddDays(-1), 20m, prior.Id);
        var scheduled = AddRevision(3, Today.AddDays(1), 30m, current.Id);
        await db.SaveChangesAsync();

        var lists = Lists();
        Assert.Equal("Superseded", (await lists.Get(prior.Id)).Value.Stage);
        Assert.Equal("Current", (await lists.Get(current.Id)).Value.Stage);
        Assert.Equal("Scheduled", (await lists.Get(scheduled.Id)).Value.Stage);
        Assert.Equal(ErrorType.Forbidden, (await lists.Delete(current.Id, 1, viewer)).Errors[0].Type);
        Assert.Equal(ErrorType.Conflict, (await lists.Delete(current.Id, 2, remover)).Errors[0].Type);
        Assert.True((await lists.Delete(current.Id, 1, remover)).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await lists.Delete(current.Id, 1, remover)).Errors[0].Type);
        Assert.Equal(ErrorType.NotFound, (await lists.Lines(current.Id, 1, 30, null)).Errors[0].Type);
        Assert.Equal(ErrorType.NotFound, (await lists.Print(current.Id)).Errors[0].Type);
        Assert.Equal(remover, current.LastDeletedById);
        var deletedAt = Assert.IsType<DateTime>(current.DeletedAt);
        var active = (await lists.List(Division.BetaLactam, 1, 20, null)).Data.ToList();
        Assert.DoesNotContain(active, row => row.Id == current.Id);
        Assert.Equal("Current", active.Single(row => row.Id == prior.Id).Stage);
        Assert.Equal(2, active.Single(row => row.Id == scheduled.Id).SupersedesRevision);
        Assert.Equal(20m, Assert.Single((await lists.Lines(scheduled.Id, 1, 30, null)).Value.Data).PreviousPrice);

        var history = await EffectiveCostingPrice.Load(db, [masters.Product.Id], scheduled.EffectiveFrom);
        Assert.Equal(20m, history(masters.Product.Id, masters.A.Id, deletedAt.AddTicks(-1)).Price);
        Assert.Equal(10m, history(masters.Product.Id, masters.A.Id, deletedAt).Price);
        Assert.Equal(prior.Id, (await EffectiveCostingPrice.Resolve(db, masters.Product.Id, masters.A.Id, deletedAt)).RevisionId);

        Assert.True((await lists.Delete(scheduled.Id, 1, remover)).IsSuccess);
        Assert.Equal(prior.Id, (await EffectiveCostingPrice.Resolve(db, masters.Product.Id, masters.A.Id, scheduled.EffectiveFrom)).RevisionId);
        Assert.True((await lists.Delete(prior.Id, 1, remover)).IsSuccess);
        Assert.False((await EffectiveCostingPrice.Resolve(db, masters.Product.Id, masters.A.Id, scheduled.EffectiveFrom)).HasRevision);
        var empty = await lists.List(Division.BetaLactam, 1, 20, null);
        Assert.Empty(empty.Data);
        Assert.Null(empty.LatestApproved);
        Assert.Equal(4, empty.NextRevisionNumber);
        Assert.Equal(3, await db.CostingPriceListLines.CountAsync());

        CostingPriceList AddRevision(int number, DateTime effective, decimal price, Guid? previous)
        {
            var list = new CostingPriceList
            {
                Id = Guid.NewGuid(), Division = Division.BetaLactam, DocumentNumber = "FIN/PL/001",
                RevisionNumber = number, PreviousRevisionId = previous, RevisionReason = "Updated pack prices",
                EffectiveFrom = effective, ApprovedAt = Today.AddDays(-3), Status = CostingPriceListStatus.Approved, Version = 1,
                Lines = [new CostingPriceListLine
                {
                    Id = Guid.NewGuid(), ProductId = masters.Product.Id, ProductPackingId = masters.A.Id,
                    ProductName = masters.Product.Name, PackingStyle = masters.A.Name, Price = price, CurrencyId = masters.Currency,
                }],
            };
            db.CostingPriceLists.Add(list);
            return list;
        }
    }

    [Fact]
    public async Task Effective_dates_and_exact_pack_style_control_resolution_without_repricing_saved_values()
    {
        var f=await Masters(); var asOf=Today.AddHours(12);
        var first=new CostingPriceList { Id=Guid.NewGuid(),Division=(Division)0,DocumentNumber="FIN/PL/001",RevisionReason="Initial",RevisionNumber=0,
            EffectiveFrom=Today,ApprovedAt=Today.AddDays(-1),Status=CostingPriceListStatus.Approved,
            Lines=[new() { Id=Guid.NewGuid(),ProductId=f.Product.Id,ProductPackingId=f.A.Id,ProductName="Snapshot",PackingStyle=f.A.Name,Price=12m,CurrencyId=f.Currency },
                   new() { Id=Guid.NewGuid(),ProductId=f.Product.Id,ProductPackingId=f.B.Id,ProductName="Snapshot",PackingStyle=f.B.Name,Price=240m,CurrencyId=f.Currency }] };
        var next=new CostingPriceList { Id=Guid.NewGuid(),Division=(Division)0,DocumentNumber="FIN/PL/001",RevisionReason="Increase",RevisionNumber=1,
            PreviousRevisionId=first.Id,EffectiveFrom=Today.AddDays(2),ApprovedAt=Today,Status=CostingPriceListStatus.Approved,
            Lines=[new() { Id=Guid.NewGuid(),ProductId=f.Product.Id,ProductPackingId=f.A.Id,ProductName="Snapshot",PackingStyle=f.A.Name,Price=15m,CurrencyId=f.Currency }] };
        db.CostingPriceLists.AddRange(first,next); await db.SaveChangesAsync();
        Assert.False((await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.A.Id,Today.AddTicks(-1))).HasRevision);
        Assert.Equal(12m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.A.Id,asOf)).Price);
        Assert.Equal(240m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.B.Id,asOf)).Price);
        Assert.Equal(15m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.A.Id,next.EffectiveFrom)).Price);
        Assert.Equal(0m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.B.Id,next.EffectiveFrom)).Price);
        Assert.Equal(0m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,null,asOf)).Price);
        var customer=Guid.NewGuid(); db.Customers.Add(new Customer { Id=customer,Name="Buyer" }); db.CustomerPricingAgreements.Add(new() { Id=Guid.NewGuid(),CustomerId=customer,ProductId=f.Product.Id,ProductPackingId=f.B.Id,CurrencyId=f.Currency,AgreedPrice=200m,EffectiveFrom=Today });
        await db.SaveChangesAsync();
        Assert.Equal(200m,(await CustomerPricingResolver.ResolveAsync(db,customer,f.Product.Id,f.B.Id,99m,f.Currency,asOf)).UnitPrice);
        Assert.Equal(99m,(await CustomerPricingResolver.ResolveAsync(db,customer,f.Product.Id,f.A.Id,99m,f.Currency,Today.AddDays(-2))).UnitPrice);
        next.ApprovedAt=Today.AddDays(3); await db.SaveChangesAsync();
        Assert.Equal(12m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.A.Id,Today.AddDays(2))).Price);
        Assert.Equal(15m,(await EffectiveCostingPrice.Resolve(db,f.Product.Id,f.A.Id,Today.AddDays(3))).Price);
        Assert.Equal(12m,first.Lines[0].Price);
    }
}
