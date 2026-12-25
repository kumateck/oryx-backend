using System.Collections.Concurrent;
using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Services.Storage;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.ServiceProviders;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Kind = DOMAIN.Entities.FinanceLedger.FinanceExpenseKind;
using Status = DOMAIN.Entities.FinanceLedger.FinanceExpenseStatus;

namespace APP.Tests.FinanceLedger;

public class FinanceExpenseTests : FinanceExpenseRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Advance_story() => An_advance_that_is_spent_and_given_back_leaves_only_the_exchange_loss();
    [Fact] public Task Project_story() => A_project_becomes_an_asset_without_its_training();
    [Fact] public Task Draft() => A_claim_is_a_draft_that_only_its_maker_changes_and_sends();
    [Fact] public Task Own_work() => Nobody_approves_their_own_money_work_or_box();
    [Fact] public Task Twice() => A_receipt_claimed_twice_by_two_people_is_found();
    [Fact] public Task Limits() => Limits_old_costs_and_advances_warn_the_approver();
    [Fact] public Task Allowance() => A_travel_allowance_counts_the_days_at_the_amount_of_that_time();
    [Fact] public Task Owed() => What_an_advance_did_not_cover_is_owed_and_paid_like_a_bill();
    [Fact] public Task Petty_cash() => A_petty_cash_box_never_holds_less_than_nothing_and_every_difference_is_explained();
    [Fact] public Task Cash_by_day() => Cash_must_be_in_the_box_on_the_day_it_is_spent();
    [Fact] public Task Bill_once() => A_bill_is_entered_once_and_owed_to_its_supplier();
    [Fact] public Task Cost_centres() => Each_cost_brings_its_cost_centre_to_the_ledger();
    [Fact] public Task Paid_ahead() => A_cost_paid_ahead_becomes_an_expense_month_by_month_to_the_last_cent();
    [Fact] public Task Undo_an_end() => Undoing_the_end_of_a_prepaid_cost_starts_its_months_again();
    [Fact] public Task Undo_a_month() => A_month_that_is_taken_back_stops_the_plan_and_the_rest_can_be_ended();
    [Fact] public Task Reminder() => A_late_advance_reminds_once_in_each_period();
    [Fact] public Task By_hand() => An_entry_by_hand_shows_beside_the_records();
    [Fact] public Task Advance_rate() => A_company_chooses_the_rate_for_costs_from_an_advance();
    [Fact] public Task Asset_amount() => A_company_chooses_from_what_amount_it_keeps_an_asset();
    [Fact] public Task Never_an_asset() => A_company_chooses_which_costs_are_never_part_of_an_asset();
    [Fact] public Task Open_project() => A_project_that_was_already_open_brings_what_it_cost_before();
    [Fact] public Task Taxed_allowance() => An_allowance_says_whether_it_is_taxed_from_its_day();
    [Fact] public Task Rules_change() => Rules_change_with_a_second_person_and_count_from_their_day();
    [Fact] public Task Longest_times() => A_company_sets_its_longest_times();
    [Fact] public Task Allowance_by_level() => An_allowance_can_differ_by_staff_level();
    [Fact] public Task Keys_and_membership() => Each_action_needs_its_own_key_and_membership();
    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4)] public Task Any_order(int seed) => Any_order_of_work_equals_the_ledger_every_day(seed);

    [Fact]
    public async Task A_bill_above_the_price_agreed_in_its_memo_warns_the_approver()
    {
        var site = await Ready(); var memo = Guid.NewGuid();
        await using (var db = Books.Open())
        {
            var (order, provider, quotation) = (Guid.NewGuid(), new ServiceProvider { Id = Guid.NewGuid(), Name = "Service Seller", Email = "seller@example.test" }, Guid.NewGuid());
            db.AddRange(provider, new ServiceQuotation { Id = quotation, JobOrderId = order, ServiceProviderId = provider.Id, CurrencyId = Books.Dollar, QuotationNumber = "Q-1" },
                new ServiceMemo { Id = memo, MemoNumber = "SM-1", JobOrderId = order, ServiceQuotationId = quotation, ServiceProviderId = provider.Id, AgreedServiceCharge = 80, AgreedMaterialsCost = 20, Approved = true });
            await db.SaveChangesAsync();
        }
        Assert.Equal(100m, Assert.Single(Good(await Views(v => v.Memos(site.Id, null, Books.Maker)))).Agreed);
        async Task<List<FinanceExpenseWarningCode>> Billed(string number, decimal amount, Guid currency)
        {
            var bill = await Bill(site, number, Day(3, 1), currency, Cost(site, "Repairs and maintenance", amount, Day(3, 1), currency)); bill.ServiceMemoId = memo;
            var id = Good(await Send(site, Kind.ServiceBill, bill)); var found = (await See(site, id)).Warnings.Select(item => item.Code).ToList();
            Good(await Approve(site, id)); return found;
        }
        // Two bills that each fit, but come to more than was agreed together.
        Assert.DoesNotContain(FinanceExpenseWarningCode.AboveAgreedPrice, await Billed("M-1", 60, Books.Dollar)); Assert.Contains(FinanceExpenseWarningCode.AboveAgreedPrice, await Billed("M-2", 41, Books.Dollar));
        Assert.Contains(FinanceExpenseWarningCode.LimitNotChecked, await Billed("M-3", 1, Books.Cedi));
    }

    [Fact]
    public void Every_key_of_this_part_is_registered_once_and_guards_an_address()
    {
        Assert.Equal(56, Mine.Length);
        var known = PermissionUtils.GeneratePermissions().Select(item => item.Key).ToList();
        Assert.All(Mine, key => Assert.Single(known, item => item == key));
        var guards = new[] { typeof(FinanceExpensesController), typeof(FinancePettyCashController), typeof(FinanceServiceBillsController), typeof(FinanceProjectsController), typeof(FinanceExpenseSetupController) }
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)).Select(method => (Method: method, method.GetCustomAttribute<AuthorizeAttribute>()?.Policy)).ToList();
        Assert.All(guards, guard => { Assert.Contains(guard.Policy, Mine); Assert.Null(guard.Method.GetCustomAttribute<AllowAnonymousAttribute>()); });
        Assert.Equal(Mine.Except([PermissionKeys.CanApproveFinanceExpenseException]).Order(), guards.Select(guard => guard.Policy).Distinct().Order());
    }

    [Theory]
    [InlineData(1_000, 3, new[] { 333.33, 666.67, 1_000 })]
    [InlineData(0.02, 3, new[] { 0.01, 0.01, 0.02 })]
    [InlineData(100, 12, new[] { 8.33, 16.67, 25, 33.33, 41.67, 50, 58.33, 66.67, 75, 83.33, 91.67, 100 })]
    public void Months_add_up_to_the_whole_cost(double total, int months, double[] expected) =>
        Assert.Equal(expected.Select(item => (decimal)item), Enumerable.Range(1, months).Select(month => FinanceExpensePosting.PrepaidDue((decimal)total, months, month, 2)));
}

/// <summary>Receipts are private: only their own address opens them, and only for people who may see the document.</summary>
public class FinanceExpenseReceiptTests : FinanceExpenseRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    internal static IFormFile File(string text, string name = "lunch.exe") => File(System.Text.Encoding.Latin1.GetBytes(text), name);
    private static IFormFile File(byte[] bytes, string name) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = "text/html" };

    [Fact]
    public async Task The_content_decides_what_a_file_is()
    {
        var site = await Ready(); var store = new Store();
        async Task<Result<FinanceExpenseReceiptDto>> Add(IFormFile file) { await using var db = Books.Open(); return await new FinanceExpenseReceipts(db, store).Add(site.Id, file, Books.Maker); }
        var pdf = Good(await Add(File("%PDF-1.7 x"))); Assert.Equal(("lunch.pdf", "application/pdf", 10L), (pdf.Name, pdf.ContentType, pdf.Size));
        Assert.Equal("image/jpeg", Good(await Add(File("\u00FF\u00D8\u00FFx", "../../a.pdf"))).ContentType);
        Assert.Equal("image/png", Good(await Add(File("\u0089PNG\r\n\u001a\nx"))).ContentType);
        Assert.Equal("image/webp", Good(await Add(File("RIFF1234WEBPx"))).ContentType);
        Assert.Equal("image/heic", Good(await Add(File("1234ftypheicx"))).ContentType);
        Assert.Equal(5, store.Files.Count);
        foreach (var bad in new[] { File("<html>", "a.pdf"), File("MZ", "a.jpg"), File("", "a.pdf"), File(new byte[FinanceExpenseReceipts.Largest + 1], "a.pdf") }) Refused(await Add(bad), "FinanceLedger.Receipt");
        store.Broken = true; Refused(await Add(File("%PDF-1.7 x")), "FinanceLedger.Receipt");
        await using var read = Books.Open(); var kept = await read.FinanceExpenseReceipts.ToListAsync();
        Assert.Equal(5, kept.Count); Assert.All(kept, item => Assert.Equal(64, item.Fingerprint.Length)); Assert.All(kept, item => Assert.DoesNotContain("/", item.Name));
    }

    [Fact]
    public async Task Only_the_right_people_open_a_receipt()
    {
        var site = await Ready(); var store = new Store();
        async Task<Result> Open(Guid who, Guid receipt, Guid? company = null) { await using var db = Books.Open(); return await new FinanceExpenseReceipts(db, store).Open(company ?? site.Id, receipt, who); }
        string[] few = [PermissionKeys.CanViewFinanceExpenseReceipt, PermissionKeys.CanViewOwnFinanceExpenses];
        var (owner, colleague, clerk, buyer) = (await Books.Person(few), await Books.Person(few), await Books.Person([.. few, PermissionKeys.CanViewFinanceExpenseClaims]), await Books.Person([.. few, PermissionKeys.CanViewFinanceServiceBills]));
        Good(await Books.Setup(s => s.SetMembers(site.Id, new() { UserIds = [Books.Maker, Books.Checker, owner, colleague, clerk, buyer] }, Books.Maker)));
        var employee = await Worker("Owner", owner);
        Guid receipt; await using (var db = Books.Open()) receipt = Good(await new FinanceExpenseReceipts(db, store).Add(site.Id, File("%PDF-1"), Books.Maker)).Id;
        foreach (var other in new[] { owner, colleague, clerk, buyer }) Refused(Shown(await Open(other, receipt)), "FinanceLedger.Receipt");
        var request = Ask(null, Cost(site, "Hotel", 1, Day(3, 2), Books.Dollar)); (request.EmployeeId, request.Lines[0].ReceiptId) = (employee, receipt); await Claim(site, request);
        foreach (var may in new[] { Books.Maker, owner, clerk }) Assert.True((await Open(may, receipt)).IsSuccess);
        foreach (var other in new[] { colleague, buyer }) Refused(Shown(await Open(other, receipt)), "FinanceLedger.Receipt");
        Refused(Shown(await Open(await Books.Person(Keys), receipt)), "FinanceLedger.Company");
        Refused(Shown(await Open(Books.Maker, receipt, await Company("trading", Books.Dollar))), "FinanceLedger.Receipt");
    }

    private static Result<Guid> Shown(Result result) => result.IsSuccess ? Guid.Empty : result.Errors[0];

    [Theory, InlineData("financereceipts"), InlineData("FinanceReceipts")]
    public async Task The_general_file_addresses_refuse_receipts(string bucket)
    {
        var files = new FileController(null!, null!);
        Assert.IsType<ForbidHttpResult>(await files.UploadFile(bucket, Guid.NewGuid(), "a", null!));
        Assert.IsType<ForbidHttpResult>(await files.UploadFile(bucket, Guid.NewGuid(), null!));
        Assert.IsType<ForbidHttpResult>(await files.GetImage(bucket, Guid.NewGuid(), "a"));
        Assert.IsType<ForbidHttpResult>(await files.GetImage(bucket, "a"));
    }

    private sealed class Store : IBlobStorageService
    {
        public readonly ConcurrentDictionary<string, byte[]> Files = []; public bool Broken;
        public async Task<Result> UploadBlobAsync(string bucketName, IFormFile file, string objectName, string previousObjectName = null)
        {
            if (Broken) return Error.Failure("Store", "Down");
            Assert.Equal(FinanceExpenseReceipt.Bucket, bucketName); Assert.NotEqual("text/html", file.ContentType);
            using var copy = new MemoryStream(); await file.CopyToAsync(copy); Files[objectName] = copy.ToArray(); return Result.Success();
        }
        public Task<Result<(Stream Stream, string ContentType, string Name)>> GetBlobAsync(string bucketName, string objectName) => Task.FromResult<Result<(Stream, string, string)>>((new MemoryStream(Files[objectName]), "text/html", "x"));
        public Result UploadBlob(string bucketName, IFormFile file, string objectName, string previousObjectName = null) => throw new NotSupportedException();
        public Task<Result<bool>> BlobExistsAsync(string bucketName, string objectName) => throw new NotSupportedException();
        public Task<Result<(Stream Stream, string ContentType, string Name)>> GetBlobAsync(string bucketName, string modelId, string reference) => throw new NotSupportedException();
        public Task<Result> UploadChunkAsync(string bucketName, IFormFile chunk, string objectName, int chunkIndex) => throw new NotSupportedException();
        public Task<Result> CombineChunksAsync(string bucketName, string objectName, int totalChunks) => throw new NotSupportedException();
    }
}

/// <summary>The same rules on real PostgreSQL, and those only a real database can show.</summary>
public class FinanceExpensePostgresTests(FinanceLedgerDatabase database) : FinanceExpenseRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Advance_story() => Run(An_advance_that_is_spent_and_given_back_leaves_only_the_exchange_loss);
    [FinanceLedgerPostgresFact] public Task Project_story() => Run(A_project_becomes_an_asset_without_its_training);
    [FinanceLedgerPostgresFact] public Task Draft() => Run(A_claim_is_a_draft_that_only_its_maker_changes_and_sends);
    [FinanceLedgerPostgresFact] public Task Own_work() => Run(Nobody_approves_their_own_money_work_or_box);
    [FinanceLedgerPostgresFact] public Task Twice() => Run(A_receipt_claimed_twice_by_two_people_is_found);
    [FinanceLedgerPostgresFact] public Task Limits() => Run(Limits_old_costs_and_advances_warn_the_approver);
    [FinanceLedgerPostgresFact] public Task Allowance() => Run(A_travel_allowance_counts_the_days_at_the_amount_of_that_time);
    [FinanceLedgerPostgresFact] public Task Owed() => Run(What_an_advance_did_not_cover_is_owed_and_paid_like_a_bill);
    [FinanceLedgerPostgresFact] public Task Petty_cash() => Run(A_petty_cash_box_never_holds_less_than_nothing_and_every_difference_is_explained);
    [FinanceLedgerPostgresFact] public Task Cash_by_day() => Run(Cash_must_be_in_the_box_on_the_day_it_is_spent);
    [FinanceLedgerPostgresFact] public Task Bill_once() => Run(A_bill_is_entered_once_and_owed_to_its_supplier);
    [FinanceLedgerPostgresFact] public Task Cost_centres() => Run(Each_cost_brings_its_cost_centre_to_the_ledger);
    [FinanceLedgerPostgresFact] public Task Paid_ahead() => Run(A_cost_paid_ahead_becomes_an_expense_month_by_month_to_the_last_cent);
    [FinanceLedgerPostgresFact] public Task Undo_an_end() => Run(Undoing_the_end_of_a_prepaid_cost_starts_its_months_again);
    [FinanceLedgerPostgresFact] public Task Undo_a_month() => Run(A_month_that_is_taken_back_stops_the_plan_and_the_rest_can_be_ended);
    [FinanceLedgerPostgresFact] public Task Reminder() => Run(A_late_advance_reminds_once_in_each_period);
    [FinanceLedgerPostgresFact] public Task By_hand() => Run(An_entry_by_hand_shows_beside_the_records);
    [FinanceLedgerPostgresFact] public Task Advance_rate() => Run(A_company_chooses_the_rate_for_costs_from_an_advance);
    [FinanceLedgerPostgresFact] public Task Asset_amount() => Run(A_company_chooses_from_what_amount_it_keeps_an_asset);
    [FinanceLedgerPostgresFact] public Task Never_an_asset() => Run(A_company_chooses_which_costs_are_never_part_of_an_asset);
    [FinanceLedgerPostgresFact] public Task Open_project() => Run(A_project_that_was_already_open_brings_what_it_cost_before);
    [FinanceLedgerPostgresFact] public Task Taxed_allowance() => Run(An_allowance_says_whether_it_is_taxed_from_its_day);
    [FinanceLedgerPostgresFact] public Task Rules_change() => Run(Rules_change_with_a_second_person_and_count_from_their_day);
    [FinanceLedgerPostgresFact] public Task Longest_times() => Run(A_company_sets_its_longest_times);
    [FinanceLedgerPostgresFact] public Task Allowance_by_level() => Run(An_allowance_can_differ_by_staff_level);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Each_action_needs_its_own_key_and_membership);
    [FinanceLedgerPostgresFact] public Task Any_order() => Run(() => Any_order_of_work_equals_the_ledger_every_day(20_260_109));

    private static async Task<int> Accepted(IEnumerable<Task<Result<Guid>>> attempts) => (await Task.WhenAll(attempts)).Count(answer => answer.IsSuccess);

    [FinanceLedgerPostgresFact]
    public Task Attempts_at_the_same_moment_count_once() => Run(async () =>
    {
        var site = await Ready();
        // One form sent ten times.
        var form = Ask(null, Cost(site, "Hotel", 10, Day(3, 2), Books.Dollar));
        var made = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Send(site, Kind.Claim, form))); Assert.Single(made.Select(Good).Distinct());
        // Different forms get different numbers.
        var others = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Send(site, Kind.Claim, Ask(null, Cost(site, "Hotel", 10, Day(3, 2), Books.Dollar)))));
        Assert.All(others, item => Good(item)); await using (var db = Books.Open()) Assert.Equal(Enumerable.Range(1, 11), await db.FinanceExpenseDocuments.Where(item => item.CompanyId == site.Id).OrderBy(item => item.Number).Select(item => item.Number).ToListAsync());

        Good(await Do(e => e.Submit(site.Id, made[0].Value, Books.Maker)));
        // Approving, rejecting and taking back: only one of them wins.
        Assert.Equal(1, await Accepted([.. Enumerable.Range(0, 6).Select(_ => Approve(site, made[0].Value)), Do(e => e.Reject(site.Id, made[0].Value, Every, new() { Reason = "X" }, Books.Checker)), Do(e => e.Withdraw(site.Id, made[0].Value, Books.Maker))]));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAll()));
        await using (var db = Books.Open()) Assert.True(await db.FinanceEntries.CountAsync(item => item.CompanyId == site.Id) <= 1);

        var advance = Good(await Send(site, Kind.Advance, new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = Day(3, 1), Amount = 100, CurrencyId = Books.Dollar })); Good(await Approve(site, advance));
        Assert.Equal(1, await Accepted(Enumerable.Range(0, 6).Select(_ => Do(e => e.Pay(site.Id, advance, new() { Date = Day(3, 1) }, Now, Books.Checker))))); await PostAll();
        // Ten returns of 30 from 100: three fit, whichever they are.
        Assert.Equal(3, await Accepted(Enumerable.Range(0, 10).Select(_ => Send(site, Kind.AdvanceReturn, Money(Day(3, 3), 30, advance: advance)))));
        // Two claims use the last of it at once: the advance is never used twice.
        var claims = new List<Guid>();
        for (var i = 0; i < 4; i++) { var wants = Ask(null, Cost(site, "Hotel", 40, Day(3, 4), Books.Dollar)); wants.AdvanceId = advance; claims.Add(await Claim(site, wants)); }
        Assert.Equal(4, await Accepted(claims.Select(item => Approve(site, item, Day(3, 5)))));
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostAll()));
        Assert.Equal((0m, -60m), (await Balance(site, "Advances to staff for expenses"), await Balance(site, "Owed to staff for expenses", Day(3, 5))));

        var box = await Box(site, 100, Books.Dollar);
        Assert.Equal(2, await Accepted(Enumerable.Range(0, 8).Select(_ => Send(site, Kind.PettyCashTopUp, Money(Day(3, 1), 40, box)))));
        await using (var db = Books.Open()) foreach (var top in await db.FinanceExpenseDocuments.Where(item => item.BoxId == box).Select(item => item.Id).ToListAsync()) Good(await Approve(site, top)); await PostAll();
        Assert.Equal(2, await Accepted(Enumerable.Range(0, 8).Select(_ => Send(site, Kind.PettyCashVoucher, In(Ask(Day(3, 2), Cost(site, "Hotel", 35, Day(3, 2), Books.Dollar)), box)))));
        Assert.Equal(10m, (await Look(site, box)).InBox);

        await Bill(site, "FIRST", Day(3, 1), Books.Dollar); // Adds the supplier, so the attempts below only differ in the bill.
        Assert.Equal(1, await Accepted(Enumerable.Range(0, 6).Select(async _ => await Send(site, Kind.ServiceBill, await Bill(site, "SAME", Day(3, 1), Books.Dollar, Cost(site, "Rent", 9, Day(3, 1), Books.Dollar))))));
        var spread = await Bill(site, "YEAR", Day(3, 1), Books.Dollar, Cost(site, "Insurance", 100, Day(3, 1), Books.Dollar)); spread.Lines[0].SpreadMonths = 6; await Book(site, Kind.ServiceBill, spread);
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Prepaid(p => p.Release(Day(6, 30))))); Assert.Equal(4, await Released());
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostAll()));
        Assert.Equal(33.33m, await Balance(site, "Costs paid ahead")); await Proof(site, Day(3, 1), Day(3, 2), Day(3, 5), Day(4, 30), End);
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_change_decide_or_remove_documents_or_moves() => Run(async () =>
    {
        var site = await Ready(); var other = await Ready(); var box = await Box(site, 100, Books.Dollar); var foreign = await Box(other, 100, Books.Dollar);
        var top = await Book(site, Kind.PettyCashTopUp, Money(Day(3, 1), 80, box));
        var claim = await Book(site, Kind.Claim, Ask(null, Cost(site, "Hotel", 10, Day(3, 2), Books.Dollar)), Day(3, 2));
        var waiting = await Claim(site, Ask(null, Cost(site, "Hotel", 20, Day(3, 2), Books.Dollar))); var advance = await Advance(site, 5, Books.Dollar, Day(3, 1));
        var spread = await Bill(site, "I-1", Day(3, 1), Books.Dollar, Cost(site, "Insurance", 90, Day(3, 1), Books.Dollar)); spread.Lines[0].SpreadMonths = 3; var bill = await Book(site, Kind.ServiceBill, spread); var item = (await Ahead(site))[0].Id;
        var allowance = Good(await Rules(s => s.CreateAllowance(site.Id, new() { Place = "A", CurrencyId = Books.Dollar, DailyAmount = 1, FromDate = Day(1, 1) }, Books.Maker)));
        var project = Good(await Projects(p => p.Save(site.Id, null, new() { Code = "P", Name = "P" }, Books.Maker)));
        await using (var add = Books.Open()) { add.Add(new FinanceExpenseReceipt { Id = Guid.NewGuid(), CompanyId = site.Id, Name = "a", ContentType = "b", Fingerprint = "c", CreatedAt = DateTime.UtcNow, CreatedById = Books.Maker }); await add.SaveChangesAsync(); }
        var entry = (await See(site, top)).Entry.Id; var billed = (await See(site, bill)).Entry.Id;
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            // Some rules are checked when the transaction commits.
            var error = await Record.ExceptionAsync(async () => { await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}")); await transaction.CommitAsync(); });
            Assert.True(error is PostgresException { SqlState: "FL001" }, $"{error?.Message ?? "It was accepted."}: {sql}");
        }
        string Set(Guid id, string what) => $"""UPDATE "FinanceExpenseDocuments" SET {what} WHERE "Id" = '{id}'""";
        foreach (var what in new[] { "\"Title\" = 'x'", "\"Status\" = 1", "\"Status\" = 0", "\"Status\" = 4", "\"AccountId\" = NULL, \"Title\" = 'y'", "\"Amount\" = 1", "\"EmployeeId\" = NULL" }) await Stopped(Set(claim, what));
        foreach (var what in new[] { "\"Title\" = 'x'", "\"Status\" = 0", "\"Status\" = 2", $"\"Status\" = 2, \"DecidedById\" = '{Books.Maker}'", "\"Status\" = 5", "\"Number\" = 77", $"\"CreatedById\" = '{Books.Checker}'" }) await Stopped(Set(waiting, what));
        foreach (var what in new[] { "\"PaidOn\" = NULL", "\"PaidOn\" = '2026-04-01'", "\"Status\" = 4" }) await Stopped(Set(advance, what));
        foreach (var document in new[] { claim, waiting })
        {
            await Stopped($"""UPDATE "FinanceExpenseLines" SET "Amount" = 1 WHERE "DocumentId" = '{document}'"""); await Stopped($"""DELETE FROM "FinanceExpenseLines" WHERE "DocumentId" = '{document}'""");
        }
        string Line(Guid document, Guid company, int order) => $"""
            INSERT INTO "FinanceExpenseLines" ("Id", "CompanyId", "DocumentId", "Order", "Date", "CategoryId", "Description", "CurrencyId", "Amount") VALUES (gen_random_uuid(), '{company}', '{document}', {order}, '2026-03-02', '{site.Types["Hotel"]}', 'x', '{Books.Dollar}', 5)
            """;
        await Stopped(Line(claim, site.Id, 9)); await Stopped(Line(waiting, other.Id, 9)); await Stopped(Line(waiting, site.Id, 0));
        string Document(int status, int kind) => $"""
            INSERT INTO "FinanceExpenseDocuments" ("Id", "CompanyId", "RequestId", "Kind", "Number", "Status", "Date", "Title", "Amount", "Expected", "CurrencyId", "BoxId", "Version", "CreatedAt", "CreatedById", "AcceptedWarnings")
            VALUES (gen_random_uuid(), '{site.Id}', gen_random_uuid(), {kind}, 900, {status}, '2026-03-02', 'x', 5, 6, '{Books.Dollar}', '{box}', 0, now(), '{Books.Maker}', '[]')
            """;
        await Stopped(Document(2, 0)); await Stopped(Document(5, 0)); await Stopped(Document(2, 6));
        string Move(Guid on, int register, Guid what, decimal amount, int order = 9, Guid? company = null) => FormattableString.Invariant($"""
            INSERT INTO "FinanceExpenseMoves" ("Id", "CompanyId", "EntryId", "Order", "Register", "ItemId", "CurrencyId", "CurrencyAmount", "Amount") VALUES (gen_random_uuid(), '{company ?? site.Id}', '{on}', {order}, {register}, '{what}', '{Books.Dollar}', {amount}, {amount});
            """);
        await Stopped(Move(entry, 0, box, 1));                                  // the entry has no line for it
        await Stopped(Move(entry, 0, box, -81) + Move(entry, 0, box, 81, 10) + Move((await See(site, claim)).Entry.Id, 0, box, -1)); // nor has this one
        await Stopped(Move(entry, 0, foreign, 1) + Move(entry, 0, box, -1, 10));  // a box of another company
        await Stopped(Move(entry, 1, box, 0)); await Stopped(Move(entry, 0, box, 0, company: other.Id));
        await Stopped(Move(billed, 1, item, -91));                              // more than was paid ahead
        await Stopped($"""UPDATE "FinancePrepaidCosts" SET "Months" = 1 WHERE "Id" = '{item}'"""); await Stopped($"""UPDATE "FinancePettyCashBoxes" SET "CurrencyId" = '{Books.Cedi}' WHERE "Id" = '{box}'""");
        await Stopped($"""UPDATE "FinanceExpenseMoves" SET "Amount" = 1 WHERE "EntryId" = '{entry}'"""); await Stopped($"""UPDATE "FinanceExpenseReceipts" SET "Fingerprint" = 'x' WHERE "CompanyId" = '{site.Id}'""");
        await Stopped($"""UPDATE "FinanceTravelAllowances" SET "DailyAmount" = 2 WHERE "Id" = '{allowance}'"""); await Stopped($"""UPDATE "FinanceTravelAllowances" SET "Status" = 1, "DecidedById" = '{Books.Maker}' WHERE "Id" = '{allowance}'""");
        Guid rules; await using (var db = Books.Open()) rules = await db.FinanceExpenseSettings.Where(item => item.CompanyId == site.Id).Select(item => item.Id).SingleAsync();
        await Stopped($"""UPDATE "FinanceExpenseSettings" SET "OldestDays" = 1 WHERE "Id" = '{rules}'""");
        await using (var db = Books.Open()) rules = Good(await new FinanceExpenseSetup(db).AskForSettings(site.Id, new() { FromDate = Now, OldestDays = 9, AdvanceDays = 9, LongestAdvanceDays = 9, ReminderDays = 9, LongestTripDays = 9, LongestBillDays = 9, MostSpreadMonths = 9, BasedOn = rules }, Now, Books.Maker));
        await Stopped($"""UPDATE "FinanceExpenseSettings" SET "Status" = 1, "DecidedById" = '{Books.Maker}' WHERE "Id" = '{rules}'""");
        await Stopped($"""UPDATE "FinanceExpenseSettings" SET "Status" = 1, "DecidedById" = '{Books.Checker}', "OldestDays" = 1 WHERE "Id" = '{rules}'""");
        foreach (var table in new[] { "FinanceExpenseMoves", "FinancePrepaidCosts", "FinanceExpenseLines", "FinanceExpenseDocuments", "FinanceExpenseReceipts", "FinancePettyCashBoxes", "FinanceProjects", "FinanceTravelAllowances", "FinanceExpenseSettings", "FinanceExpenseCategories" })
        {
            await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{site.Id}'"""); await Stopped($"""TRUNCATE "{table}" CASCADE""");
        }
        // A reversal must take the cash back too.
        var asked = Good(await Books.Ledger(l => l.Reverse(site.Id, entry, new() { RequestId = Guid.NewGuid(), Date = Day(3, 9), Reason = "X" }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceEntries" SET "Status" = 1, "Number" = 99, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{asked}'""");
        Good(await Books.Ledger(l => l.Approve(site.Id, asked, Books.Checker))); await Proof(site, Day(3, 1), Day(3, 2), Day(3, 9));
        Assert.Equal(Status.Reversed, (await See(site, top)).Status); Assert.NotEqual(Guid.Empty, project);
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_empties_the_expenses_of_one_practice_company() => Run(async () =>
    {
        async Task<Site> Used()
        {
            var site = await Ready(); var box = await Box(site, 100, Books.Dollar); await Book(site, Kind.PettyCashTopUp, Money(Day(3, 1), 80, box));
            var advance = await Advance(site, 50, Books.Dollar, Day(3, 1), box); await Book(site, Kind.AdvanceReturn, Money(Day(3, 2), 10, box, advance));
            var spread = await Bill(site, "I-1", Day(3, 1), Books.Dollar, Cost(site, "Insurance", 90, Day(3, 1), Books.Dollar)); spread.Lines[0].SpreadMonths = 3; await Book(site, Kind.ServiceBill, spread);
            await Months(Day(3, 31)); await Book(site, Kind.PrepaidEnd, Stop((await Ahead(site))[0].Id, Day(4, 1)));
            return site;
        }
        var (site, other) = (await Used(), await Used());
        Good(await Practice(p => p.Reset(site.Id, Books.Maker)));
        Assert.Empty(await Books.Balances(site.Id, End)); Assert.Empty(await Ahead(site)); Assert.Empty(Good(await Boxes(b => b.List(site.Id, Now, Books.Maker))));
        Assert.Empty(Good(await Views(v => v.List(site.Id, Every, null, null, null, null, 1, 20, Books.Maker))).Data);
        Assert.Equal(17, Good(await Rules(s => s.Categories(site.Id, Now, Books.Maker))).Count);
        Assert.Equal(5, Good(await Views(v => v.List(other.Id, Every, null, null, null, null, 1, 20, Books.Maker))).Data.Count);
        await Proof(site, End); await Proof(other, Day(3, 1), Day(3, 2), Day(3, 31), Day(4, 1));
        await Advance(site, 5, Books.Dollar, Day(3, 1)); await Proof(site, Day(3, 1));
    });
}
