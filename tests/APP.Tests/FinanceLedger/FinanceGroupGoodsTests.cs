using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Materials.Batch;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Place = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

/// <summary>Goods bought from another company of the group, received and used by the ordinary store, quality control and production. All amounts are invented.</summary>
public abstract class FinanceGroupGoodsRules : FinanceDailyRules
{
    private protected async Task<T> Goods<T>(Func<FinanceGroupGoods, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private async Task<T> Dealings<T>(Func<FinanceDealings, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db), new(db))); }
    private async Task<T> Groups<T>(Func<FinanceGroups, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }

    private FinanceEventLot Made(string number, decimal quantity, string item) => new() { Key = "made:" + number, Number = number, ItemKey = item, ItemName = "Active ingredient", Unit = "kg", Quantity = quantity };

    /// <summary>A buyer whose daily work is connected and a seller of the same group, which made one batch at 6 a kilogram.</summary>
    private protected async Task<(Guid Buyer, Guid Seller)> Pair(string number = "RM-A", decimal quantity = 900, string item = null, bool invoice = false)
    {
        await Begin();
        var (buyer, seller) = (await Maker(), await Maker());
        var group = Good(await Groups(g => g.Create(new() { Name = "Group " + Guid.NewGuid().ToString("N")[..8], CurrencyId = Books.Dollar, ParentCompanyId = buyer, Date = First }, Books.Maker)));
        Good(await Groups(g => g.SetPeople(group, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        Good(await Groups(g => g.AddCompany(group, new() { CompanyId = seller }, Books.Maker)));
        var share = Good(await Groups(g => g.CreateChange(group, new() { CompanyId = seller, Date = First, Share = 100, Price = 0, PostInBooks = false, Reason = "Agreed" }, Books.Maker)));
        Good(await Groups(g => g.DecideChange(group, share, FinanceDecision.Approved, null, Books.Checker)));
        await Connect(buyer);
        var raw = Made("raw", 1_000, "material:input");
        await Say(Hand(seller, FinanceEventType.GoodsReceived, "in", First, quantity * 6, stock: new() { Lots = [raw] }), Hand(seller, FinanceEventType.QualityDecided, "ok", First, null, stock: new() { Lots = [raw] }),
            Hand(seller, FinanceEventType.BatchCharged, "use", First, null, stock: new() { Batch = Made(number, 0, item ?? $"material:{Factory.Material}"), Lots = [raw] }),
            Hand(seller, FinanceEventType.BatchCompleted, "done", First, null, stock: new() { Batch = Made(number, quantity, item ?? $"material:{Factory.Material}") }));
        // The store registers what comes from the group without a supplier invoice.
        if (!invoice) await Factory.Save("no invoice", async db => { foreach (var checklist in await db.Checklists.ToListAsync()) checklist.ShipmentInvoiceId = null; });
        return (buyer, seller);
    }

    private protected async Task<Guid> Buy(Guid buyer, Guid seller, decimal quantity, decimal price, string number = "RM-A", DateOnly? date = null)
    {
        Guid lot; await using (var db = Books.Open()) lot = await db.FinanceLots.Where(item => item.CompanyId == seller && item.Key == "made:" + number).Select(item => item.Id).SingleAsync();
        var id = Good(await Dealings(d => d.Create(seller, new() { RequestId = Guid.NewGuid(), Kind = FinanceDealingKind.Goods, OtherCompanyId = buyer, IsClaim = true, Date = date ?? First, Description = "Sale", CurrencyId = Books.Dollar, PriceBasis = FinanceDealingPriceBasis.CostPlusMargin,
            Lots = [new() { LotId = lot, Quantity = quantity, Amount = price }] }, Books.Maker)));
        Good(await Dealings(d => d.Approve(seller, id, new() { Version = 0 }, Books.Checker)));
        Good(await Dealings(d => d.Accept(buyer, id, new() { Version = 1 }, Books.Checker)));
        return id;
    }

    private protected async Task<FinanceGroupGoodsDto> Bought(Guid buyer) => Good(await Goods(g => g.List(buyer, false, null, 1, 20, Books.Maker))).Data.Single();
    private protected Task<Result<Guid>> Link(Guid buyer, Guid lot, Guid batch, string note = null, Guid? who = null) => Goods(g => g.Link(buyer, lot, new() { BatchId = batch, Note = note }, who ?? Books.Maker));

    /// <summary>Where the goods from the group are in the books of the buyer, and what they cost there.</summary>
    private protected async Task<Dictionary<Place, (decimal Quantity, decimal Cost)>> Held(Guid buyer)
    {
        await using var db = Books.Open();
        return (await db.FinanceStockMoves.Where(move => move.CompanyId == buyer && move.Lot.Key.StartsWith("group:")).Select(move => new { move.Place, move.Quantity, move.ActualCost }).ToListAsync())
            .GroupBy(move => move.Place).Select(group => (group.Key, Quantity: group.Sum(move => move.Quantity), Cost: group.Sum(move => move.ActualCost))).Where(item => item.Quantity != 0 || item.Cost != 0).ToDictionary(item => item.Key, item => (item.Quantity, item.Cost));
    }

    private protected async Task<bool> Knows(Guid company, Guid batch) { await using var db = Books.Open(); return await db.FinanceLots.AnyAsync(item => item.CompanyId == company && item.Key == $"batch:{batch}"); }

    private protected async Task Heard() { await On(First); await ReadAll(); }

    private async Task Reverse(Guid company, FinanceEventType type)
    {
        Guid entry; await using (var db = Books.Open()) entry = await db.FinanceEntries.Where(item => item.CompanyId == company && item.EventId != null && item.Event.Type == type && !db.FinanceEntries.Any(other => other.ReversesEntryId == item.Id)).Select(item => item.Id).SingleAsync();
        var made = Good(await Books.Ledger(l => l.Reverse(company, entry, new() { RequestId = Guid.NewGuid(), Date = Today, Reason = "Mistake" }, Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(company, made, Books.Checker)));
    }

    // ---- The rules ----

    /// <summary>The reason for all of this: before the link the goods never left quarantine.</summary>
    protected async Task Goods_from_the_group_leave_quarantine_once_the_received_batch_is_linked(bool first)
    {
        var (buyer, seller) = await Pair();
        await Buy(buyer, seller, 900, 7_200);
        await Factory.Receive(Factory.Good900);
        var goods = await Bought(buyer);
        Assert.Equal(("RM-A", 900m, 0m, 900m), (goods.Number, goods.Bought, goods.Linked, goods.InQuarantine));
        if (first) Good(await Link(buyer, goods.LotId, Factory.Good900));
        await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Factory.Use(450); await Heard();
        if (!first)
        {
            // Daily work was read before anyone linked it: a person is asked, and nothing is in the books.
            var asked = (await Kept()).Single(item => item.Kind == FinanceDailyKind.MaterialReceived);
            Assert.Equal(FinanceDailyStatus.NeedsPerson, asked.Status); Assert.Contains("Goods from the group", asked.Reason);
            Assert.Equal((900m, 7_200m), (await Held(buyer))[Place.QuarantineStock]);
            Good(await Link(buyer, goods.LotId, Factory.Good900)); await ReadAll();
        }
        Assert.False(await Knows(buyer, Factory.Good900));
        Assert.Equal((450m, 3_600m), Assert.Single(await Held(buyer), item => item.Key == Place.RawStock).Value);
        Assert.False((await Held(buyer)).ContainsKey(Place.QuarantineStock));
        Assert.All(await Kept(), item => Assert.True(item.Status is FinanceDailyStatus.Sent or FinanceDailyStatus.NoEntry, $"{item.Kind} {item.Status} {item.Reason}"));
        var balances = await Books.Balances(buyer, Today);
        Assert.Equal(3_600m, balances.Single(item => item.Key.Contains("rogress")).Value);
        goods = await Bought(buyer);
        Assert.Equal((900m, 0m, 1), (goods.Linked, goods.InQuarantine, goods.Links.Count));
        Assert.Empty(Good(await Goods(g => g.List(buyer, true, null, 1, 20, Books.Maker))).Data);
        // What is counted later, or rejected after all, is the same batch too.
        await Factory.Save("count", async db => (await db.MaterialBatches.SingleAsync(item => item.Id == Factory.Good900)).TotalQuantity -= 50); await Heard();
        Assert.Equal((400m, 3_200m), (await Held(buyer))[Place.RawStock]);
    }

    protected async Task Only_goods_that_can_be_the_same_are_linked()
    {
        var (buyer, seller) = await Pair(quantity: 900);
        await Buy(buyer, seller, 500, 4_000);
        await Factory.Receive(Factory.Good900, Factory.Bad100); await Heard();
        var lot = (await Bought(buyer)).LotId;
        var found = Good(await Goods(g => g.Received(buyer, lot, null, 1, 20, Books.Maker))).Data;
        Assert.Equal(["RM-A", "RM-B"], found.Select(item => item.BatchNumber));
        Assert.Contains("only 500", found[0].Refusal); Assert.Equal((false, true, (string)null), (found[0].NeedsNote, found[1].NeedsNote, found[1].Refusal));
        Refused(await Link(buyer, lot, Factory.Good900), "FinanceLedger.GroupGoodsQuantity");
        Refused(await Link(buyer, lot, Factory.Bad100), "FinanceLedger.Note");
        Refused(await Link(buyer, lot, Guid.NewGuid(), "x"), "FinanceLedger.GroupGoodsBatch");
        Refused(await Link(buyer, Guid.NewGuid(), Factory.Bad100, "x"), "FinanceLedger.GroupGoods");
        // The seller's own batch is not goods it bought.
        Guid own; await using (var db = Books.Open()) own = await db.FinanceLots.Where(item => item.CompanyId == seller && item.Key == "made:RM-A").Select(item => item.Id).SingleAsync();
        Refused(await Link(seller, own, Factory.Bad100, "x"), "FinanceLedger.GroupGoods");
        Good(await Link(buyer, lot, Factory.Bad100, "The label shows both numbers"));
        Refused(await Link(buyer, lot, Factory.Bad100, "x"), "FinanceLedger.GroupGoodsLinked");
        // A second dealing with the same batch makes room for the rest.
        await Buy(buyer, seller, 400, 3_200);
        Refused(await Link(buyer, lot, Factory.Good900), "FinanceLedger.GroupGoodsQuantity");
        var goods = await Bought(buyer); Assert.Equal((900m, 100m), (goods.Bought, goods.Linked));

        (buyer, seller) = await Pair(item: $"material:{Guid.NewGuid()}");
        await Buy(buyer, seller, 900, 7_200); await Factory.Receive(Factory.Good900); await Heard();
        Refused(await Link(buyer, (await Bought(buyer)).LotId, Factory.Good900, "Surely"), "FinanceLedger.GroupGoodsItem");
        // The seller knows it as a product, so a person says that it is this material.
        (buyer, seller) = await Pair(item: $"product:{Guid.NewGuid()}");
        await Buy(buyer, seller, 900, 7_200); await Factory.Receive(Factory.Good900); await Heard();
        Refused(await Link(buyer, (await Bought(buyer)).LotId, Factory.Good900), "FinanceLedger.Note");
        Good(await Link(buyer, (await Bought(buyer)).LotId, Factory.Good900, "Our ingredient, made by the sister company"));
    }

    /// <summary>Goods with a supplier invoice are in the books already, and must leave them before the dealing can stand for them.</summary>
    protected async Task Goods_are_never_in_the_books_twice()
    {
        var (buyer, seller) = await Pair(invoice: true);
        await Buy(buyer, seller, 900, 7_200);
        await Factory.Bill(); await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Heard();
        var lot = (await Bought(buyer)).LotId;
        Refused(await Link(buyer, lot, Factory.Good900), "FinanceLedger.GroupGoodsPosted");
        await Reverse(buyer, FinanceEventType.QualityDecided); await Reverse(buyer, FinanceEventType.GoodsReceived);
        Refused(await Link(buyer, lot, Factory.Good900), "FinanceLedger.GroupGoodsPosted");
        await Reverse(buyer, FinanceEventType.SupplierInvoiced);
        Good(await Link(buyer, lot, Factory.Good900));
        await using (var db = Books.Open()) Assert.False(await db.FinanceDailyFacts.AnyAsync(item => item.CompanyId == buyer && item.Kind == FinanceDailyKind.MaterialReceived && item.Status == FinanceDailyStatus.Sent));
        await ReadAll();
        Assert.Equal((900m, 7_200m), (await Held(buyer))[Place.RawStock]);
        // Only the dealing says what is owed and what the goods cost.
        var balances = await Books.Balances(buyer, Today);
        Assert.Equal([-7_200m, 7_200m], balances.Values.Order());
    }

    protected async Task A_wrong_link_is_undone_with_a_reason_and_can_be_made_again()
    {
        var (buyer, seller) = await Pair();
        await Buy(buyer, seller, 900, 7_200);
        await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Heard();
        var lot = (await Bought(buyer)).LotId;
        var link = Good(await Link(buyer, lot, Factory.Good900)); await ReadAll();
        Assert.Equal(900m, (await Held(buyer))[Place.RawStock].Quantity);
        Refused(await Goods(g => g.Undo(buyer, link, new() { Reason = " " }, Books.Maker)), "FinanceLedger.Reason");
        Refused(await Goods(g => g.Undo(seller, link, new() { Reason = "Wrong" }, Books.Maker)), "FinanceLedger.GroupGoodsLink");
        // The decision of quality control is posted, so it is reversed first.
        Refused(await Goods(g => g.Undo(buyer, link, new() { Reason = "Wrong" }, Books.Maker)), "FinanceLedger.GroupGoodsPosted");
        await Reverse(buyer, FinanceEventType.QualityDecided);
        Good(await Goods(g => g.Undo(buyer, link, new() { Reason = "Wrong" }, Books.Maker))); await ReadAll();
        Refused(await Goods(g => g.Undo(buyer, link, new() { Reason = "Wrong" }, Books.Maker)), "FinanceLedger.GroupGoodsUndone");
        Assert.Equal((900m, 7_200m), (await Held(buyer))[Place.QuarantineStock]);
        Assert.Equal(FinanceDailyStatus.NeedsPerson, (await Kept()).Single(item => item.Kind == FinanceDailyKind.MaterialReceived).Status);
        // Linked again, the same decision is posted again.
        Good(await Link(buyer, lot, Factory.Good900)); await ReadAll();
        await using (var db = Books.Open()) Assert.Equal([], await db.FinanceEvents.Where(item => item.CompanyId == buyer && item.Status == FinanceEventStatus.Waiting).Select(item => item.SourceKey + " " + item.WaitReason).ToListAsync());
        Assert.Equal((900m, 7_200m), (await Held(buyer))[Place.RawStock]);
        var goods = await Bought(buyer);
        Assert.Equal((900m, 2, "Wrong"), (goods.Linked, goods.Links.Count, goods.Links[0].UndoReason));
    }

    protected async Task Goods_received_before_the_dealing_count_from_its_day()
    {
        var (buyer, seller) = await Pair();
        await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Heard();
        await Buy(buyer, seller, 500, 4_000); await Buy(buyer, seller, 400, 3_200, date: Today);
        Good(await Link(buyer, (await Bought(buyer)).LotId, Factory.Good900)); await ReadAll();
        Assert.Equal((900m, 7_200m), (await Held(buyer))[Place.RawStock]);
        await using var db = Books.Open();
        Assert.Equal(Today, await db.FinanceEntries.Where(item => item.CompanyId == buyer && item.EventId != null && item.Event.Type == FinanceEventType.QualityDecided).Select(item => item.Date).SingleAsync());
    }

    protected async Task Rejected_goods_go_back_through_the_dealing()
    {
        var (buyer, seller) = await Pair();
        var dealing = await Buy(buyer, seller, 900, 7_200);
        await Factory.Receive(Factory.Good900); Good(await Link(buyer, (await Bought(buyer)).LotId, Factory.Good900));
        await Factory.Decide(Factory.Good900, BatchStatus.Rejected); await Heard();
        var decided = (await Kept()).Single(item => item.Kind == FinanceDailyKind.MaterialDecided);
        Assert.Equal(FinanceDailyStatus.NeedsPerson, decided.Status); Assert.Contains("cancel the dealing", decided.Reason);
        Assert.Equal(900m, (await Held(buyer))[Place.QuarantineStock].Quantity);
        Good(await Dealings(d => d.AskCancellation(buyer, dealing, new() { Version = 2, Date = Today, Reason = "Rejected" }, Books.Maker)));
        Good(await Dealings(d => d.AnswerCancellation(seller, dealing, new() { Version = 3, Agree = true }, Books.Checker)));
        Assert.Empty(await Held(buyer));
        Assert.Equal(0, (await Bought(buyer)).Bought);
    }

    protected async Task Every_action_needs_its_own_key_and_a_place_in_the_company()
    {
        var (buyer, seller) = await Pair();
        await Buy(buyer, seller, 900, 7_200); await Factory.Receive(Factory.Good900); await Heard();
        var lot = (await Bought(buyer)).LotId;
        async Task Needs(string key, Func<Guid, Task<Result<Guid>>> write)
        {
            var (without, with, stranger) = (await Books.Person([.. Keys.Where(item => item != key)]), await Books.Person(key), await Books.Person(key));
            Good(await Books.Setup(s => s.SetMembers(buyer, new() { UserIds = [Books.Maker, Books.Checker, without, with] }, Books.Maker)));
            Refused(await write(without), "FinanceLedger.Permission"); Assert.True((await write(stranger)).IsFailure); Good(await write(with));
        }
        await Needs(PermissionKeys.CanLinkFinanceGroupGoods, who => Link(buyer, lot, Factory.Good900, null, who));
        var link = (await Bought(buyer)).Links.Single().Id;
        await Needs(PermissionKeys.CanUndoFinanceGroupGoodsLink, who => Goods(g => g.Undo(buyer, link, new() { Reason = "Wrong" }, who)));
        var outside = await Books.Person(Keys);
        Refused(await Goods(g => g.List(buyer, false, null, 1, 20, outside)), "FinanceLedger.Company"); Refused(await Goods(g => g.Received(buyer, lot, null, 1, 20, outside)), "FinanceLedger.Company");
    }
}

[Collection(FinanceDailyCollection.Name)]
public class FinanceGroupGoodsTests : FinanceGroupGoodsRules
{
    public FinanceGroupGoodsTests() => Options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    [Theory, InlineData(true), InlineData(false)] public Task Quarantine(bool first) => Goods_from_the_group_leave_quarantine_once_the_received_batch_is_linked(first);
    [Fact] public Task Same() => Only_goods_that_can_be_the_same_are_linked();
    [Fact] public Task Twice() => Goods_are_never_in_the_books_twice();
    [Fact] public Task Undone() => A_wrong_link_is_undone_with_a_reason_and_can_be_made_again();
    [Fact] public Task Early() => Goods_received_before_the_dealing_count_from_its_day();
    [Fact] public Task Rejected() => Rejected_goods_go_back_through_the_dealing();
    [Fact] public Task Permissions() => Every_action_needs_its_own_key_and_a_place_in_the_company();

    [Fact]
    public void Every_endpoint_names_its_own_key()
    {
        var actions = typeof(FinanceGroupGoodsController).GetMethods().Where(item => item.DeclaringType == typeof(FinanceGroupGoodsController)).Select(item => Assert.Single(item.GetCustomAttributes<AuthorizeAttribute>()).Policy).ToList();
        Assert.Equal([PermissionKeys.CanLinkFinanceGroupGoods, PermissionKeys.CanUndoFinanceGroupGoodsLink, PermissionKeys.CanViewFinanceGroupGoods], actions.Distinct().Order());
        var catalog = PermissionUtils.GeneratePermissions().Select(item => item.Key).ToList();
        Assert.All(actions, item => Assert.Single(catalog, item));
    }
}

[Collection(FinanceDailyCollection.Name)]
public class FinanceGroupGoodsPostgresTests : FinanceGroupGoodsRules, IClassFixture<FinanceLedgerDatabase>
{
    public FinanceGroupGoodsPostgresTests(FinanceLedgerDatabase database) => Options = database.Options;

    [FinanceLedgerPostgresFact] public Task Quarantine_first() => Goods_from_the_group_leave_quarantine_once_the_received_batch_is_linked(true);
    [FinanceLedgerPostgresFact] public Task Quarantine_later() => Goods_from_the_group_leave_quarantine_once_the_received_batch_is_linked(false);
    [FinanceLedgerPostgresFact] public Task Same() => Only_goods_that_can_be_the_same_are_linked();
    [FinanceLedgerPostgresFact] public Task Twice() => Goods_are_never_in_the_books_twice();
    [FinanceLedgerPostgresFact] public Task Undone() => A_wrong_link_is_undone_with_a_reason_and_can_be_made_again();
    [FinanceLedgerPostgresFact] public Task Early() => Goods_received_before_the_dealing_count_from_its_day();
    [FinanceLedgerPostgresFact] public Task Rejected() => Rejected_goods_go_back_through_the_dealing();
    [FinanceLedgerPostgresFact] public Task Permissions() => Every_action_needs_its_own_key_and_a_place_in_the_company();

    [FinanceLedgerPostgresFact]
    public async Task A_practice_company_is_emptied_with_its_links()
    {
        var (buyer, seller) = await Pair();
        await Buy(buyer, seller, 900, 7_200); await Factory.Receive(Factory.Good900); Good(await Link(buyer, (await Bought(buyer)).LotId, Factory.Good900));
        await using var db = Books.Open();
        foreach (var area in Enum.GetValues<FinanceDailyArea>()) Good(await Daily(d => d.Switch(buyer, area, new() { On = false, Reason = "Practice is over" }, Books.Maker)));
        var group = await db.FinanceGroupCompanies.Where(item => item.CompanyId == buyer).Select(item => item.GroupId).SingleAsync();
        Good(await new FinanceGroups(db, Facts(db)).Delete(group, Books.Maker));
        Good(await new FinancePractice(db, Facts(db)).Reset(buyer, Books.Maker));
        Assert.False(await db.FinanceGroupGoodsLinks.AnyAsync(item => item.CompanyId == buyer));
    }

    [FinanceLedgerPostgresFact]
    public async Task The_database_itself_keeps_a_link()
    {
        var (buyer, seller) = await Pair();
        await Buy(buyer, seller, 900, 7_200); await Factory.Receive(Factory.Good900);
        var lot = (await Bought(buyer)).LotId;
        // Two people at once: one received batch is linked once.
        var both = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Link(buyer, lot, Factory.Good900)));
        var link = Assert.Single(both, item => item.IsSuccess).Value;
        async Task Stopped(string sql) { await using var db = Books.Open(); Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql))).SqlState); }
        await Stopped($"""UPDATE "FinanceGroupGoodsLinks" SET "Quantity" = 1 WHERE "Id" = '{link}'""");
        await Stopped($"""UPDATE "FinanceGroupGoodsLinks" SET "UndoneAt" = now(), "UndoneById" = '{Books.Maker}' WHERE "Id" = '{link}'""");
        await Stopped($"""DELETE FROM "FinanceGroupGoodsLinks" WHERE "Id" = '{link}'"""); await Stopped("""TRUNCATE "FinanceGroupGoodsLinks" """);
        await Stopped($"""INSERT INTO "FinanceGroupGoodsLinks" ("Id", "CompanyId", "LotId", "MaterialBatchId", "Quantity", "CreatedAt", "CreatedById") SELECT gen_random_uuid(), '{buyer}', "Id", '{Factory.Bad100}', 1, now(), '{Books.Maker}' FROM "FinanceLots" WHERE "CompanyId" = '{seller}' LIMIT 1""");
        Good(await Goods(g => g.Undo(buyer, link, new() { Reason = "Wrong" }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceGroupGoodsLinks" SET "UndoReason" = 'Other' WHERE "Id" = '{link}'""");
    }
}
