using SHARED.Services.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using APP.Services.Reviews;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Shipping;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Reviews;

/// <summary>A printed line carries a name only when the record holds the person who acted.</summary>
public sealed class DocumentSignersTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private readonly ApplicationDbContext db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());

    private async Task<Guid> Person(string first, string signature = null, bool left = false)
    {
        var user = new User { Id = Guid.NewGuid(), UserName = first, FirstName = first, LastName = "Mensah", Signature = signature, DeletedAt = left ? Now : null };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static DocumentSignerDto Line(IEnumerable<DocumentSignerDto> signers, DocumentSignerRole role) => signers.SingleOrDefault(item => item.Role == role);

    [Fact]
    public async Task A_transfer_note_names_its_receiver_only_once_received_and_keeps_people_who_left()
    {
        var note = new FinishedGoodsTransferNote { CreatedById = await Person("Ama", "ama.png", left: true), CreatedAt = Now, AcceptedById = await Person("Kofi"), AcceptedAt = Now };
        var waiting = await DocumentSigners.Of(db, note);
        Assert.Equal("ama.png", Assert.Single(waiting).Signature);
        Assert.Equal("Ama Mensah", waiting[0].Name);

        note.IsApproved = true;
        var received = Line(await DocumentSigners.Of(db, note), DocumentSignerRole.Received);
        Assert.Equal("Kofi Mensah", received.Name);
        Assert.Null(received.Signature);
        Assert.Equal(Now, received.SignedAt);
    }

    [Fact]
    public async Task A_shipment_document_is_signed_by_its_last_approver_after_approval()
    {
        Guid maker = await Person("Ama"), first = await Person("Esi"), last = await Person("Yaw", "yaw.png");
        var document = new ShipmentDocument { Id = Guid.NewGuid(), CreatedById = maker, CreatedAt = Now };
        db.ShipmentDocumentApprovals.AddRange(
            new() { ShipmentDocumentId = document.Id, Order = 2, Status = ApprovalStatus.Approved, ApprovedById = last, ApprovalTime = Now },
            new() { ShipmentDocumentId = document.Id, Order = 1, Status = ApprovalStatus.Approved, ApprovedById = first, ApprovalTime = Now },
            new() { ShipmentDocumentId = Guid.NewGuid(), Order = 9, Status = ApprovalStatus.Approved, ApprovedById = first, ApprovalTime = Now });
        await db.SaveChangesAsync();
        Assert.Null(Line(await DocumentSigners.Of(db, document), DocumentSignerRole.Approved));

        document.Approved = true;
        Assert.Equal("yaw.png", Line(await DocumentSigners.Of(db, document), DocumentSignerRole.Approved).Signature);
    }

    [Fact]
    public async Task A_product_check_does_not_cover_a_later_bill_of_materials()
    {
        Guid maker = await Person("Ama"), checker = await Person("Esi");
        var product = new Product { IsVerified = true, VerifiedById = checker, VerifiedAt = Now, BillOfMaterials = [
            new() { IsActive = false, Version = 3, CreatedById = checker, CreatedAt = Now.AddDays(2) },
            new() { IsActive = true, Version = 1, CreatedById = maker, CreatedAt = Now.AddDays(-1) }] };
        var signers = await DocumentSigners.Of(db, product);
        Assert.Equal("Ama Mensah", Line(signers, DocumentSignerRole.Prepared).Name);
        Assert.Equal("Esi Mensah", Line(signers, DocumentSignerRole.Checked).Name);

        product.BillOfMaterials[1].CreatedAt = Now.AddDays(1);
        Assert.Null(Line(await DocumentSigners.Of(db, product), DocumentSignerRole.Checked));
    }

    [Fact]
    public async Task A_goods_received_note_names_a_checker_only_when_one_person_checked_every_batch()
    {
        Guid receiver = await Person("Ama"), checker = await Person("Esi"), other = await Person("Yaw");
        MaterialBatch Checked(Guid by) => new() { Checklist = new Checklist { CreatedById = by, CreatedAt = Now, CheckedAt = Now } };
        var grn = new Grn { CreatedById = receiver, CreatedAt = Now, MaterialBatches = [Checked(checker), Checked(checker)] };
        Assert.Equal("Esi Mensah", Line(await DocumentSigners.Of(db, grn), DocumentSignerRole.Checked).Name);

        grn.MaterialBatches.Add(new MaterialBatch());
        Assert.Null(Line(await DocumentSigners.Of(db, grn), DocumentSignerRole.Checked));

        grn.MaterialBatches = [Checked(checker), Checked(other)];
        var signers = await DocumentSigners.Of(db, grn);
        Assert.Null(Line(signers, DocumentSignerRole.Checked));
        Assert.Equal("Ama Mensah", Line(signers, DocumentSignerRole.Received).Name);
    }

    [Fact]
    public async Task A_recall_line_waits_for_every_recovery_to_be_decided_and_for_closure()
    {
        Guid maker = await Person("Ama"), qa = await Person("Esi", "esi.png");
        var recall = new FinishedGoodsRecall { CreatedById = maker, CreatedAt = Now, ClosedById = qa, Recoveries = [
            new() { Disposed = true, DisposedById = qa, DisposedAt = Now }, new() { Disposed = false }] };
        Assert.Equal(DocumentSignerRole.Prepared, Assert.Single(await DocumentSigners.Of(db, recall)).Role);

        (recall.Recoveries[1].Disposed, recall.Recoveries[1].DisposedById, recall.Closed) = (true, qa, true);
        var signers = await DocumentSigners.Of(db, recall);
        Assert.Equal("esi.png", Line(signers, DocumentSignerRole.Disposition).Signature);
        Assert.Equal("esi.png", Line(signers, DocumentSignerRole.Closed).Signature);
    }

    [Fact]
    public async Task An_author_signs_a_research_document_by_submitting_it()
    {
        var document = new RndDocument { AuthorId = await Person("Ama", "ama.png") };
        Assert.Empty(await DocumentSigners.Of(db, document));
        document.SubmittedAt = Now;
        Assert.Equal("ama.png", Assert.Single(await DocumentSigners.Of(db, document)).Signature);
    }

    [Fact]
    public async Task Each_waybill_on_a_page_gets_its_own_signers_and_the_customers_receiver_has_a_name_only()
    {
        Guid issuer = await Person("Ama", "ama.png"), dispatcher = await Person("Esi", "esi.png");
        var sent = new ShipmentWaybill { Id = Guid.NewGuid(), Code = "WB-1", IssuedById = issuer, IssuedAt = Now, DispatchedById = dispatcher, DispatchedAt = Now, ReceivedBy = "Customer clerk", PodRecordedAt = Now };
        var waiting = new ShipmentWaybill { Id = Guid.NewGuid(), Code = "WB-2", IssuedById = issuer, IssuedAt = Now };
        db.ShipmentWaybills.AddRange(sent, waiting);
        await db.SaveChangesAsync();
        var signers = await DocumentSigners.OfWaybills(db, [sent.Id, waiting.Id]);
        Assert.Equal("esi.png", Line(signers[sent.Id], DocumentSignerRole.Dispatched).Signature);
        var receiver = Line(signers[sent.Id], DocumentSignerRole.Received);
        Assert.Equal("Customer clerk", receiver.Name);
        Assert.Null(receiver.Signature);
        Assert.Equal(DocumentSignerRole.Prepared, Assert.Single(signers[waiting.Id]).Role);
    }
}
