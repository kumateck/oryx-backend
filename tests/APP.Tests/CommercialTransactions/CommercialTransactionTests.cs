using APP.Repository;
using APP.Services.Approvals;
using APP.Services.CommercialTransactions;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using SHARED;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.CommercialTransactions;

/// <summary>Costing's Pending Packing Lists and Commercial Transactions (Doc D10, D11).</summary>
public class CommercialTransactionTests
{
    private static readonly Guid ActorId = Guid.Parse("00000000-0000-0000-0000-000000000456");

    [Fact]
    public async Task Pending_lists_are_approved_open_lists_without_a_proforma_or_transaction_and_show_batches_and_prices()
    {
        await using var context = Context(); var data = Seed(context);
        Allocation(context, data, "PL-OPEN-UNAPPROVED", approved: false);
        Allocation(context, data, "PL-CANCELLED").CancelledAt = DateTime.UtcNow;
        Allocation(context, data, "PL-REVISE").RevisionRequiredAt = DateTime.UtcNow;
        var withProforma = Allocation(context, data, "PL-PROFORMA");
        context.ProformaInvoices.Add(new ProformaInvoice { Id = Guid.NewGuid(), Code = "PI-1", AllocateProductionOrderId = withProforma.Id });
        await context.SaveChangesAsync();

        var page = await Service(context).PendingPackingLists(data.Tobinco, null, 1, 20, null);
        var rows = page.Data.ToList();
        Assert.Equal(["PL-BETA", "PL-SYRUP"], rows.Select(row => row.Reference).OrderBy(code => code));
        var beta = rows.Single(row => row.Reference == "PL-BETA");
        Assert.Equal(["Beta"], beta.Departments); Assert.Equal(30, beta.TotalPacks);
        var line = Assert.Single(beta.Lines);
        Assert.Equal(["B-001", "B-002"], line.Batches.Select(batch => batch.BatchNumber));
        Assert.Equal(CommercialPriceSource.Agreement, line.PriceSource); Assert.Equal(12m, line.UnitPrice); Assert.Equal(360m, line.Amount);
        var syrup = Assert.Single(rows.Single(row => row.Reference == "PL-SYRUP").Lines);
        Assert.Equal(CommercialPriceSource.PriceList, syrup.PriceSource); Assert.Equal(5m, syrup.UnitPrice); Assert.Equal("FIN/PL/001 rev. 1", syrup.PriceSourceReference);

        var customers = await Service(context).PendingCustomers();
        Assert.Equal(2, Assert.Single(customers).PackingLists);
    }

    [Fact]
    public async Task Consolidation_prices_and_keeps_a_departments_lists_and_takes_them_off_the_pending_list()
    {
        await using var context = Context(); var data = Seed(context); await OneDepartment(context);
        var service = Service(context);
        var preview = await service.Preview([data.BetaList, data.SyrupList]);
        Assert.True(preview.Value.CanConsolidate); Assert.Equal(48, preview.Value.TotalPacks);
        Assert.Equal(2, preview.Value.Totals.Count);

        var created = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList], Notes = " Annual tender " });
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        Assert.Matches(@"^CT-\d{6}-001$", created.Value.Code);
        var saved = await context.CommercialTransactions.Include(item => item.Lines).Include(item => item.PackingLists).SingleAsync();
        Assert.Equal("Annual tender", saved.Notes); Assert.Equal(2, saved.PackingLists.Count);
        var agreement = saved.Lines.Single(line => line.AllocateProductionOrderId == data.BetaList);
        Assert.Equal((CommercialPriceSource.Agreement, 12m, data.Dollar, data.Agreement), (agreement.PriceSource, agreement.UnitPrice, agreement.CurrencyId, agreement.CustomerPricingAgreementId));
        var listed = saved.Lines.Single(line => line.AllocateProductionOrderId == data.SyrupList);
        Assert.Equal((CommercialPriceSource.PriceList, 5m, 90m, data.Cedi, data.Revision), (listed.PriceSource, listed.UnitPrice, listed.Amount, listed.CurrencyId, listed.PriceListRevisionId));
        Assert.Empty((await service.PendingPackingLists(null, null, 1, 20, null)).Data);

        var detail = (await service.Get(saved.Id)).Value;
        Assert.Equal(2, detail.Totals.Count); Assert.Equal(360m, detail.Totals.Single(total => total.CurrencyId == data.Dollar).Amount);
        Assert.Equal(["B-001", "B-002"], detail.Lines.Single(line => line.PackingListId == data.BetaList).Batches.Select(batch => batch.BatchNumber));

        var again = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] });
        Assert.Equal("CommercialTransaction.NotPending", again.Error.Code);
    }

    [Fact]
    public async Task One_customer_per_transaction_and_an_unpriced_line_blocks_without_saving()
    {
        await using var context = Context(); var data = Seed(context);
        var other = new Customer { Id = Guid.NewGuid(), Name = "International Trade" };
        context.Customers.Add(other);
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "CO-2", CustomerId = other.Id };
        context.ProductionOrders.Add(order);
        var foreign = Allocation(context, data, "PL-OTHER"); foreign.ProductionOrderId = order.Id;
        await context.SaveChangesAsync();
        var service = Service(context);
        Assert.Equal("CommercialTransaction.Customer", (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, foreign.Id] })).Error.Code);

        (await context.CostingPriceListLines.SingleAsync(line => line.ProductPackingId == data.SyrupPack)).Price = null;
        await context.SaveChangesAsync();
        var preview = await service.Preview([data.SyrupList]);
        Assert.False(preview.Value.CanConsolidate); Assert.Contains("No price", Assert.Single(preview.Value.Problems));
        var blocked = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.SyrupList] });
        Assert.Equal("CommercialTransaction.Price", blocked.Error.Code);
        Assert.Empty(context.CommercialTransactions);
    }

    [Fact]
    public async Task Cancelling_needs_a_reason_and_the_current_version_and_returns_the_lists_to_pending()
    {
        await using var context = Context(); var data = Seed(context);
        var service = Service(context);
        var created = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] });
        Assert.Equal("CommercialTransaction.Reason", (await service.Cancel(created.Value.Id, new CancelCommercialTransactionRequest { Version = 0 })).Error.Code);
        Assert.Equal("FinishedGoods.Changed", (await service.Cancel(created.Value.Id, new CancelCommercialTransactionRequest { Version = 5, Reason = "Wrong lists" })).Error.Code);
        Assert.True((await service.Cancel(created.Value.Id, new CancelCommercialTransactionRequest { Version = 0, Reason = "Wrong lists" })).IsSuccess);
        Assert.Contains((await service.PendingPackingLists(null, null, 1, 20, null)).Data, row => row.Id == data.BetaList);
        Assert.Equal(CommercialTransactionStatus.Cancelled, (await service.Get(created.Value.Id)).Value.Status);
        var again = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] });
        Assert.True(again.IsSuccess); Assert.EndsWith("-002", again.Value.Code);
    }

    [Fact]
    public async Task Writes_need_their_own_keys_and_send_nothing_without_them()
    {
        await using var context = Context(); var data = Seed(context, PermissionKeys.CanViewCommercialTransactions);
        var service = Service(context);
        Assert.Equal("FinishedGoods.Permission", (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).Error.Code);
        Assert.Empty(context.CommercialTransactions);
        Assert.True((await service.Preview([data.BetaList])).IsSuccess);
    }

    [Fact]
    public async Task A_packing_list_in_a_transaction_gets_no_proforma_of_its_own()
    {
        await using var context = Context(); var data = Seed(context, PermissionKeys.CanCreateCommercialTransaction, PermissionKeys.CanGenerateProformaInvoice);
        Assert.True((await Service(context).Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).IsSuccess);
        var repository = new ProductionOrderRepository(context, new MapperConfiguration(_ => { }).CreateMapper(), null!);
        var proforma = await repository.CreateProformaInvoice(new CreateProformaInvoice
        {
            Code = "PI-9", AllocateProductionOrderId = data.BetaList,
            Products = [new CreateProformaInvoiceProduct { ProductId = data.BetaProduct, ProductPackingId = data.BetaPack, Quantity = 30 }],
        });
        Assert.Equal("ProformaInvoice.CommercialTransaction", proforma.Error.Code);
    }

    private static readonly string[] CustomerOrderKeys =
    [
        PermissionKeys.CanViewCommercialTransactions, PermissionKeys.CanCreateCommercialTransaction, PermissionKeys.CanCancelCommercialTransaction,
        PermissionKeys.CanGenerateProformaInvoice, PermissionKeys.CanCreateInvoice, PermissionKeys.CanSendProformaInvoice,
        PermissionKeys.CanVerifyFinishedGoodsCustomerPo, PermissionKeys.CanApproveCommercialTransaction, PermissionKeys.CanRejectCommercialTransaction,
    ];

    private static async Task<(CommercialTransactionService Service, Guid Id)> SentPfi(ApplicationDbContext context, Data data)
    {
        var service = Service(context); await OneDepartment(context);
        var id = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList] })).Value.Id;
        var pfi = await service.GeneratePfi(id, new() { Version = 0 });
        Assert.True(pfi.IsSuccess, pfi.IsFailure ? pfi.Error.Code + " " + pfi.Error.Description : null);
        Assert.True((await service.GenerateInvoice(id, new() { Version = 1 })).IsSuccess);
        await ApproveDocuments(context, service, id, 2);
        var sent = await service.SendPfi(id, new() { Version = 3, Message = "Handed to the buyer" });
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Description : null);
        return (service, id);
    }

    /// <summary>The documents, made by somebody else, approved by the actor.</summary>
    private static async Task ApproveDocuments(ApplicationDbContext context, CommercialTransactionService service, Guid id, int version)
    {
        (await context.CommercialTransactions.SingleAsync(item => item.Id == id)).InvoiceGeneratedById = Guid.NewGuid();
        await context.SaveChangesAsync();
        var approved = await service.Approve(id, new() { Version = version, Comments = "Checked" });
        Assert.True(approved.IsSuccess, approved.IsFailure ? approved.Error.Description : null);
    }

    /// <summary>A PFI sent before documents were approved up front: its approval still follows the customer's PO.</summary>
    private static async Task<(CommercialTransactionService Service, Guid Id)> SentBeforeApprovalRule(ApplicationDbContext context, Data data)
    {
        var (service, id) = await SentPfi(context, data);
        (await context.CommercialTransactions.SingleAsync(item => item.Id == id)).DocumentsApprovedAt = null;
        await context.SaveChangesAsync();
        return (service, id);
    }

    private static async Task<RecordCustomerPoRequest> MatchingPo(ApplicationDbContext context, Guid id, int version)
    {
        var file = new DOMAIN.Entities.Attachments.Attachment { Id = Guid.NewGuid(), ModelId = id, ModelType = CommercialTransactionService.ModelType, Reference = "po.pdf", Name = "po.pdf" };
        context.Attachments.Add(file); await context.SaveChangesAsync();
        var lines = await context.CommercialTransactionLines.Where(line => line.CommercialTransactionId == id).ToListAsync();
        return new RecordCustomerPoRequest
        {
            Version = version, CustomerPoNumber = " PO-7781 ", CustomerPoDate = DateTime.UtcNow.Date, AttachmentId = file.Id, Notes = "Deliver to Kumasi",
            Lines = lines.Select(line => new CustomerPoLineRequest { LineId = line.Id, Packs = line.Quantity, UnitPrice = line.UnitPrice, CurrencyId = line.CurrencyId }).ToList(),
        };
    }

    [Fact]
    public async Task The_PFI_then_the_invoice_come_from_the_transaction_and_the_PFI_is_sent_before_any_PO()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); await OneDepartment(context);
        var service = Service(context);
        var id = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList] })).Value.Id;
        Assert.Equal("CommercialTransaction.Invoice", (await service.GenerateInvoice(id, new() { Version = 0 })).Error.Code);
        Assert.Equal("FinishedGoods.Changed", (await service.GeneratePfi(id, new() { Version = 4 })).Error.Code);
        var pfi = await service.GeneratePfi(id, new() { Version = 0 });
        Assert.Equal($"ENT/B/{Stamp(1)}", pfi.Value.Code);
        Assert.Equal("CommercialTransaction.Pfi", (await service.GeneratePfi(id, new() { Version = 1 })).Error.Code);
        Assert.Equal("CommercialTransaction.Send", (await service.SendPfi(id, new() { Version = 1 })).Error.Code);
        var invoice = await service.GenerateInvoice(id, new() { Version = 1 });
        Assert.Equal($"ENT/B/{Stamp(1)}", invoice.Value.Code);
        var documented = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.AwaitingApproval, "Costing Officer"), (documented.Status, documented.InvoiceGeneratedBy));
        // Nothing goes to the customer, and no PO is taken, before the approval. Whoever made the documents cannot approve them.
        Assert.Equal("CommercialTransaction.Send", (await service.SendPfi(id, new() { Version = 2, Message = "By hand" })).Error.Code);
        Assert.True((await service.RecordCustomerPo(id, await MatchingPo(context, id, 2))).IsFailure);
        Assert.True((await service.Approve(id, new() { Version = 2 })).IsFailure);
        await ApproveDocuments(context, service, id, 2);
        var ready = (await service.Get(id)).Value;
        Assert.Equal(CommercialTransactionStatus.Documented, ready.Status); Assert.NotNull(ready.DocumentsApprovedAt); Assert.Null(ready.ApprovedAt);
        Assert.Contains((await service.CustomerOrders(false, null, 1, 20, null)).Data, row => row.Id == id && row.PfiCode == pfi.Value.Code);
        Assert.Equal("CommercialTransaction.SendMessage", (await service.SendPfi(id, new() { Version = 3 })).Error.Code);
        Assert.True((await service.SendPfi(id, new() { Version = 3, Message = "WhatsApp to the buyer" })).IsSuccess);
        var sent = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.PfiSent, "WhatsApp to the buyer"), (sent.Status, sent.PfiSentTo));
        // The documents stop if a packing list changes underneath them.
        (await context.AllocateProductionOrders.SingleAsync(item => item.Id == data.SyrupList)).RevisionRequiredAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        Assert.Equal("CommercialTransaction.ListChanged", (await service.RecordCustomerPo(id, await MatchingPo(context, id, 4))).Error.Code);
        Assert.True((await service.Get(id)).Value.PackingLists.Single(list => list.Id == data.SyrupList).Changed);
    }

    [Fact]
    public async Task The_customer_PO_must_match_the_PFI_and_then_needs_no_second_approval()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys);
        var (service, id) = await SentPfi(context, data);
        var po = await MatchingPo(context, id, 4);
        Assert.Equal("CommercialTransaction.PoFile", (await service.RecordCustomerPo(id, new RecordCustomerPoRequest
            { Version = 4, CustomerPoNumber = "PO-1", CustomerPoDate = DateTime.UtcNow.Date, AttachmentId = Guid.NewGuid(), Lines = po.Lines })).Error.Code);
        var wrong = new RecordCustomerPoRequest { Version = 4, CustomerPoNumber = "PO-1", CustomerPoDate = DateTime.UtcNow.Date, AttachmentId = po.AttachmentId,
            Lines = po.Lines.Select((line, index) => index == 0 ? new CustomerPoLineRequest { LineId = line.LineId, Packs = line.Packs + 1, UnitPrice = line.UnitPrice, CurrencyId = line.CurrencyId } : line).ToList() };
        Assert.Equal("CommercialTransaction.PoMatch", (await service.RecordCustomerPo(id, wrong)).Error.Code);
        Assert.Equal("CommercialTransaction.PoMatch", (await service.RecordCustomerPo(id, new RecordCustomerPoRequest
            { Version = 4, CustomerPoNumber = "PO-1", CustomerPoDate = DateTime.UtcNow.Date, AttachmentId = po.AttachmentId, Lines = [po.Lines[0]] })).Error.Code);
        Assert.Equal("CommercialTransaction.PoNumber", (await service.RecordCustomerPo(id, new RecordCustomerPoRequest
            { Version = 4, CustomerPoNumber = "PO-1", CustomerPoDate = DateTime.UtcNow.Date.AddDays(2), AttachmentId = po.AttachmentId, Lines = po.Lines })).Error.Code);
        Assert.True((await service.RecordCustomerPo(id, po)).IsSuccess);
        var waiting = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.Approved, "PO-7781", "Deliver to Kumasi"), (waiting.Status, waiting.CustomerPoNumber, waiting.CustomerPoNotes));
        Assert.Equal($"/api/v1/file/commercialtransaction/{id}/po.pdf", waiting.CustomerPoAttachmentLink);
        Assert.Equal(po.AttachmentId, Assert.Single(waiting.Attachments).Id);
        Assert.NotNull(waiting.ApprovedAt);
        Assert.Empty((await service.CustomerOrders(false, null, 1, 20, null)).Data);
        Assert.Contains((await service.CustomerOrders(true, null, 1, 20, null)).Data, row => row.Id == id);
        Assert.Equal("CommercialTransaction.Status", (await service.Cancel(id, new CancelCommercialTransactionRequest { Version = waiting.Version, Reason = "Late" })).Error.Code);
    }

    [Fact]
    public async Task A_PFI_sent_before_the_rule_is_approved_after_its_PO_and_a_rejection_reopens_the_PO()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys);
        context.Approvals.Add(new DOMAIN.Entities.Approvals.Approval { Id = Guid.NewGuid(), ItemType = CommercialTransactionService.ModelType,
            ApprovalStages = [new DOMAIN.Entities.Approvals.ApprovalStage { Id = Guid.NewGuid(), UserId = ActorId, Order = 1, Required = true }] });
        await context.SaveChangesAsync();
        var (service, id) = await SentBeforeApprovalRule(context, data);
        Assert.True((await service.RecordCustomerPo(id, await MatchingPo(context, id, 4))).IsSuccess);
        Assert.Equal(CommercialTransactionStatus.AwaitingApproval, (await service.Get(id)).Value.Status);
        Assert.Equal("CommercialTransaction.Reason", (await service.Reject(id, new() { Version = 5 })).Error.Code);
        Assert.True((await service.Reject(id, new() { Version = 5, Comments = "PO date is wrong" })).IsSuccess);
        var rejected = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.PfiSent, "PO date is wrong"), (rejected.Status, rejected.RejectionReason));
        Assert.True((await service.RecordCustomerPo(id, await MatchingPo(context, id, 6))).IsSuccess);
        Assert.Equal("FinishedGoods.Changed", (await service.Approve(id, new() { Version = 1 })).Error.Code);
        Assert.True((await service.Approve(id, new() { Version = 7, Comments = "Checked" })).IsSuccess);
        var approved = (await service.Get(id)).Value;
        Assert.Equal(CommercialTransactionStatus.Approved, approved.Status); Assert.NotNull(approved.ApprovedAt);
        Assert.Equal("CommercialTransaction.Approval", (await service.Approve(id, new() { Version = 8 })).Error.Code);
    }

    [Fact]
    public async Task A_production_approver_named_in_the_workflow_sees_and_decides_a_customer_order_of_every_department()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys);
        var (service, id) = await SentBeforeApprovalRule(context, data);
        Assert.True((await service.RecordCustomerPo(id, await MatchingPo(context, id, 4))).IsSuccess);
        // Somebody else reconciled the PO; the approver sits in a production department.
        var transaction = await context.CommercialTransactions.SingleAsync(item => item.Id == id);
        transaction.CustomerPoReconciledById = Guid.NewGuid();
        var home = new Department { Id = Guid.NewGuid(), Name = "Beta Lactam", Type = DepartmentType.Production };
        context.Add(home);
        (await context.Users.SingleAsync(user => user.Id == ActorId)).DepartmentId = home.Id;
        // The workflow is set up only after the order was submitted.
        var approval = new DOMAIN.Entities.Approvals.Approval { Id = Guid.NewGuid(), ItemType = CommercialTransactionService.ModelType,
            ApprovalStages = [new DOMAIN.Entities.Approvals.ApprovalStage { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), Order = 1, Required = true }] };
        context.Approvals.Add(approval);
        await context.SaveChangesAsync();
        var version = transaction.Version;

        // Named elsewhere, they neither see it nor decide it: the wider reach does not replace the workflow.
        Assert.Empty(await DirectApprovals.Waiting(context, ActorId, [], only: CommercialTransactionService.ModelType));
        Assert.True((await service.Approve(id, new() { Version = version })).IsFailure);
        context.ChangeTracker.Clear();

        (await context.ApprovalStages.SingleAsync(stage => stage.ApprovalId == approval.Id)).UserId = ActorId;
        await context.SaveChangesAsync();
        var waiting = Assert.Single(await DirectApprovals.Waiting(context, ActorId, [], only: CommercialTransactionService.ModelType));
        Assert.Equal(id, waiting.Document.Id);
        Assert.True((await service.Approve(id, new() { Version = version })).IsSuccess);
        Assert.Equal(CommercialTransactionStatus.Approved, (await service.Get(id)).Value.Status);
    }

    [Fact]
    public async Task Each_customer_order_step_needs_its_own_key()
    {
        await using var context = Context();
        var data = Seed(context, PermissionKeys.CanViewCommercialTransactions, PermissionKeys.CanCreateCommercialTransaction, PermissionKeys.CanGenerateProformaInvoice);
        var service = Service(context);
        var id = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).Value.Id;
        Assert.True((await service.GeneratePfi(id, new() { Version = 0 })).IsSuccess);
        Assert.Equal("FinishedGoods.Permission", (await service.GenerateInvoice(id, new() { Version = 1 })).Error.Code);
        Assert.Null((await service.Get(id)).Value.InvoiceCode);
        Assert.Equal("FinishedGoods.Permission", (await service.SendPfi(id, new() { Version = 1 })).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await service.Approve(id, new() { Version = 1 })).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await service.Reject(id, new() { Version = 1, Comments = "No" })).Error.Code);
        await using var viewer = Context();
        var seen = Seed(viewer, PermissionKeys.CanViewCommercialTransactions);
        Assert.Equal("FinishedGoods.Permission", (await Service(viewer).Recost(seen.BetaList, new() { Version = 0 })).Error.Code);
    }

    [Fact]
    public async Task A_list_edited_after_costing_stops_everything_until_it_is_costed_again_at_todays_prices()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys);
        var (service, id) = await SentPfi(context, data);
        var list = await context.AllocateProductionOrders.SingleAsync(item => item.Id == data.SyrupList);
        Assert.Null(await CommercialTransactionService.EditingProblem(context, list.Id));
        list.Products[0].FulfilledQuantities[0].Quantity = 20; list.Approved = false;
        await CommercialTransactionService.RequireRecost(context, list.Id);
        await context.SaveChangesAsync();
        var stopped = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.RecostRequired, 5), (stopped.Status, stopped.Version));
        Assert.True(stopped.PackingLists.Single(item => item.Id == list.Id).AwaitingApproval);
        Assert.True((await service.RecordCustomerPo(id, await MatchingPo(context, id, 5))).IsFailure);
        Assert.True((await service.SendPfi(id, new() { Version = 5, Message = "Again" })).IsFailure);
        Assert.Equal("CommercialTransaction.ListApproval", (await service.Recost(id, new() { Version = 5 })).Error.Code);

        context.ChangeTracker.Clear();
        (await context.AllocateProductionOrders.SingleAsync(item => item.Id == data.SyrupList)).Approved = true;
        (await context.CostingPriceListLines.SingleAsync(line => line.ProductPackingId == data.SyrupPack)).Price = 6m;
        await context.SaveChangesAsync();
        var recost = await service.Recost(id, new() { Version = 5 });
        Assert.True(recost.IsSuccess, recost.IsFailure ? recost.Error.Description : null);
        var priced = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.Priced, null, null, 1), (priced.Status, priced.PfiCode, priced.InvoiceCode, priced.RevisionNumber));
        Assert.Equal((20m, 6m, 120m), (priced.Lines.Single(line => line.PackingListId == list.Id).Packs, priced.Lines.Single(line => line.PackingListId == list.Id).UnitPrice, priced.Lines.Single(line => line.PackingListId == list.Id).Amount));
        var replaced = Assert.Single(priced.Revisions);
        Assert.Equal(($"ENT/B/{Stamp(1)}", $"ENT/B/{Stamp(1)}", 48m, 90m), (replaced.PfiCode, replaced.InvoiceCode, replaced.TotalPacks, replaced.Totals.Single(total => total.CurrencyId == data.Cedi).Amount));

        // The new documents keep their number with the revision and need a new approval.
        Assert.Equal($"ENT/B/{Stamp(1)}-R1", (await service.GeneratePfi(id, new() { Version = 6 })).Value.Code);
        Assert.Equal($"ENT/B/{Stamp(1)}-R1", (await service.GenerateInvoice(id, new() { Version = 7 })).Value.Code);
        Assert.Equal(CommercialTransactionStatus.AwaitingApproval, (await service.Get(id)).Value.Status);
        Assert.Equal("CommercialTransaction.Recost", (await service.Recost(id, new() { Version = 8 })).Error.Code);
    }

    [Fact]
    public async Task Rejected_documents_are_costed_again_or_cancelled_and_a_matched_PO_locks_the_lists()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys);
        var service = Service(context);
        var id = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).Value.Id;
        await service.GeneratePfi(id, new() { Version = 0 }); await service.GenerateInvoice(id, new() { Version = 1 });
        (await context.CommercialTransactions.SingleAsync()).InvoiceGeneratedById = Guid.NewGuid();
        await context.SaveChangesAsync();
        Assert.True((await service.Reject(id, new() { Version = 2, Comments = "Discount missing" })).IsSuccess);
        var rejected = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.Rejected, "Discount missing"), (rejected.Status, rejected.RejectionReason));
        Assert.True((await service.Recost(id, new() { Version = 3 })).IsSuccess);
        Assert.True((await service.Cancel(id, new() { Version = 4, Reason = "Order withdrawn" })).IsSuccess);
        // Numbers are not used again after a cancelled or replaced document.
        var next = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).Value.Id;
        Assert.Equal($"ENT/B/{Stamp(2)}", (await service.GeneratePfi(next, new() { Version = 0 })).Value.Code);

        await using var matched = Context(); var other = Seed(matched, CustomerOrderKeys);
        var (orders, order) = await SentPfi(matched, other);
        Assert.True((await orders.RecordCustomerPo(order, await MatchingPo(matched, order, 4))).IsSuccess);
        Assert.Equal("AllocateProductionOrder.Locked", (await CommercialTransactionService.EditingProblem(matched, other.BetaList)).Code);
    }

    private sealed class Mail(bool configured = true, bool fails = false) : APP.Services.Email.IEmailService, APP.Services.Pdf.IPdfService
    {
        public List<(string To, string Subject, string Body, List<string> Files)> Sent { get; } = [];
        public List<string> Pages { get; } = [];
        public bool IsConfigured => configured;
        public void SendMail(string name, string to, string subject, string body, List<(byte[] fileContent, string fileName, string fileType)> attachments)
        {
            if (fails) throw new InvalidOperationException("SMTP refused");
            Sent.Add((to, subject, body, attachments.Select(file => file.fileName).ToList()));
        }
        public void ProcessNotificationData(DOMAIN.Entities.Notifications.NotificationDto data) { }
        public byte[] GeneratePdfFromHtml(string html) { Pages.Add(html); return [1]; }
    }

    [Fact]
    public async Task The_email_carries_the_PFI_and_packing_lists_and_never_the_invoice()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); await OneDepartment(context);
        var service = Service(context);
        var id = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList] })).Value.Id;
        await service.GeneratePfi(id, new() { Version = 0 }); await service.GenerateInvoice(id, new() { Version = 1 });
        await ApproveDocuments(context, service, id, 2);
        SendCommercialTransactionPfiRequest To(string address) => new() { Version = 3, ByEmail = true, Email = address, Message = "As discussed" };
        CommercialTransactionService With(Mail mail) => new(context, null, mail, mail);
        Assert.Equal("CommercialTransaction.Email", (await With(new Mail()).SendPfi(id, To("not an address"))).Error.Code);
        Assert.Equal("CommercialTransaction.EmailSetup", (await With(new Mail(configured: false)).SendPfi(id, To("buyer@example.test"))).Error.Code);
        Assert.Equal("CommercialTransaction.EmailFailed", (await With(new Mail(fails: true)).SendPfi(id, To("buyer@example.test"))).Error.Code);
        Assert.Equal(CommercialTransactionStatus.Documented, (await service.Get(id)).Value.Status);

        var mail = new Mail();
        var sent = await With(mail).SendPfi(id, To("buyer@example.test"));
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Description : null);
        var message = Assert.Single(mail.Sent);
        Assert.Equal(("buyer@example.test", 3), (message.To, message.Files.Count));
        Assert.Equal($"PFI-ENT-B-{Stamp(1)}.pdf", message.Files[0]);
        Assert.Contains("Packing list PL-BETA.pdf", message.Files); Assert.Contains("Packing list PL-SYRUP.pdf", message.Files);
        Assert.Contains("As discussed", message.Body);
        Assert.All(mail.Pages.Append(message.Body), text => Assert.DoesNotContain("INV.NO.", text));
        Assert.Contains(mail.Pages, page => page.Contains("B-001") && !page.Contains("GH₵"));
        var detail = (await service.Get(id)).Value;
        Assert.Equal((CommercialTransactionStatus.PfiSent, "buyer@example.test"), (detail.Status, detail.PfiSentTo));
    }

    private static async Task<Guid> OfOneList(CommercialTransactionService service, Guid list) =>
        (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [list] })).Value.Id;

    [Fact]
    public async Task An_invoice_takes_its_own_PFIs_number_whatever_order_they_are_made_in()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); var service = Service(context);
        var first = await OfOneList(service, data.BetaList); var second = await OfOneList(service, data.SyrupList);
        await service.GeneratePfi(first, new() { Version = 0 }); await service.GeneratePfi(second, new() { Version = 0 });
        Assert.Equal($"ENT/NL/{Stamp(2)}", (await service.GenerateInvoice(second, new() { Version = 1 })).Value.Code);
        Assert.Equal($"ENT/B/{Stamp(1)}", (await service.GenerateInvoice(first, new() { Version = 1 })).Value.Code);
    }

    [Fact]
    public async Task An_invoice_number_already_given_is_not_given_again()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); var service = Service(context);
        var first = await OfOneList(service, data.BetaList); var second = await OfOneList(service, data.SyrupList);
        var old = await context.CommercialTransactions.SingleAsync(item => item.Id == first); old.PfiCode = $"ENT/B/{Stamp(5)}"; old.InvoiceCode = "0004";
        await context.SaveChangesAsync();
        Assert.Equal($"ENT/NL/{Stamp(6)}", (await service.GeneratePfi(second, new() { Version = 0 })).Value.Code);
        old.InvoiceCode = $"ENT/NL/{Stamp(6)}"; await context.SaveChangesAsync();
        Assert.Equal($"ENT/NL/{Stamp(7)}", (await service.GenerateInvoice(second, new() { Version = 1 })).Value.Code);
    }

    private sealed class At(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    [Fact]
    public async Task The_count_starts_again_from_001_each_January_and_a_December_PFI_keeps_its_number_on_its_invoice()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys);
        var december = new CommercialTransactionService(context, new At(new(2026, 12, 31, 23, 59, 0, TimeSpan.Zero)));
        var january = new CommercialTransactionService(context, new At(new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var first = await OfOneList(Service(context), data.BetaList); var second = await OfOneList(Service(context), data.SyrupList);
        var earlier = await context.CommercialTransactions.SingleAsync(item => item.Id == second); earlier.InvoiceCode = "ENT/NT/2351126"; await context.SaveChangesAsync();
        Assert.Equal("ENT/B/2361226", (await december.GeneratePfi(first, new() { Version = 0 })).Value.Code);
        Assert.Equal("ENT/NL/0010127", (await january.GeneratePfi(second, new() { Version = 0 })).Value.Code);
        Assert.Equal("ENT/B/2361226", (await january.GenerateInvoice(first, new() { Version = 1 })).Value.Code);
    }

    [Fact]
    public async Task Each_department_has_its_own_PFI_so_two_departments_are_never_consolidated_together()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); var service = Service(context);
        var refused = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList] });
        Assert.Equal("CommercialTransaction.OneDepartment", refused.Error.Code); Assert.Contains("Beta, Syrup", refused.Error.Description);
        Assert.Equal("CommercialTransaction.OneDepartment", (await service.Preview([data.BetaList, data.SyrupList])).Error.Code);
        Assert.Empty(await context.CommercialTransactions.ToListAsync());

        // One consolidated before the rule cannot be given a number either.
        var product = await context.Products.IgnoreQueryFilters().SingleAsync(item => item.Code == "CSY"); var own = product.DepartmentId;
        await OneDepartment(context);
        var id = (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList] })).Value.Id;
        product.DepartmentId = own; await context.SaveChangesAsync();
        Assert.Equal("CommercialTransaction.OneDepartment", (await service.GeneratePfi(id, new() { Version = 0 })).Error.Code);
    }

    [Theory]
    [InlineData(Division.BetaLactam, "Beta Lactam (Corquaye)", "B")] [InlineData(Division.BetaLactam, "Beta dry syrup", "B")]
    [InlineData(Division.NonBetaLactam, "Oral Solid-Tablet (Ben Botwe)", "NT")] [InlineData(Division.NonBetaLactam, "Ointment and Suppository (Appiagyei)", "NO")]
    [InlineData(Division.NonBetaLactam, "Oral Liquid-Syrup (Nyoagbe)", "NL")] [InlineData(Division.NonBetaLactam, "SYRUP", "NL")] [InlineData(Division.NonBetaLactam, "Stores", null)]
    public void A_departments_letters_follow_its_division_and_what_it_makes(Division division, string name, string letters) =>
        Assert.Equal(letters, CommercialTransactionService.DepartmentLetters(division, name));

    [Fact]
    public async Task A_department_whose_letters_are_not_known_stops_the_PFI_with_a_reason()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); var service = Service(context);
        var id = await OfOneList(service, data.SyrupList);
        (await context.Departments.SingleAsync(item => item.Code == "SYR")).Name = "Line 4"; await context.SaveChangesAsync();
        var refused = await service.GeneratePfi(id, new() { Version = 0 });
        Assert.Equal("CommercialTransaction.Department", refused.Error.Code); Assert.Contains("Line 4", refused.Error.Description);
        Assert.Null((await context.CommercialTransactions.AsNoTracking().SingleAsync(item => item.Id == id)).PfiCode);
    }

    [Theory]
    [InlineData("ENT/B/0120226", 12)] [InlineData("ENT/NL/0020126", 2)]
    [InlineData("ENT/NT/2351126", 235)] [InlineData("ENT/NT/10021126-R2", 1002)] [InlineData("ENT/NT/2351125", 0)] [InlineData("0005-R1", 0)] [InlineData("ENT/NT/", 0)] [InlineData(null, 0)]
    public void The_running_number_is_read_only_from_a_code_of_the_same_year(string code, int number) =>
        Assert.Equal(number, CommercialTransactionService.RunningNumber(code, 2026));

    [Fact]
    public async Task The_PFI_shows_shippers_loose_terms_and_the_managers_signature_and_no_internal_reference()
    {
        await using var context = Context(); var data = Seed(context, CustomerOrderKeys); var service = Service(context);
        (await context.ProductPackings.IgnoreQueryFilters().SingleAsync(item => item.Id == data.BetaPack)).PackPerShipper = 20;
        var customer = await context.Customers.SingleAsync(item => item.Id == data.Tobinco);
        customer.Address = "Spintex\nAccra"; customer.Phone = "0302000000"; customer.Email = "orders@example.test";
        customer.TermsOfPayment = context.Add(new DOMAIN.Entities.Base.TermsOfPayment { Id = Guid.NewGuid(), Name = "90 days", DueDays = 90 }).Entity;
        await context.SaveChangesAsync();
        var id = await OfOneList(service, data.BetaList);
        await service.GeneratePfi(id, new() { Version = 0 }); await service.GenerateInvoice(id, new() { Version = 1 });
        var waiting = (await service.Get(id)).Value;
        Assert.DoesNotContain(waiting.PfiSigners, signer => signer.Role == DOMAIN.Entities.Reviews.DocumentSignerRole.Approved);
        await ApproveDocuments(context, service, id, 2);
        var approverId = (await context.ApprovalActionLogs.SingleAsync(row => row.ModelId == id)).UserId;
        var manager = await context.Users.SingleAsync(user => user.Id == approverId);
        manager.Signature = "manager.png"; await context.SaveChangesAsync();

        var detail = (await service.Get(id)).Value;
        Assert.Equal((20m, "Within 90 days after date of invoice"), (detail.Lines[0].PacksPerShipper, detail.PaymentTerms));
        Assert.Equal("manager.png", detail.PfiSigners.Single(signer => signer.Role == DOMAIN.Entities.Reviews.DocumentSignerRole.Approved).Signature);
        Assert.Contains(detail.InvoiceSigners, signer => signer.Role == DOMAIN.Entities.Reviews.DocumentSignerRole.Approved);
        var sheet = CommercialDocuments.Proforma(detail, new Dictionary<string, string> { ["manager.png"] = "data:image/png;base64,AA==" });
        // 30 packs at 20 a shipper: one full shipper and 10 loose.
        Assert.Equal(["1", "10", "10 x 10", "30", "Amoxicillin 250mg"], sheet.Rows[0].Take(5).Select(cell => cell.Text));
        Assert.Equal("Total FOB", Assert.Single(sheet.Totals).Label);
        var page = sheet.RenderPage();
        foreach (var shown in new[] { $"PFI NO. ENT/B/{Stamp(1)}", "Spintex", "0302000000", "orders@example.test", detail.Code, "Terms of payment:", "Manager", "Auditor", "Head of Control", "data:image/png;base64,AA==" }) Assert.Contains(shown, page);
        foreach (var hidden in new[] { "PL-BETA", "Priced on", "B-001" }) Assert.DoesNotContain(hidden, page);
        // Mail clients block embedded images, so the email itself names the manager without the picture.
        Assert.DoesNotContain("data:image/png;base64,AA==", sheet.Render(""));
    }

    private sealed record Data(Guid Tobinco, Guid Cedi, Guid Dollar, Guid BetaProduct, Guid BetaPack, Guid SyrupPack,
        Guid BetaList, Guid SyrupList, Guid Agreement, Guid Revision, Guid Order);

    /// <summary>Moves the syrup to the beta department, for tests that consolidate both lists.</summary>
    private static async Task OneDepartment(ApplicationDbContext context)
    {
        (await context.Products.IgnoreQueryFilters().SingleAsync(item => item.Code == "CSY")).DepartmentId = (await context.Departments.SingleAsync(item => item.Code == "BETA")).Id;
        await context.SaveChangesAsync();
    }

    private static Data Seed(ApplicationDbContext context, params string[] keys)
    {
        var cedi = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GH₵", IsBaseCurrency = true };
        var dollar = new Currency { Id = Guid.NewGuid(), Name = "US Dollar", Symbol = "$" };
        var tobinco = new Customer { Id = Guid.NewGuid(), Name = "Tobinco" };
        var beta = new Department { Id = Guid.NewGuid(), Name = "Beta", Code = "BETA" };
        var syrup = new Department { Id = Guid.NewGuid(), Name = "Syrup", Code = "SYR", Division = Division.NonBetaLactam };
        var betaProduct = new Product { Id = Guid.NewGuid(), Name = "Amoxicillin 250mg", Code = "AMX", DepartmentId = beta.Id, Division = Division.BetaLactam,
            Prices = [new ProductPrices { Price = 1m, Date = DateTime.UtcNow.AddDays(-30) }] };
        var syrupProduct = new Product { Id = Guid.NewGuid(), Name = "Cough Syrup", Code = "CSY", DepartmentId = syrup.Id, Division = Division.NonBetaLactam,
            Prices = [new ProductPrices { Price = 1m, Date = DateTime.UtcNow.AddDays(-30) }] };
        var betaPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = betaProduct.Id, Name = "10 x 10" };
        var syrupPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = syrupProduct.Id, Name = "100 ml" };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "CO-1", CustomerId = tobinco.Id };
        var agreement = new CustomerPricingAgreement { Id = Guid.NewGuid(), CustomerId = tobinco.Id, ProductId = betaProduct.Id, ProductPackingId = betaPack.Id,
            AgreedPrice = 12m, CurrencyId = dollar.Id, EffectiveFrom = DateTime.UtcNow.AddDays(-10) };
        var revision = new CostingPriceList { Id = Guid.NewGuid(), Division = null, RevisionNumber = 1, DocumentNumber = "FIN/PL/001",
            EffectiveFrom = DateTime.UtcNow.AddDays(-5), ApprovedAt = DateTime.UtcNow.AddDays(-5), Status = CostingPriceListStatus.Approved,
            Lines = [new CostingPriceListLine { Id = Guid.NewGuid(), ProductId = syrupProduct.Id, ProductPackingId = syrupPack.Id, Price = 5m, CurrencyId = cedi.Id, PriceUoM = "pack" },
                new CostingPriceListLine { Id = Guid.NewGuid(), ProductId = betaProduct.Id, ProductPackingId = betaPack.Id, Price = 9m, CurrencyId = cedi.Id, PriceUoM = "pack" }] };
        context.AddRange(cedi, dollar, tobinco, beta, syrup, betaProduct, syrupProduct, betaPack, syrupPack, order, agreement, revision);
        var data = new Data(tobinco.Id, cedi.Id, dollar.Id, betaProduct.Id, betaPack.Id, syrupPack.Id, Guid.Empty, Guid.Empty, agreement.Id, revision.Id, order.Id);
        var betaList = Allocation(context, data, "PL-BETA", product: betaProduct.Id, pack: betaPack.Id, batches: [("B-002", 20, 60), ("B-001", 10, 30)]);
        var syrupList = Allocation(context, data, "PL-SYRUP", product: syrupProduct.Id, pack: syrupPack.Id, batches: [("S-001", 18, 90)]);
        var actor = new User { Id = ActorId, UserName = "costing", FirstName = "Costing", LastName = "Officer" };
        var role = new Role { Id = Guid.NewGuid(), Name = "Costing" };
        context.AddRange(actor, role); context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.Id, RoleId = role.Id });
        var index = 0;
        foreach (var key in keys.Length > 0 ? keys : [PermissionKeys.CanViewCommercialTransactions, PermissionKeys.CanCreateCommercialTransaction, PermissionKeys.CanCancelCommercialTransaction])
        {
            context.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = ++index, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            context.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = index, Key = key, Type = "Edit" });
        }
        context.SaveChanges();
        return data with { BetaList = betaList.Id, SyrupList = syrupList.Id };
    }

    private static AllocateProductionOrder Allocation(ApplicationDbContext context, Data data, string code, bool approved = true,
        Guid? product = null, Guid? pack = null, (string Batch, decimal Packs, int Days)[] batches = null)
    {
        product ??= data.BetaProduct; pack ??= data.BetaPack;
        var list = new AllocateProductionOrder
        {
            Id = Guid.NewGuid(), Code = code, ProductionOrderId = data.Order, Approved = approved, CreatedAt = DateTime.UtcNow, SubmittedAt = DateTime.UtcNow,
            Products = [new AllocateProductionOrderProduct
            {
                ProductId = product.Value, ProductPackingId = pack,
                FulfilledQuantities = (batches ?? [("B-009", 5, 40)]).Select(batch =>
                {
                    var record = new BatchManufacturingRecord { Id = Guid.NewGuid(), BatchNumber = batch.Batch,
                        ManufacturingDate = DateTime.UtcNow.AddDays(-10), ExpiryDate = DateTime.UtcNow.AddDays(batch.Days) };
                    var note = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = record.Id, BatchManufacturingRecord = record };
                    context.AddRange(record, note);
                    return new AllocateProductQuantity { FinishedGoodsTransferNoteId = note.Id, Quantity = batch.Packs };
                }).ToList(),
            }],
        };
        context.AllocateProductionOrders.Add(list);
        return list;
    }

    private static CommercialTransactionService Service(ApplicationDbContext context) => new(context);

    /// <summary>The running number with this month and year behind it, as PFI and invoice numbers end.</summary>
    private static string Stamp(int number) => $"{number:000}{DateTime.UtcNow:MMyy}";

    private static ApplicationDbContext Context() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new CurrentUser());

    private sealed class CurrentUser : ICurrentUserService
    {
        public Guid? UserId => ActorId;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
