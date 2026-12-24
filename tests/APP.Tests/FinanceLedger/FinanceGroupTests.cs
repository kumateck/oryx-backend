using System.Reflection;
using System.Text.Json;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Kind = DOMAIN.Entities.FinanceLedger.FinanceDealingKind;
using Place = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

/// <summary>Group companies, by the examples and tests of FIN-R14. All amounts are invented.</summary>
public abstract class FinanceGroupRules : FinanceStockRules
{
    private protected async Task<T> Groups<T>(Func<FinanceGroups, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }
    private protected async Task<T> Accounts<T>(Func<FinanceGroupAccounts, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Dealings<T>(Func<FinanceDealings, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db), new(db))); }
    private protected async Task<T> Reports<T>(Func<FinanceGroupReports, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db))); }
    private protected FinanceRevaluation Revaluing(ApplicationDbContext db) => new(db, new(db), Facts(db), [new FinanceBankAccount(db), new FinanceGroupMoney(db)]);

    private protected static readonly DateOnly First = new(2026, 1, 1);

    /// <summary>An entry by hand on accounts of the pack, by number. Debits are above zero.</summary>
    private protected async Task Enter(Guid company, DateOnly date, params (string Number, decimal Amount)[] lines)
    {
        var accounts = Good(await Books.Setup(s => s.Accounts(company, Books.Maker))).ToDictionary(item => item.Number, item => item.Id);
        await using var db = Books.Open();
        var currency = await db.FinanceCompanies.Where(item => item.Id == company).Select(item => item.LedgerCurrencyId).SingleAsync();
        await Books.Post(company, date, lines.Select(line => new CreateFinanceEntryLineRequest { AccountId = accounts[line.Number], Side = line.Amount > 0 ? FinanceSide.Debit : FinanceSide.Credit, Amount = Math.Abs(line.Amount), CurrencyId = currency }).ToArray());
    }

    private protected async Task<Guid> Group(Guid parent)
    {
        var group = Good(await Groups(g => g.Create(new() { Name = "Group " + Guid.NewGuid().ToString("N")[..8], CurrencyId = Books.Dollar, ParentCompanyId = parent, Date = First }, Books.Maker)));
        Good(await Groups(g => g.SetPeople(group, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        return group;
    }

    private protected async Task<Guid> Share(Guid group, Guid company, DateOnly date, decimal share, decimal price, bool post = true)
    {
        var change = Good(await Groups(g => g.CreateChange(group, new() { CompanyId = company, Date = date, Share = share, Price = price, PostInBooks = post, Reason = "Agreed" }, Books.Maker)));
        return Good(await Groups(g => g.DecideChange(group, change, FinanceDecision.Approved, null, Books.Checker)));
    }

    /// <summary>A parent and one company it buys on the second of January. Both start with money from their owners.</summary>
    private protected async Task<(Guid Group, Guid Parent, Guid Company)> Pair(string kind = "trading", bool cedis = false, decimal share = 100, decimal price = 10_000, decimal capital = 10_000)
    {
        var (parent, company) = (await Company("pharmaceutical", Books.Dollar), await Company(kind, cedis ? Books.Cedi : Books.Dollar));
        await Enter(parent, First, ("1000", 100_000), ("3000", -100_000)); await Enter(company, First, ("1000", capital), ("3000", -capital));
        var group = await Group(parent);
        Good(await Groups(g => g.AddCompany(group, new() { CompanyId = company }, Books.Maker)));
        await Share(group, company, Day(1, 2), share, price);
        return (group, parent, company);
    }

    private protected async Task Rate(Guid group, FinanceGroupRateKind kind, DateOnly date, decimal cedis)
    {
        var rate = Good(await Groups(g => g.CreateRate(group, new() { Kind = kind, Date = date, BaseCurrencyId = Books.Dollar, QuoteCurrencyId = Books.Cedi, Rate = cedis, Source = "Invented" }, Books.Maker)));
        Good(await Groups(g => g.DecideRate(group, rate, FinanceDecision.Approved, null, Books.Checker)));
    }

    private protected CreateFinanceDealingRequest Deal(Kind kind, Guid other, bool claim, DateOnly date, decimal amount, Guid? currency = null) =>
        new() { RequestId = Guid.NewGuid(), Kind = kind, OtherCompanyId = other, IsClaim = claim, Date = date, Description = $"{kind}", CurrencyId = currency ?? Books.Dollar, Amount = amount };

    private protected async Task<FinanceDealingDto> Look(Guid company, Guid dealing) => Good(await Dealings(d => d.Get(company, dealing, Books.Maker)));

    private protected async Task<Guid> Send(Guid company, CreateFinanceDealingRequest request)
    {
        var id = Good(await Dealings(d => d.Create(company, request, Books.Maker)));
        return Good(await Dealings(d => d.Approve(company, id, new() { Version = 0 }, Books.Checker)));
    }

    private protected async Task<Guid> Agree(Guid company, CreateFinanceDealingRequest request, Guid? costAccount = null)
    {
        var id = await Send(company, request);
        Good(await Dealings(async d => await d.Accept(request.OtherCompanyId, id, new() { Version = 1, CostAccountId = costAccount }, Books.Checker)));
        return id;
    }

    private protected async Task<Guid> Settle(Guid receiver, Guid payer, DateOnly date, params (Guid Dealing, decimal Amount)[] parts)
    {
        var request = Deal(Kind.Payment, payer, true, date, 0, (await Look(receiver, parts[0].Dealing)).Currency.Id);
        request.Parts = parts.Select(part => new FinanceDealingPartRequest { DealingId = part.Dealing, Amount = part.Amount }).ToList();
        return await Agree(receiver, request);
    }

    private protected async Task<Guid> LotOf(Guid company, string key) { await using var db = Books.Open(); return await db.FinanceLots.Where(lot => lot.CompanyId == company && lot.Key == key).Select(lot => lot.Id).SingleAsync(); }

    private protected async Task<Guid> SellInside(Guid seller, Guid buyer, DateOnly date, string batch, decimal quantity, decimal price, Guid? currency = null)
    {
        var request = Deal(Kind.Goods, buyer, true, date, 0, currency);
        (request.PriceBasis, request.Lots) = (FinanceDealingPriceBasis.CostPlusMargin, [new() { LotId = await LotOf(seller, batch), Quantity = quantity, Amount = price }]);
        return await Agree(seller, request);
    }

    private protected FinanceEventLot Bought(Guid lot, decimal quantity) => Lot(FinanceDealings.BuyerKey(lot), quantity, item: "tablets", unit: "pack");

    private protected async Task<FinanceGroupReportDto> Combined(Guid group, DateOnly from, DateOnly to)
    {
        var report = Good(await Reports(r => r.Statements(group, from, to, Books.Maker)));
        Assert.DoesNotContain(report.Problems, item => item.Effect == FinanceGroupProblemEffect.StopsFigures);
        Holds(report);
        return report;
    }

    /// <summary>
    /// What must hold for every report: each company adds up, each adjustment adds up to zero, every figure is the companies plus
    /// the listed adjustments, the balance sheet balances, and its profit is the owners' part of the profit and loss.
    /// </summary>
    private protected static void Holds(FinanceGroupReportDto report)
    {
        Assert.All(report.Adjustments, item => Assert.Equal((item.Label, 0m), (item.Label, item.Lines.Sum(line => line.Amount))));
        foreach (var row in report.ProfitAndLoss.Concat(report.BalanceSheet).Where(row => row.Kind != FinanceStatementRowKind.Heading))
        {
            Assert.Equal((row.Label, row.Amount), (row.Label, row.Companies.Sum() + row.Adjustments));
            Assert.Equal(report.Columns.Count, row.Companies.Count);
        }
        foreach (var row in report.ProfitAndLoss.Concat(report.BalanceSheet).Where(row => row.Kind == FinanceStatementRowKind.Account && row.Label != "Profit for the period" && (row.GroupAccountId != null || row.Line != null) && !(report.ProfitAndLoss.Contains(row) && row.Line == FinanceGroupLine.OutsideShareOfProfit)))
        {
            var listed = report.Adjustments.SelectMany(item => item.Lines).Where(line => (line.GroupAccountId, line.Line) == (row.GroupAccountId, row.Line)).Sum(line => line.Amount);
            Assert.Equal((row.Label, Math.Abs(row.Adjustments!.Value)), (row.Label, Math.Abs(listed)));
        }
        var (assets, funds) = (report.BalanceSheet.Single(row => row.Label == "Total assets"), report.BalanceSheet.Single(row => row.Label == "Total equity and liabilities"));
        Assert.Equal((assets.Amount, assets.Adjustments), (funds.Amount, funds.Adjustments)); Assert.Equal(assets.Companies, funds.Companies);
        var owners = report.ProfitAndLoss.FirstOrDefault(row => row.Label == "Owners of the parent") ?? report.ProfitAndLoss.Single(row => row.Label == "Profit for the period");
        Assert.Equal(owners.Amount, report.BalanceSheet.FirstOrDefault(row => row.Label == "Profit for the period")?.Amount ?? 0);
    }

    private protected static decimal Row(FinanceGroupReportDto report, string label) => report.ProfitAndLoss.Concat(report.BalanceSheet).Where(row => row.Label == label && row.Kind != FinanceStatementRowKind.Heading).Select(row => row.Amount).FirstOrDefault() ?? 0;
    private protected static decimal Line(FinanceGroupReportDto report, FinanceGroupLine line) => report.BalanceSheet.Where(row => row.Line == line).Sum(row => row.Amount ?? 0);
    private protected static decimal Profit(FinanceGroupReportDto report) => Row(report, "Profit for the period");

    private static decimal Owners(FinanceGroupReportDto report) => report.ProfitAndLoss.FirstOrDefault(row => row.Label == "Owners of the parent")?.Amount ?? Profit(report);

    private protected async Task Balanced(Guid group, params DateOnly[] days)
    {
        foreach (var day in days) Assert.All(Good(await Dealings(d => d.Balances(group, day, Books.Maker))), item => Assert.Equal((day, 0m, item.Claim), (day, item.Difference, item.Debt)));
    }

    /// <summary>A batch of the parent: a thousand packs that cost 6 each.</summary>
    private protected Task Make(Guid company, string batch = "B-1", string material = "M", decimal cost = 6_000, decimal packs = 1_000) =>
        Say(Arrive(company, material, Day(1, 3), 100, cost), Accept(company, material, Day(1, 4), 100), Charge(company, "C-" + batch, batch, Day(1, 5), Lot(material, 100)), Finish(company, batch, Day(1, 6), packs));

    // ---- The examples of the paper ----

    /// <summary>Example M, GC3, GC4 and GC5.</summary>
    protected async Task Profit_on_goods_still_in_the_group_waits_until_they_are_sold_outside()
    {
        foreach (var expires in new[] { false, true })
        {
            var (group, maker, distributor) = await Pair();
            await Make(maker);
            await SellInside(maker, distributor, Day(1, 10), "B-1", 1_000, 8_000);
            var lot = await LotOf(maker, "B-1");
            await Say(Goods(distributor, FinanceEventType.GoodsDelivered, "S-1", Day(1, 20), new() { Lots = [Bought(lot, 700)] }, 7_000));
            var january = await Combined(group, Day(1, 1), Day(1, 31));
            Assert.Equal((7_000m, -4_200m, 2_800m, 1_800m), (Row(january, "Sales"), Row(january, "Total cost of sales"), Profit(january), january.BalanceSheet.Where(row => row.Number == "1230").Sum(row => row.Amount)));
            Assert.Equal((0m, 0m, 0m), (Row(january, "Sales and income from group companies"), Row(january, "Owed by group companies"), Row(january, "Owed to group companies")));
            Assert.Equal(-600m, january.Adjustments.Single(item => item.Kind == FinanceGroupAdjustmentKind.ProfitInStock).Lines.Single(line => line.Number == "1230").Amount);
            Assert.Equal((0m, 0m), (Row(january, "Shares in group companies"), Line(january, FinanceGroupLine.Goodwill)));
            if (expires) await Say(Lose(distributor, "X-1", Day(2, 10), Bought(lot, 300)));
            else await Say(Goods(distributor, FinanceEventType.GoodsDelivered, "S-2", Day(2, 10), new() { Lots = [Bought(lot, 300)] }, 3_000));
            var february = await Combined(group, Day(2, 1), Day(2, 28));
            Assert.Equal((expires ? -1_800m : 1_200m, 0m), (Profit(february), Row(february, "Goods for resale")));
            var both = await Combined(group, Day(1, 1), Day(2, 28));
            Assert.Equal((Profit(january) + Profit(february), Line(february, FinanceGroupLine.EarlierResults)), (Profit(both), Profit(january)));
            await Balanced(group, Day(1, 9), Day(1, 10), End);
        }
    }

    /// <summary>The goods go on: into another batch, to a third company, and late cost of the seller follows them.</summary>
    protected async Task Profit_in_stock_follows_a_batch_into_production_and_to_a_third_company()
    {
        var (group, maker, second) = await Pair("pharmaceutical");
        var third = await Company("trading", Books.Dollar);
        await Enter(third, First, ("1000", 5_000), ("3000", -5_000));
        Good(await Groups(g => g.AddCompany(group, new() { CompanyId = third }, Books.Maker))); await Share(group, third, Day(1, 2), 100, 5_000);
        await Make(maker);
        await SellInside(maker, second, Day(1, 10), "B-1", 500, 5_000);
        var bought = Bought(await LotOf(maker, "B-1"), 500);
        // In quarantine at the buyer: 500 packs that cost 3,000.
        Assert.Equal((3_000m, 0m), (Row(await Combined(group, First, Day(1, 10)), "Stock in quarantine"), Profit(await Combined(group, First, Day(1, 10)))));
        await Say(Goods(second, FinanceEventType.QualityDecided, "Q-1", Day(1, 11), new() { Lots = [bought] }), Charge(second, "C-9", "P-1", Day(1, 12), Lot(bought.Key, 250, item: "tablets", unit: "pack")));
        var working = await Combined(group, First, Day(1, 12));
        Assert.Equal((1_500m, 1_500m, 0m), (Row(working, "Raw and packaging materials"), Row(working, "Work in progress"), Profit(working)));
        await Say(Finish(second, "P-1", Day(1, 13), 100));
        await SellInside(second, third, Day(1, 14), "P-1", 100, 4_000);
        await Say(Goods(third, FinanceEventType.GoodsDelivered, "S-1", Day(1, 15), new() { Lots = [Bought(await LotOf(second, "P-1"), 40)] }, 2_400));
        // 40 of 100 left the group: they cost it 600 of the 1,500.
        var sold = await Combined(group, First, Day(1, 15));
        Assert.Equal((2_400m - 600m, 900m, 1_500m), (Profit(sold), sold.BalanceSheet.Where(row => row.Number == "1230" && row.GroupAccountId != null).Sum(row => row.Amount) - 3_000m, Row(sold, "Raw and packaging materials")));
        // Freight of 60 for the material reaches all of it: half never left the maker, a tenth was sold outside.
        await Say(Late(maker, "L-1", Day(2, 1), 60, "M"));
        var late = await Combined(group, First, Day(2, 1));
        Assert.Equal(1_800m - 6m, Profit(late));
        await Agrees(maker, End); await Agrees(second, End); await Agrees(third, End); await Balanced(group, Day(1, 12), End);
    }

    /// <summary>Example N, GC6.</summary>
    protected async Task A_company_in_another_currency_is_translated_and_the_difference_is_equity()
    {
        var (group, _, company) = await Pair(cedis: true, share: 80, price: 8_000, capital: 120_000);
        await Rate(group, FinanceGroupRateKind.Day, Day(1, 2), 12m);
        await Enter(company, Day(1, 20), ("1000", 25_000), ("4000", -25_000));
        var stopped = Good(await Reports(r => r.Statements(group, First, Day(1, 31), Books.Maker)));
        Assert.Equal((false, 0), (stopped.CanPublish, stopped.BalanceSheet.Count));
        Assert.Equal(2, stopped.Problems.Count(item => item.Code == FinanceGroupProblemCode.RateMissing));
        await Rate(group, FinanceGroupRateKind.Day, Day(1, 31), 13m); await Rate(group, FinanceGroupRateKind.MonthAverage, Day(1, 1), 12.5m);
        var report = await Combined(group, First, Day(1, 31));
        var column = report.Columns.FindIndex(item => item.CompanyId == company);
        Assert.Equal((11_153.85m, -846.15m, 13m, 80m), (report.BalanceSheet.Single(row => row.Label == "Total assets").Companies[column], report.BalanceSheet.Single(row => row.Line == FinanceGroupLine.TranslationReserve).Companies[column], report.Columns[column].ClosingRate, report.Columns[column].Share));
        Assert.Equal((-676.92m, 2_230.77m, 2_000m, 0m), (Line(report, FinanceGroupLine.TranslationReserve), Line(report, FinanceGroupLine.OutsideOwners), Profit(report), Line(report, FinanceGroupLine.Goodwill)));
        Assert.Equal(-169.23m, report.Adjustments.Single(item => item.Kind == FinanceGroupAdjustmentKind.OutsideOwners).Lines.Single(line => line.Line == FinanceGroupLine.TranslationReserve).Amount);
        Assert.Equal((400m, 1_600m), (Row(report, "Outside owners"), Row(report, "Owners of the parent")));

        // Nobody said yet whether the currency has very high inflation. A yes stops the figures.
        Assert.False(report.CanPublish);
        Good(await Groups(g => g.SetInflation(group, new() { CurrencyId = Books.Cedi, Year = 2026, VeryHigh = false, Reason = "Below the level" }, Books.Maker)));
        Assert.True((await Combined(group, First, Day(1, 31))).CanPublish);
        Good(await Groups(g => g.SetInflation(group, new() { CurrencyId = Books.Cedi, Year = 2026, VeryHigh = true, Reason = "Above the level" }, Books.Maker)));
        Assert.Contains(Good(await Reports(r => r.Statements(group, First, Day(1, 31), Books.Maker))).Problems, item => item.Code == FinanceGroupProblemCode.VeryHighInflation && item.Effect == FinanceGroupProblemEffect.StopsFigures);
    }

    /// <summary>GC7. The balances cancel and the exchange result remains, whether or not the month close brought it into the books already.</summary>
    protected async Task A_loan_between_companies_cancels_and_leaves_the_exchange_result()
    {
        var (group, parent, company) = await Pair(cedis: true, price: 10_000, capital: 120_000);
        await Books.Rate(12m, Day(1, 5), company); await Books.Rate(13m, Day(1, 31), company);
        foreach (var (day, rate) in new[] { (Day(1, 2), 12m), (Day(1, 31), 13m), (Day(2, 28), 14m) }) await Rate(group, FinanceGroupRateKind.Day, day, rate);
        await Rate(group, FinanceGroupRateKind.MonthAverage, Day(1, 1), 12.5m); await Rate(group, FinanceGroupRateKind.MonthAverage, Day(2, 1), 13.5m);
        var loan = await Agree(parent, Deal(Kind.Loan, company, true, Day(1, 5), 1_000));
        var before = await Combined(group, First, Day(1, 31));
        // The books of the company still show 12,000 cedis, which are 923.08 dollars on the last day.
        Assert.Equal((-76.92m, 0m, 0m), (Row(before, "Exchange differences between group companies"), Row(before, "Owed by group companies"), Row(before, "Owed to group companies")));
        Guid month;
        await using (var db = Books.Open()) month = await db.FinancePeriods.Where(item => item.CompanyId == company && item.Number == 1).Select(item => item.Id).SingleAsync();
        await using (var db = Books.Open())
        {
            var due = Good(await Revaluing(db).Preview(company, month, Books.Maker));
            // The debt costs 1,000 cedis more, and the dollars in the bank are worth 1,000 more.
            Assert.Equal((0m, 2, true), (due.ToPost, due.Lines.Count, due.Outstanding));
            await using var write = Books.Open();
            Good(await Revaluing(write).Post(company, month, new() { RequestId = Guid.NewGuid(), ToPost = due.ToPost }, Books.Maker));
        }
        var after = await Combined(group, First, Day(1, 31));
        Assert.Equal((0m, 0m, 0m, 0m), (Row(after, "Exchange differences between group companies"), Row(after, "Exchange differences on open balances"), Row(after, "Payables, change in exchange rates"), Row(after, "Owed to group companies")));
        // The next month carries only its own part of the difference.
        var next = await Combined(group, Day(2, 1), Day(2, 28));
        Assert.Equal(-Math.Round(1_000m - 12_000m / 14m, 2), Row(next, "Exchange differences between group companies"));
        await Books.Rate(14m, Day(2, 28), company);
        await Settle(parent, company, Day(2, 28), (loan, 1_000));
        await Balanced(group, Day(1, 31), Day(2, 27), Day(2, 28));
        Assert.Equal(0m, (await Look(company, loan)).Open);
        await Combined(group, First, Day(2, 28));
    }

    /// <summary>GC11, and the rest of a company's life in a group: a larger share, a smaller one, capital, and its sale.</summary>
    protected async Task Shares_have_dates_and_earlier_reports_stay_as_they_were()
    {
        var (group, parent, company) = await Pair(share: 80, price: 9_000);
        await Enter(company, Day(1, 20), ("1000", 1_000), ("4000", -1_000));
        var january = await Combined(group, First, Day(1, 31));
        Assert.Equal((1_000m, 2_200m, 200m, 800m), (Line(january, FinanceGroupLine.Goodwill), Line(january, FinanceGroupLine.OutsideOwners), Row(january, "Outside owners"), Row(january, "Owners of the parent")));

        await Enter(company, Day(3, 5), ("1000", 1_000), ("4000", -1_000));
        await Share(group, company, Day(6, 1), 60, 3_000);
        await Enter(company, Day(6, 20), ("1000", 1_000), ("4000", -1_000));
        var again = await Combined(group, First, Day(1, 31));
        Assert.Equal(Figures(january), Figures(again));
        var june = await Combined(group, Day(6, 1), Day(6, 30));
        // The parent recorded 750 on the sale of a quarter of its shares, but it still controls the company, so the group has no such result.
        Assert.Equal((1_000m, 400m, 5_200m, 600m), (Profit(june), Row(june, "Outside owners"), Line(june, FinanceGroupLine.OutsideOwners), Line(june, FinanceGroupLine.OwnershipChanges)));
        Assert.Equal(0m, Row(june, "Gains and losses on assets"));

        await Share(group, company, Day(7, 1), 100, 6_000);
        var july = await Combined(group, Day(7, 1), Day(7, 31));
        Assert.Equal((0m, 600m + 5_200m - 6_000m), (Line(july, FinanceGroupLine.OutsideOwners), Line(july, FinanceGroupLine.OwnershipChanges)));
        await Enter(company, Day(8, 1), ("1000", 2_000), ("3000", -2_000)); await Share(group, company, Day(8, 1), 100, 2_000);
        var august = await Combined(group, Day(8, 1), Day(8, 31));
        Assert.Equal((100_000m, 0m, 0m), (Row(august, "Owners' capital"), Profit(august), Row(august, "Shares in group companies")));

        // Net assets of 15,000 and goodwill of 1,000 leave; 20,000 comes in.
        await Enter(company, Day(9, 5), ("1000", 500), ("4000", -500));
        var equity = Row(august, "Total equity of the owners of the parent");
        await Share(group, company, Day(9, 10), 0, 20_000);
        await Enter(company, Day(9, 20), ("1000", 9_999), ("4000", -9_999));
        var september = await Combined(group, Day(9, 1), Day(9, 30));
        Assert.Equal((500m, 20_000m - 15_500m - 1_000m), (Row(september, "Sales"), Row(september, "Gains and losses on assets")));
        Assert.Equal((equity + 500m + 3_500m, 0m), (Row(september, "Total equity of the owners of the parent"), Line(september, FinanceGroupLine.Goodwill)));
        var after = await Combined(group, Day(10, 1), Day(10, 31));
        Assert.Equal((1, equity + 4_000m, 0m), (after.Columns.Count, Row(after, "Total equity of the owners of the parent"), Profit(after)));
        Refused(await Dealings(d => d.Create(parent, Deal(Kind.Services, company, true, Day(9, 15), 5), Books.Maker)), "FinanceLedger.NotInGroup");
        Refused(await Groups(g => g.CreateChange(group, new() { CompanyId = company, Date = Day(11, 1), Share = 80, Price = 1, Reason = "Again" }, Books.Maker)), "FinanceLedger.Share");
    }

    private protected static string Figures(FinanceGroupReportDto report) => string.Join('|', report.ProfitAndLoss.Concat(report.BalanceSheet).Select(row => $"{row.Label}:{string.Join(',', row.Companies.Select(item => $"{item:0.##}"))}:{row.Adjustments:0.##}:{row.Amount:0.##}"));

    /// <summary>Services, interest, dividends and costs paid for another. Only what an outside company was paid stays.</summary>
    protected async Task Dealings_inside_the_group_leave_the_combined_result()
    {
        var (group, parent, company) = await Pair(share: 80, price: 8_000);
        await Enter(company, Day(1, 5), ("1000", 5_000), ("4000", -5_000));
        await Agree(parent, Deal(Kind.Services, company, true, Day(1, 10), 700)); await Agree(company, Deal(Kind.Interest, parent, false, Day(1, 11), 50));
        await Agree(company, Deal(Kind.Dividend, parent, false, Day(1, 12), 800)); await Enter(company, Day(1, 12), ("3100", 200), ("1000", -200));
        var rent = Good(await Books.Setup(s => s.Accounts(company, Books.Maker))).Single(item => item.Number == "6200").Id;
        var paid = await Send(parent, Deal(Kind.PaidOnBehalf, company, true, Day(1, 13), 300));
        Refused(await Dealings(d => d.Accept(company, paid, new() { Version = 1 }, Books.Checker)), "FinanceLedger.CostAccount");
        var other = Good(await Books.Setup(s => s.Accounts(parent, Books.Maker))).Single(item => item.Number == "6200").Id;
        Refused(await Dealings(d => d.Accept(company, paid, new() { Version = 1, CostAccountId = other }, Books.Checker)), "FinanceLedger.CostAccount");
        Good(await Dealings(d => d.Accept(company, paid, new() { Version = 1, CostAccountId = rent }, Books.Checker)));
        Assert.Equal(("6200 Administration", (string)null), ((await Look(company, paid)).CostAccount, (await Look(parent, paid)).CostAccount));
        var report = await Combined(group, First, Day(1, 31));
        // 5,000 less 300 to an outside company. The company itself made 5,000 less 700, 50 and 300.
        Assert.Equal((4_700m, -300m, 0m, 0m), (Profit(report), Row(report, "Administration"), Row(report, "Costs from group companies"), Row(report, "Sales and income from group companies")));
        Assert.Equal((790m, 2_000m + 790m - 200m, 0m), (Row(report, "Outside owners"), Line(report, FinanceGroupLine.OutsideOwners), Row(report, "Retained earnings")));
        var next = await Combined(group, Day(2, 1), Day(2, 28));
        Assert.Equal((0m, 4_700m - 790m, 0m), (Profit(next), Line(next, FinanceGroupLine.EarlierResults), Row(next, "Retained earnings")));
    }

    protected async Task Outside_owners_of_the_seller_share_its_profit_left_in_stock_and_group_entries()
    {
        var (group, parent, maker) = await Pair("pharmaceutical", share: 80, price: 8_000);
        await Make(maker);
        await SellInside(maker, parent, Day(1, 10), "B-1", 1_000, 8_000);
        var report = await Combined(group, First, Day(1, 31));
        Assert.Equal((0m, 6_000m, 2_000m), (Profit(report), Row(report, "Stock in quarantine"), Line(report, FinanceGroupLine.OutsideOwners)));
        // A fair value in the group's own book: another person approves it, and the outside owners take their part of the depreciation.
        var accounts = Good(await Accounts(a => a.List(group, Books.Maker))).ToDictionary(item => item.Number, item => item.Id);
        CreateFinanceGroupEntryRequest fair = new() { RequestId = Guid.NewGuid(), Date = Day(1, 20), Reason = "Depreciation of a fair value", CompanyId = maker, Lines = [new() { GroupAccountId = accounts["6400"], Debit = 100 }, new() { GroupAccountId = accounts["1650"], Credit = 100 }] };
        var entry = Good(await Accounts(a => a.CreateEntry(group, fair, Books.Maker)));
        Assert.Equal(entry, Good(await Accounts(a => a.CreateEntry(group, fair, Books.Maker))));
        Refused(await Accounts(a => a.DecideEntry(group, entry, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Assert.Equal(0m, Profit(await Combined(group, First, Day(1, 31))));
        Good(await Accounts(a => a.DecideEntry(group, entry, FinanceDecision.Approved, null, Books.Checker)));
        var now = await Combined(group, First, Day(1, 31));
        Assert.Equal((-100m, -20m, 1_980m), (Profit(now), Row(now, "Outside owners"), Line(now, FinanceGroupLine.OutsideOwners)));
        var later = await Combined(group, Day(2, 1), Day(2, 28));
        Assert.Equal((0m, -80m, 1_980m), (Profit(later), Line(later, FinanceGroupLine.EarlierResults), Line(later, FinanceGroupLine.OutsideOwners)));
        fair.RequestId = Guid.NewGuid(); fair.Lines[0].Debit = 99;
        Refused(await Accounts(a => a.CreateEntry(group, fair, Books.Maker)), "FinanceLedger.Balance");
    }

    /// <summary>GC12, and the investment that does not fit its purchase.</summary>
    protected async Task What_is_missing_is_named_and_stops_the_report()
    {
        var (group, parent, company) = await Pair(price: 10_000);
        var fresh = Good(await Books.Setup(s => s.CreateAccount(company, new() { Number = "6999", Name = "New cost", Type = FinanceAccountType.Expense, Group = FinanceStatementGroup.OperatingExpenses }, Books.Maker)));
        Assert.True((await Combined(group, First, Day(1, 31))).CanPublish);
        await Enter(company, Day(1, 5), ("6999", 5), ("1000", -5));
        var stopped = Good(await Reports(r => r.Statements(group, First, Day(1, 31), Books.Maker)));
        var problem = Assert.Single(stopped.Problems);
        Assert.Equal((FinanceGroupProblemCode.AccountWithoutMatch, FinanceGroupProblemEffect.StopsFigures, (Guid?)company, 0), (problem.Code, problem.Effect, problem.CompanyId, stopped.ProfitAndLoss.Count)); Assert.Contains("6999 New cost", problem.Detail);
        var accounts = Good(await Accounts(a => a.List(group, Books.Maker)));
        Refused(await Accounts(a => a.SetMatches(group, company, new() { Matches = [new() { AccountId = fresh, GroupAccountId = accounts.Single(item => item.Number == "1000").Id }] }, Books.Maker)), "FinanceLedger.Match");
        Good(await Accounts(a => a.SetMatches(group, company, new() { Matches = [new() { AccountId = fresh, GroupAccountId = accounts.Single(item => item.Number == "6200").Id }] }, Books.Maker)));
        Assert.Equal(-5m, Row(await Combined(group, First, Day(1, 31)), "Administration"));
        await Enter(parent, Day(1, 6), ("1800", 7), ("1000", -7));
        var differs = await Combined(group, First, Day(1, 31));
        Assert.False(differs.CanPublish); Assert.Equal(FinanceGroupProblemCode.InvestmentDiffers, Assert.Single(differs.Problems).Code);
        Refused(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)), "FinanceLedger.GroupReport");
    }

    /// <summary>GC8 and publishing.</summary>
    protected async Task A_version_is_published_by_another_person_and_never_changes()
    {
        var (group, parent, company) = await Pair();
        var waiting = await Send(parent, Deal(Kind.Services, company, true, Day(1, 10), 100));
        var open = await Combined(group, First, Day(1, 31));
        Assert.False(open.CanPublish); Assert.Contains("IC-0001", Assert.Single(open.Problems).Detail);
        Refused(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)), "FinanceLedger.GroupReport");
        Good(await Dealings(d => d.Accept(company, waiting, new() { Version = 1 }, Books.Checker)));
        var first = Good(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)));
        Refused(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)), "FinanceLedger.GroupReport");
        Refused(await Reports(r => r.Decide(group, first, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        await Enter(company, Day(1, 25), ("1000", 40), ("4000", -40));
        Refused(await Reports(r => r.Decide(group, first, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.GroupReport");
        Good(await Reports(r => r.Decide(group, first, FinanceDecision.Rejected, new() { Reason = "A sale was missing" }, Books.Checker)));
        var second = Good(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)));
        Good(await Reports(r => r.Decide(group, second, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Reports(r => r.Decide(group, second, FinanceDecision.Rejected, new() { Reason = "Late" }, Books.Checker)), "FinanceLedger.Decided");
        var published = Figures(Good(await Reports(r => r.Get(group, second, Books.Maker))));
        await Enter(company, Day(1, 26), ("1000", 60), ("4000", -60));
        Assert.Equal((published, 40m, 100m), (Figures(Good(await Reports(r => r.Get(group, second, Books.Maker)))), Profit(Good(await Reports(r => r.Get(group, second, Books.Maker)))), Profit(await Combined(group, First, Day(1, 31)))));
        Assert.Equal([(2, FinanceDecision.Approved), (1, FinanceDecision.Rejected)], Good(await Reports(r => r.List(group, Books.Maker))).Select(item => (item.Version, item.Status)));
        var copy = Good(await Reports(r => r.Export(group, second, First, Day(1, 31), Books.Maker)));
        Assert.Equal((2, FinanceStatements.Notice), (copy.Version, copy.Notice)); Assert.Contains("not published", Good(await Reports(r => r.Export(group, first, First, Day(1, 31), Books.Maker))).Notice);
    }

    // ---- Dealings ----

    protected async Task A_dealing_is_posted_in_both_books_only_when_the_other_company_accepts()
    {
        var (group, parent, company) = await Pair();
        var id = Good(await Dealings(d => d.Create(parent, Deal(Kind.Services, company, true, Day(1, 10), 100), Books.Maker)));
        // The other company sees nothing before it is approved.
        Refused(await Dealings(d => d.Get(company, id, Books.Maker)), "FinanceLedger.Dealing"); Assert.Empty(Good(await Dealings(d => d.List(company, null, null, null, 1, 20, Books.Maker))).Data);
        Refused(await Dealings(d => d.Approve(parent, id, new() { Version = 0 }, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Dealings(d => d.Accept(company, id, new() { Version = 0 }, Books.Checker)), "FinanceLedger.Dealing");
        Good(await Dealings(d => d.Approve(parent, id, new() { Version = 0 }, Books.Checker)));
        Refused(await Dealings(d => d.Accept(parent, id, new() { Version = 1 }, Books.Checker)), "FinanceLedger.DealingSide");
        Refused(await Dealings(d => d.Accept(company, id, new() { Version = 1 }, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Dealings(d => d.Accept(company, id, new() { Version = 0 }, Books.Checker)), "FinanceLedger.Changed");
        Good(await Dealings(d => d.Dispute(company, id, new() { Version = 1, Reason = "Which month?" }, Books.Checker)));
        Refused(await Dealings(d => d.Accept(company, id, new() { Version = 2 }, Books.Checker)), "FinanceLedger.DealingStatus");
        Good(await Dealings(d => d.Answer(parent, id, new() { Version = 2, Reason = "January" }, Books.Maker)));
        Assert.Equal(("Which month?", "January", 0, 0m), ((await Look(company, id)).Remark, (await Look(company, id)).Answer, (await Look(company, id)).Entries.Count, (await Look(company, id)).Open));
        Assert.Equal((1, 100m, 0m), Good(await Dealings(d => d.Balances(group, Day(1, 31), Books.Maker))).Select(item => (item.Waiting, item.WaitingAmount, item.Claim)).Single());
        Good(await Dealings(d => d.Accept(company, id, new() { Version = 3 }, Books.Checker)));
        foreach (var (side, claim) in new[] { (parent, true), (company, false) })
        {
            var seen = await Look(side, id);
            Assert.Equal((claim, 100m, FinanceDealingStatus.Accepted, 1), (seen.IsClaim, seen.Open, seen.Status, seen.Entries.Count));
            var entry = Good(await Books.Ledger(l => l.Entry(side, seen.Entries[0].Id, Books.Maker)));
            Assert.Equal(("IC-0001", 100m), (entry.Source.Reference, entry.Total));
            Refused(await Books.Ledger(l => l.Reverse(side, entry.Id, new() { RequestId = Guid.NewGuid(), Date = Day(1, 12), Reason = "Mistake" }, Books.Maker)), "FinanceLedger.BetweenCompanies");
        }
        // Nobody can touch the balance by hand, or with a rule for something else.
        var owed = Good(await Books.Setup(s => s.Accounts(parent, Books.Maker))).ToDictionary(item => item.Number, item => item.Id);
        Refused(await Books.Ledger(l => l.Create(parent, Request(Day(1, 12), new() { AccountId = owed["1170"], Side = FinanceSide.Debit, Amount = 1, CurrencyId = Books.Dollar }, new() { AccountId = owed["1000"], Side = FinanceSide.Credit, Amount = 1, CurrencyId = Books.Dollar }), Books.Maker)), "FinanceLedger.BetweenCompanies");
        Assert.Contains("both companies agreed", FinancePostingRules.Wrong(FinanceEventType.MoneyIntroduced, [new() { Side = FinanceSide.Debit, Role = Place.OwedByGroup, Amount = "value" }, new() { Side = FinanceSide.Credit, Role = Place.Equity, Amount = "value" }], null));
        // The same request twice is one dealing, and one that was withdrawn leaves no trace in the books.
        var twice = Deal(Kind.Loan, company, true, Day(1, 11), 5);
        Assert.Equal(Good(await Dealings(d => d.Create(parent, twice, Books.Maker))), Good(await Dealings(d => d.Create(parent, twice, Books.Maker))));
        var gone = await Send(parent, Deal(Kind.Loan, company, true, Day(1, 11), 5));
        Refused(await Dealings(d => d.Withdraw(company, gone, new() { Version = 1, Reason = "No" }, Books.Checker)), "FinanceLedger.DealingSide");
        Good(await Dealings(d => d.Withdraw(parent, gone, new() { Version = 1, Reason = "No" }, Books.Checker)));
        Assert.Equal((FinanceDealingStatus.Withdrawn, 0), ((await Look(parent, gone)).Status, (await Look(parent, gone)).Entries.Count));
        await Balanced(group, Day(1, 9), Day(1, 31));
    }

    protected async Task Settlements_never_take_more_than_is_open_and_the_last_takes_the_rest()
    {
        var (group, parent, company) = await Pair(cedis: true, capital: 120_000);
        foreach (var (day, rate) in new[] { (Day(1, 5), 12m), (Day(1, 20), 13m) }) { await Books.Rate(rate, day, company); await Books.Rate(rate, day, parent); }
        var first = await Agree(parent, Deal(Kind.Services, company, true, Day(1, 6), 100, Books.Cedi)); var back = await Agree(company, Deal(Kind.Services, parent, true, Day(1, 6), 30, Books.Cedi)); var dollars = await Agree(parent, Deal(Kind.Loan, company, true, Day(1, 6), 10));
        CreateFinanceDealingRequest Take(Kind kind, DateOnly date, Guid? currency, params (Guid Id, decimal Amount)[] parts)
        {
            var request = Deal(kind, company, true, date, 0, currency ?? Books.Cedi); request.Agreement = "Agreement 7";
            request.Parts = parts.Select(part => new FinanceDealingPartRequest { DealingId = part.Id, Amount = part.Amount }).ToList(); return request;
        }
        foreach (var wrong in new[] { Take(Kind.Payment, Day(1, 20), null, (first, 100.01m)), Take(Kind.Payment, Day(1, 20), null, (dollars, 5)), Take(Kind.Payment, Day(1, 5), null, (first, 5)), Take(Kind.Payment, Day(1, 20), null, (back, 5)), Take(Kind.Payment, Day(1, 20), null),
            Take(Kind.SetOff, Day(1, 20), null, (first, 30), (back, 29)), Take(Kind.SetOff, Day(1, 20), null, (first, 30)), Take(Kind.Payment, Day(1, 20), null, (first, 5), (first, 6)) })
            Refused(await Dealings(d => d.Create(parent, wrong, Books.Maker)), wrong.Parts.Any(part => part.Amount == 100.01m) ? "FinanceLedger.Parts" : "FinanceLedger.Parts");
        var bare = Take(Kind.SetOff, Day(1, 20), null, (first, 30), (back, 30)); bare.Agreement = " ";
        Refused(await Dealings(d => d.Create(parent, bare, Books.Maker)), "FinanceLedger.Agreement");
        await Agree(parent, Take(Kind.SetOff, Day(1, 20), null, (first, 30), (back, 30)));
        Assert.Equal((70m, 0m), ((await Look(parent, first)).Open, (await Look(company, back)).Open));
        Assert.Equal([dollars, first], Good(await Dealings(d => d.List(parent, null, null, null, 1, 20, Books.Maker, true, company))).Data.Select(item => item.Id));
        // One on its way keeps its part, so two people cannot promise the same money.
        var sent = await Send(parent, Take(Kind.Payment, Day(1, 20), null, (first, 40)));
        Refused(await Dealings(d => d.Create(parent, Take(Kind.Payment, Day(1, 20), null, (first, 31)), Books.Maker)), "FinanceLedger.Parts");
        Good(await Dealings(d => d.Accept(company, sent, new() { Version = 1 }, Books.Checker)));
        var last = await Settle(parent, company, Day(1, 20), (first, 30));
        Assert.Equal(0m, (await Look(parent, first)).Open); Assert.Equal(3, (await Look(parent, first)).Parts.Count);
        await Balanced(group, Day(1, 6), Day(1, 19), Day(1, 20), End);
        await using (var db = Books.Open())
        {
            // Nothing stays behind on either account, although 100 cedis were 8.33 dollars and were settled in three parts.
            var left = await FinanceDealings.Lines(db, group, End);
            Assert.All(left.Where(line => line.Currency == Books.Cedi), line => Assert.Equal((0m, 0m), (line.InCurrency, line.Ledger)));
            Assert.Equal((10m, 10m), (left.Single(line => line.IsClaim && line.InCurrency != 0).Ledger, left.Single(line => line.IsClaim && line.InCurrency != 0).InCurrency));
        }
        // A settled dealing is cancelled only after what settled it. Both sides come back at once.
        Refused(await Dealings(d => d.AskCancellation(parent, first, new() { Version = 2, Date = Day(1, 21), Reason = "Wrong" }, Books.Maker)), "FinanceLedger.Cancellation");
        Good(await Dealings(d => d.AskCancellation(company, last, new() { Version = 2, Date = Day(1, 21), Reason = "The bank sent it back" }, Books.Maker)));
        Assert.Equal((true, false), ((await Look(parent, last)).CancelWaitsHere, (await Look(company, last)).CancelWaitsHere));
        Refused(await Dealings(d => d.AnswerCancellation(company, last, new() { Version = 3, Agree = true }, Books.Checker)), "FinanceLedger.DealingSide");
        Refused(await Dealings(d => d.AnswerCancellation(parent, last, new() { Version = 3, Agree = true }, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Dealings(d => d.AnswerCancellation(parent, last, new() { Version = 3, Agree = false, Reason = "It arrived" }, Books.Checker)));
        Good(await Dealings(d => d.AskCancellation(company, last, new() { Version = 4, Date = Day(1, 21), Reason = "The bank sent it back" }, Books.Maker)));
        Good(await Dealings(d => d.AnswerCancellation(parent, last, new() { Version = 5, Agree = true }, Books.Checker)));
        Assert.Equal((FinanceDealingStatus.Cancelled, 2, 30m), ((await Look(parent, last)).Status, (await Look(parent, last)).Entries.Count, (await Look(parent, first)).Open));
        await Balanced(group, Day(1, 20), Day(1, 21), End);
        Refused(await Practice(p => p.Reset(parent, Books.Maker)), "FinanceLedger.InGroup");
    }

    /// <summary>GC10, and what happens to the batches when a sale is cancelled.</summary>
    protected async Task Goods_from_a_group_company_wait_in_quarantine_and_a_cancelled_sale_gives_them_back()
    {
        var (group, maker, buyer) = await Pair("pharmaceutical");
        await Make(maker);
        var stock = Assert.Single(Good(await Dealings(d => d.Stock(maker, "b-1", 1, 20, Books.Maker))).Data);
        Assert.Equal(("B-1", 1_000m, "pack"), (stock.Number, stock.Quantity, stock.Unit));
        var request = Deal(Kind.Goods, buyer, true, Day(1, 10), 0); request.Lots = [new() { LotId = stock.LotId, Quantity = 1_001, Amount = 1 }];
        Refused(await Dealings(d => d.Create(maker, request, Books.Maker)), "FinanceLedger.PriceBasis"); request.PriceBasis = FinanceDealingPriceBasis.MarketPrice;
        Refused(await Dealings(d => d.Create(maker, request, Books.Maker)), "FinanceLedger.Lots"); request.IsClaim = false;
        Refused(await Dealings(d => d.Create(maker, request, Books.Maker)), "FinanceLedger.Dealing");
        var sale = await SellInside(maker, buyer, Day(1, 10), "B-1", 400, 3_200);
        var bought = Bought(stock.LotId, 400);
        Assert.Equal((400m, 3_200m), (await Where(buyer, bought.Key))[Place.QuarantineStock]);
        // GC9: a recall names the group company, whose own books then lead on, and the profit of the batch counts the sale.
        await using (var db = Books.Open())
        {
            var (trace, profit) = (new FinanceTrace(db, new(db)), new FinanceBatchProfit(db));
            var name = await db.FinanceCompanies.Where(item => item.Id == buyer).Select(item => item.LegalName).SingleAsync(); var origin = await db.FinanceCompanies.Where(item => item.Id == maker).Select(item => item.LegalName).SingleAsync();
            var recall = Good(await trace.Recall(maker, stock.LotId, Day(1, 11), Books.Maker));
            Assert.Equal((name, 3_200m, 3_200m, 3_600m), (recall.Customers.Single().Name, recall.Sold, recall.Owed, recall.InStock));
            var start = Assert.Single(Good(await trace.Starts(maker, FinanceTraceKind.Sale, null, 1, 20, Books.Maker)).Data); Assert.Equal((name, 3_200m, "IC-0001"), (start.Name, start.Amount, start.Number));
            Assert.Equal((origin, 3_200m, "IC-0001"), Good(await trace.Of(buyer, await LotOf(buyer, bought.Key), Books.Maker)).Bills.Select(bill => (bill.Party, bill.Amount, bill.Document)).Single());
            var earned = Good(await profit.Total(maker, First, Day(1, 11), Books.Maker)); Assert.Equal((true, 3_200m, 2_400m, 800m), (earned.Agrees, earned.Total.Sales, earned.Total.Cost, earned.Total.Profit));
        }
        await Waits(Goods(buyer, FinanceEventType.GoodsDelivered, "S-0", Day(1, 11), new() { Lots = [Bought(stock.LotId, 1)] }, 10), "needs");
        await Say(Goods(buyer, FinanceEventType.QualityDecided, "Q-1", Day(1, 12), new() { Lots = [bought] }));
        Good(await Dealings(d => d.AskCancellation(maker, sale, new() { Version = 2, Date = Day(1, 13), Reason = "Returned" }, Books.Maker)));
        // The buyer already released the goods, so its side cannot be taken back, and then neither side is.
        Refused(await Dealings(d => d.AnswerCancellation(buyer, sale, new() { Version = 3, Agree = true }, Books.Checker)), "FinanceLedger.NotPosted");
        Assert.Equal((FinanceDealingStatus.Accepted, 1), ((await Look(maker, sale)).Status, (await Look(maker, sale)).Entries.Count));
        Good(await Undo(buyer, "Q-1", Day(1, 13)));
        Good(await Dealings(d => d.AnswerCancellation(buyer, sale, new() { Version = 3, Agree = true }, Books.Checker)));
        Assert.Equal((1_000m, 6_000m), (await Where(maker, "B-1"))[Place.FinishedStock]);
        await Agrees(maker, Day(1, 10), Day(1, 13), End); await Agrees(buyer, Day(1, 10), Day(1, 13), End); await Balanced(group, Day(1, 10), Day(1, 13));
        foreach (var (from, to) in new[] { (First, Day(1, 12)), (First, Day(1, 31)), (Day(1, 13), Day(1, 31)) }) Assert.Equal((0m, 6_000m), (Profit(await Combined(group, from, to)), Row(await Combined(group, from, to), "Total current assets") - 100_000m));
    }

    // ---- Who sees what ----

    /// <summary>
    /// The rule that matters most. A person of the group who belongs to none of its companies, or to one of them, goes through every
    /// way in. Nothing that comes back may name, number or open a company the person does not belong to.
    /// </summary>
    protected async Task Combined_figures_never_open_a_company_the_viewer_does_not_belong_to()
    {
        var (group, parent, company) = await Pair(share: 80, price: 8_000);
        var secret = "Secret cost " + Guid.NewGuid().ToString("N")[..6];
        var hidden = Good(await Books.Setup(s => s.CreateAccount(company, new() { Number = "6998", Name = secret, Type = FinanceAccountType.Expense, Group = FinanceStatementGroup.OperatingExpenses }, Books.Maker)));
        var accounts = Good(await Accounts(a => a.List(group, Books.Maker)));
        Good(await Accounts(a => a.SetMatches(group, company, new() { Matches = [new() { AccountId = hidden, GroupAccountId = accounts.Single(item => item.Number == "6200").Id }] }, Books.Maker)));
        await Enter(company, Day(1, 5), ("6998", 321), ("1000", -321));
        await Agree(parent, Deal(Kind.Services, company, true, Day(1, 10), 100));
        var sent = await Send(company, Deal(Kind.Services, parent, true, Day(1, 11), 55));
        Good(await Accounts(async a => await a.CreateEntry(group, new() { RequestId = Guid.NewGuid(), Date = Day(1, 20), Reason = "Fair value", CompanyId = company, Lines = [new() { GroupAccountId = accounts[0].Id, Debit = 9 }, new() { Line = FinanceGroupLine.Goodwill, Credit = 9 }] }, Books.Maker)));

        var (nobody, member, stranger) = (await Books.Person(Keys), await Books.Person(Keys), await Books.Person(Keys));
        Good(await Groups(g => g.SetPeople(group, new() { UserIds = [Books.Maker, Books.Checker, nobody, member] }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(parent, new() { UserIds = [Books.Maker, Books.Checker, member] }, Books.Maker)));
        string[] names;
        await using (var db = Books.Open())
        {
            var lines = await db.FinanceEntryLines.Where(line => line.Entry.CompanyId == company).Select(line => new { line.Id, line.EntryId, line.AccountId }).ToListAsync();
            names = [secret, await db.FinanceCompanies.Where(item => item.Id == company).Select(item => item.LegalName).SingleAsync(), company.ToString(), hidden.ToString(),
                .. lines.SelectMany(line => new[] { line.Id.ToString(), line.EntryId.ToString(), line.AccountId.ToString() }).Distinct()];
        }
        void Silent(object answer) { var text = JsonSerializer.Serialize(answer); Assert.All(names, name => Assert.DoesNotContain(name, text)); }

        // Publish one version while both companies may be seen by its makers, so that an old version is tried too.
        Good(await Dealings(d => d.Accept(parent, sent, new() { Version = 1 }, Books.Checker)));
        var report = Good(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)));
        Good(await Reports(r => r.Decide(group, report, FinanceDecision.Approved, null, Books.Checker)));
        var waits = await Send(company, Deal(Kind.Loan, parent, true, Day(1, 12), 77));
        var whole = await Combined(group, First, Day(1, 31));
        Assert.Contains(secret, JsonSerializer.Serialize(whole));

        foreach (var reader in new[] { nobody, member })
        {
            var shown = Good(await Reports(r => r.Statements(group, First, Day(1, 31), reader)));
            Holds(shown); Silent(shown);
            Assert.Equal(whole.ProfitAndLoss.Concat(whole.BalanceSheet).Select(row => (row.Label, row.Amount)), shown.ProfitAndLoss.Concat(shown.BalanceSheet).Select(row => (row.Label, row.Amount)));
            Assert.Equal(reader == nobody ? 1 : 2, shown.Columns.Count); Assert.Null(shown.Columns[^1].CompanyId);
            Assert.All(shown.ProfitAndLoss.Concat(shown.BalanceSheet).SelectMany(row => row.Details), detail => Assert.Equal((member, parent), (reader, detail.CompanyId)));
            Assert.All(shown.Problems, item => Assert.False(item.CompanyId == company || item.OtherCompanyId == company));
            Silent(Good(await Reports(r => r.Get(group, report, reader)))); Silent(Good(await Reports(r => r.Export(group, report, First, Day(1, 31), reader)))); Silent(Good(await Reports(r => r.Export(group, null, First, Day(1, 31), reader))));
            Silent(Good(await Reports(r => r.List(group, reader)))); Silent(await Groups(g => g.List(reader))); Silent(Good(await Groups(g => g.Rates(group, null, 1, 20, reader)))); Silent(Good(await Groups(g => g.Inflation(group, reader))));
            Silent(Good(await Accounts(a => a.List(group, reader)))); Silent(Good(await Accounts(a => a.Entries(group, null, 1, 20, reader)))); Silent(Good(await Dealings(d => d.Balances(group, Day(1, 31), reader)))); Silent(Good(await Groups(g => g.People(group, null, reader))));
            // Every way that names the company is closed, and looks the same as a company that does not exist.
            Refused(await Accounts(a => a.Matches(group, company, reader)), "FinanceLedger.Company"); Refused(await Accounts(a => a.SetMatches(group, company, new() { Matches = [new() { AccountId = hidden, GroupAccountId = accounts[0].Id }] }, reader)), "FinanceLedger.Company");
            Refused(await Groups(g => g.CreateChange(group, new() { CompanyId = company, Date = Day(5, 1), Share = 90, Price = 1, Reason = "X" }, reader)), "FinanceLedger.Company"); Refused(await Groups(g => g.AddCompany(group, new() { CompanyId = company }, reader)), "FinanceLedger.Company");
            Refused(await Accounts(a => a.CreateEntry(group, new() { RequestId = Guid.NewGuid(), Date = Day(1, 20), Reason = "X", CompanyId = company, Lines = [new() { GroupAccountId = accounts[0].Id, Debit = 9 }, new() { Line = FinanceGroupLine.Goodwill, Credit = 9 }] }, reader)), "FinanceLedger.Company");
            foreach (var answer in new[] { await Dealings(d => d.Approve(company, waits, new() { Version = 1 }, reader)), await Dealings(d => d.Accept(company, waits, new() { Version = 1 }, reader)), await Dealings(d => d.Withdraw(company, waits, new() { Version = 1, Reason = "X" }, reader)), await Dealings(d => d.Create(company, Deal(Kind.Loan, parent, true, Day(1, 12), 1), reader)) }) Refused(answer, "FinanceLedger.Company");
            Refused(await Dealings(d => d.List(company, null, null, null, 1, 20, reader)), "FinanceLedger.Company"); Refused(await Dealings(d => d.Get(company, waits, reader)), "FinanceLedger.Company"); Refused(await Dealings(d => d.Partners(company, reader)), "FinanceLedger.Company"); Refused(await Dealings(d => d.Stock(company, null, 1, 20, reader)), "FinanceLedger.Company");
            await using var db = Books.Open();
            Refused(await new FinanceStatements(db).ProfitAndLoss(company, First, End, null, null, reader), "FinanceLedger.Company"); Refused(await new FinanceStatements(db).Movements(company, hidden, null, End, 1, 20, reader), "FinanceLedger.Company"); Refused(await Books.Ledger(l => l.TrialBalance(company, End, reader)), "FinanceLedger.Company");
        }
        // A person of the parent sees the name of the company on a shared dealing, and never its entries or its account.
        var deal = Good(await Dealings(d => d.Get(parent, waits, member)));
        Assert.Empty(deal.Entries); Assert.DoesNotContain(secret, JsonSerializer.Serialize(deal));
        var accepted = Good(await Dealings(d => d.Get(parent, sent, member)));
        await using (var db = Books.Open()) Assert.All(accepted.Entries, entry => Assert.Equal(parent, db.FinanceEntries.Single(item => item.Id == entry.Id).CompanyId));
        // When the other books refuse, a person who may not open them learns only that they did.
        Good(await Books.Setup(s => s.SetAccountRole(company, Good(Books.Setup(x => x.Accounts(company, Books.Maker)).Result).Single(item => item.Number == "1000").Id, new() { Role = null, Version = 0 }, Books.Maker)));
        var refusal = await Dealings(d => d.Accept(parent, waits, new() { Version = 1 }, member));
        Refused(refusal, "FinanceLedger.NotPosted"); Assert.DoesNotContain("account", refusal.Errors[0].Description);

        // Belonging to a company gives nothing of the group, and belonging to neither gives nothing at all.
        Good(await Books.Setup(s => s.SetMembers(company, new() { UserIds = [Books.Maker, Books.Checker, stranger] }, Books.Maker)));
        Assert.Empty(await Groups(g => g.List(stranger)));
        Refused(await Reports(r => r.Statements(group, First, Day(1, 31), stranger)), "FinanceLedger.Group"); Refused(await Reports(r => r.Get(group, report, stranger)), "FinanceLedger.Group"); Refused(await Reports(r => r.Export(group, report, First, Day(1, 31), stranger)), "FinanceLedger.Group");
        Refused(await Reports(r => r.List(group, stranger)), "FinanceLedger.Group"); Refused(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, stranger)), "FinanceLedger.Group"); Refused(await Dealings(d => d.Balances(group, End, stranger)), "FinanceLedger.Group");
        Refused(await Accounts(a => a.List(group, stranger)), "FinanceLedger.Group"); Refused(await Accounts(a => a.Entries(group, null, 1, 20, stranger)), "FinanceLedger.Group"); Refused(await Accounts(a => a.Matches(group, company, stranger)), "FinanceLedger.Group"); Refused(await Groups(g => g.Rates(group, null, 1, 20, stranger)), "FinanceLedger.Group");
        Refused(await Groups(g => g.People(group, null, stranger)), "FinanceLedger.Group"); Refused(await Groups(g => g.Edit(group, new() { Name = "X" }, stranger)), "FinanceLedger.Group");
    }

    protected async Task Each_step_needs_its_own_key()
    {
        var (group, parent, company) = await Pair();
        var dealing = await Send(parent, Deal(Kind.Services, company, true, Day(1, 10), 100));
        async Task Needs<T>(string key, Func<Guid, Task<Result<T>>> work)
        {
            var person = await Books.Person(Keys.Where(item => item != key).ToArray());
            await using (var db = Books.Open())
            {
                db.FinanceGroupMembers.Add(new() { Id = Guid.NewGuid(), GroupId = group, UserId = person, CreatedAt = DateTime.UtcNow, CreatedById = Books.Maker });
                foreach (var side in new[] { parent, company }) db.FinanceCompanyMembers.Add(new() { Id = Guid.NewGuid(), CompanyId = side, UserId = person, CreatedAt = DateTime.UtcNow, CreatedById = Books.Maker });
                await db.SaveChangesAsync();
            }
            var answer = await work(person); Refused(answer, "FinanceLedger.Permission"); Assert.Contains(key, answer.Errors[0].Description);
        }
        var none = Guid.NewGuid(); FinanceDecisionRequest no = new() { Reason = "X" };
        await Needs(PermissionKeys.CanCreateFinanceGroup, p => Groups(g => g.Create(new() { Name = "X" }, p))); await Needs(PermissionKeys.CanEditFinanceGroupSettings, p => Groups(g => g.Edit(group, new() { Name = "X" }, p)));
        await Needs(PermissionKeys.CanAssignFinanceGroupAccess, p => Groups(g => g.SetPeople(group, new() { UserIds = [p] }, p))); await Needs(PermissionKeys.CanAddFinanceGroupCompany, p => Groups(g => g.AddCompany(group, new() { CompanyId = none }, p)));
        await Needs(PermissionKeys.CanDeleteFinancePracticeGroup, p => Groups(g => g.Delete(group, p))); await Needs(PermissionKeys.CanCreateFinanceGroupOwnership, p => Groups(g => g.CreateChange(group, new(), p)));
        await Needs(PermissionKeys.CanApproveFinanceGroupOwnership, p => Groups(g => g.DecideChange(group, none, FinanceDecision.Approved, null, p))); await Needs(PermissionKeys.CanRejectFinanceGroupOwnership, p => Groups(g => g.DecideChange(group, none, FinanceDecision.Rejected, no, p)));
        await Needs(PermissionKeys.CanCreateFinanceGroupRate, p => Groups(g => g.CreateRate(group, new(), p))); await Needs(PermissionKeys.CanApproveFinanceGroupRate, p => Groups(g => g.DecideRate(group, none, FinanceDecision.Approved, null, p))); await Needs(PermissionKeys.CanRejectFinanceGroupRate, p => Groups(g => g.DecideRate(group, none, FinanceDecision.Rejected, no, p)));
        await Needs(PermissionKeys.CanDecideFinanceGroupInflation, p => Groups(g => g.SetInflation(group, new(), p))); await Needs(PermissionKeys.CanCreateFinanceGroupAccount, p => Accounts(a => a.Create(group, new(), p))); await Needs(PermissionKeys.CanEditFinanceGroupAccount, p => Accounts(a => a.Edit(group, none, new(), p)));
        await Needs(PermissionKeys.CanEditFinanceGroupAccountMatches, p => Accounts(a => a.SetMatches(group, company, new(), p))); await Needs(PermissionKeys.CanCreateFinanceGroupEntry, p => Accounts(a => a.CreateEntry(group, new(), p)));
        await Needs(PermissionKeys.CanApproveFinanceGroupEntry, p => Accounts(a => a.DecideEntry(group, none, FinanceDecision.Approved, null, p))); await Needs(PermissionKeys.CanRejectFinanceGroupEntry, p => Accounts(a => a.DecideEntry(group, none, FinanceDecision.Rejected, no, p)));
        await Needs(PermissionKeys.CanPrepareFinanceGroupReport, p => Reports(r => r.Prepare(group, new(), p))); await Needs(PermissionKeys.CanPublishFinanceGroupReport, p => Reports(r => r.Decide(group, none, FinanceDecision.Approved, null, p))); await Needs(PermissionKeys.CanRejectFinanceGroupReport, p => Reports(r => r.Decide(group, none, FinanceDecision.Rejected, no, p)));
        await Needs(PermissionKeys.CanCreateFinanceGroupDealing, p => Dealings(d => d.Create(parent, new(), p))); await Needs(PermissionKeys.CanCreateFinanceGroupDealing, p => Dealings(d => d.Answer(parent, dealing, new() { Reason = "X" }, p))); await Needs(PermissionKeys.CanApproveFinanceGroupDealing, p => Dealings(d => d.Approve(parent, dealing, new(), p)));
        await Needs(PermissionKeys.CanAcceptFinanceGroupDealing, p => Dealings(d => d.Accept(company, dealing, new() { Version = 1 }, p))); await Needs(PermissionKeys.CanDisputeFinanceGroupDealing, p => Dealings(d => d.Dispute(company, dealing, new() { Version = 1, Reason = "X" }, p))); await Needs(PermissionKeys.CanWithdrawFinanceGroupDealing, p => Dealings(d => d.Withdraw(parent, dealing, new() { Version = 1, Reason = "X" }, p)));
        await Needs(PermissionKeys.CanRequestFinanceGroupDealingCancellation, p => Dealings(d => d.AskCancellation(parent, dealing, new() { Reason = "X" }, p))); await Needs(PermissionKeys.CanAcceptFinanceGroupDealingCancellation, p => Dealings(d => d.AnswerCancellation(company, dealing, new(), p)));
    }

    protected async Task Groups_shares_and_rates_refuse_what_could_not_be_combined()
    {
        var (group, parent, company) = await Pair(share: 80, price: 8_000);
        CreateFinanceOwnershipChangeRequest Change(DateOnly date, decimal share, decimal price, bool post = true) => new() { CompanyId = company, Date = date, Share = share, Price = price, PostInBooks = post, Reason = "X" };
        foreach (var (wrong, code) in new[] { (Change(Day(2, 1), 50, 1), "FinanceLedger.Share"), (Change(Day(2, 1), 101, 1), "FinanceLedger.Share"), (Change(Day(2, 1), 80, 0), "FinanceLedger.Share"), (Change(Day(2, 1), 70, 1, false), "FinanceLedger.Share"), (Change(Day(1, 2), 90, 1), "FinanceLedger.OwnershipDate"), (Change(new(2030, 1, 1), 90, 1), "FinanceLedger.Period"), (Change(Day(2, 1), 90, -1), "FinanceLedger.Price") })
            Refused(await Groups(g => g.CreateChange(group, wrong, Books.Maker)), code);
        var waits = Good(await Groups(g => g.CreateChange(group, Change(Day(2, 1), 90, 500), Books.Maker)));
        Refused(await Groups(g => g.CreateChange(group, Change(Day(3, 1), 95, 500), Books.Maker)), "FinanceLedger.OwnershipWaiting"); Refused(await Groups(g => g.DecideChange(group, waits, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Groups(g => g.DecideChange(group, waits, FinanceDecision.Rejected, new() { Reason = "No" }, Books.Checker)));
        await Agree(parent, Deal(Kind.Services, company, true, Day(3, 1), 5));
        Refused(await Groups(g => g.CreateChange(group, Change(Day(2, 1), 0, 500), Books.Maker)), "FinanceLedger.OwnershipDate");
        Refused(await Groups(g => g.AddCompany(group, new() { CompanyId = company }, Books.Maker)), "FinanceLedger.InGroup"); Refused(await Groups(g => g.Create(new() { Name = "Other", CurrencyId = Books.Dollar, ParentCompanyId = company, Date = First }, Books.Maker)), "FinanceLedger.InGroup");
        CreateFinanceGroupRateRequest rate = new() { Kind = FinanceGroupRateKind.MonthAverage, Date = Day(1, 15), BaseCurrencyId = Books.Dollar, QuoteCurrencyId = Books.Cedi, Rate = 12, Source = "X" };
        var made = Good(await Groups(g => g.CreateRate(group, rate, Books.Maker))); Refused(await Groups(g => g.DecideRate(group, made, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        (rate.Date, rate.BaseCurrencyId, rate.QuoteCurrencyId, rate.Rate) = (Day(1, 20), Books.Cedi, Books.Dollar, 0.08m); Refused(await Groups(g => g.CreateRate(group, rate, Books.Maker)), "FinanceLedger.RateDay");
        rate.QuoteCurrencyId = Books.Cedi; Refused(await Groups(g => g.CreateRate(group, rate, Books.Maker)), "FinanceLedger.RateCurrencies");
        Refused(await Reports(r => r.Statements(group, Day(2, 1), Day(1, 1), Books.Maker)), "FinanceLedger.StatementDates");
        var service = Deal(Kind.Services, parent, true, Day(1, 1), 5); Refused(await Dealings(d => d.Create(company, service, Books.Maker)), "FinanceLedger.NotInGroup");
        var dividend = Deal(Kind.Dividend, company, false, Day(1, 5), 5); Refused(await Dealings(d => d.Create(parent, dividend, Books.Maker)), "FinanceLedger.Dealing");
        Refused(await Dealings(d => d.Create(parent, Deal(Kind.Loan, parent, true, Day(1, 5), 5), Books.Maker)), "FinanceLedger.OtherCompany"); Refused(await Dealings(d => d.Create(parent, Deal(Kind.Loan, Books.Company, true, Day(1, 5), 5), Books.Maker)), "FinanceLedger.OtherCompany");
    }

    /// <summary>The month close waits for an answer, and a company alone never hears of groups.</summary>
    protected async Task A_company_alone_never_sees_a_group_and_one_in_a_group_answers_before_it_closes()
    {
        var alone = await Company("trading", Books.Dollar);
        Assert.DoesNotContain(Good(await Books.Begin(s => s.Readiness(alone, End, Books.Maker))).Checks, item => item.Code is FinanceCheckCode.GroupAccounts or FinanceCheckCode.GroupDealings);
        Assert.Empty(Good(await Dealings(d => d.Partners(alone, Books.Maker)))); Refused(await Dealings(d => d.Create(alone, Deal(Kind.Loan, Books.Company, true, Day(1, 5), 5), Books.Maker)), "FinanceLedger.NotInGroup");
        var (_, parent, company) = await Pair();
        await Send(parent, Deal(Kind.Services, company, true, Day(1, 10), 100));
        await using var db = Books.Open();
        foreach (var (id, month, state) in new[] { (parent, 1, FinanceCloseState.Blocked), (company, 1, FinanceCloseState.Blocked), (alone, 1, FinanceCloseState.Ready) })
        {
            var period = await db.FinancePeriods.SingleAsync(item => item.CompanyId == id && item.Number == month);
            Assert.Equal(state, (await new GroupDealingsAnswered(db).Look(new(await db.FinanceCompanies.SingleAsync(item => item.Id == id), period, End))).State);
        }
        Assert.Equal(FinanceCheckState.Attention, Good(await Books.Begin(s => s.Readiness(company, End, Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.GroupDealings).State);
    }

    /// <summary>
    /// A made-up half year with three companies, two currencies, outside owners and every kind of dealing. For any days, the
    /// combined figures must equal what is added up here from plain entry lines, without the code that combines.
    /// </summary>
    protected async Task Random_dealings_keep_both_books_equal_and_the_statements_balanced(int seed)
    {
        var random = new Random(seed);
        var (group, parent, second) = await Pair("pharmaceutical", share: 75, price: 9_000);
        var third = await Company("trading", Books.Cedi);
        await Enter(third, First, ("1000", 60_000), ("3000", -60_000));
        Good(await Groups(g => g.AddCompany(group, new() { CompanyId = third }, Books.Maker))); await Share(group, third, Day(1, 2), 60, 4_000);
        Guid[] companies = [parent, second, third];
        await Rate(group, FinanceGroupRateKind.Day, Day(1, 2), 12m);
        for (var month = 1; month <= 4; month++)
        {
            var (last, rate) = (new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1), 12m + random.Next(-20, 60) / 10m);
            foreach (var id in companies) { foreach (var day in new[] { 1, 8, 15, 22 }) await Books.Rate(rate + day / 100m, new(2026, month, day), id); await Books.Rate(rate + 0.3m, last, id); }
            await Rate(group, FinanceGroupRateKind.Day, last, rate + 0.3m); await Rate(group, FinanceGroupRateKind.MonthAverage, last, rate + 0.1m);
        }
        await Make(parent, "B-1", "M1", 6_000); await Make(second, "B-2", "M2", 4_700, 900);
        var held = new Dictionary<(Guid, string), decimal>(); var open = new List<(Guid Id, Guid Claim, Guid Debt, Guid Currency)>(); var number = 0;
        for (var step = 0; step < 26; step++)
        {
            var date = Day(1, 7).AddDays(step * 4);
            var one = companies[random.Next(3)]; var two = companies.Where(id => id != one).ElementAt(random.Next(2));
            var currency = random.Next(2) == 0 ? Books.Dollar : Books.Cedi; var amount = random.Next(100, 90_000) / 100m;
            switch (random.Next(7))
            {
                case 0: open.Add((await Agree(one, Deal(Kind.Services, two, true, date, amount, currency)), one, two, currency)); break;
                case 1: open.Add((await Agree(two, Deal(Kind.Interest, one, false, date, amount, currency)), one, two, currency)); break;
                case 2: open.Add((await Agree(one, Deal(Kind.Loan, two, true, date, amount, currency)), one, two, currency)); break;
                case 3 or 4:
                    var (seller, batch) = random.Next(2) == 0 ? (parent, "B-1") : (second, "B-2"); var buyer = companies.Where(id => id != seller).ElementAt(random.Next(2)); var packs = random.Next(5, 60);
                    open.Add((await SellInside(seller, buyer, date, batch, packs, packs * random.Next(400, 1_200) / 100m, currency), seller, buyer, currency));
                    var key = FinanceDealings.BuyerKey(await LotOf(seller, batch)); var lot = Lot(key, packs, item: "tablets", unit: "pack");
                    if (buyer != third) { await Say(Goods(buyer, FinanceEventType.QualityDecided, $"Q-{++number}", date, new() { Lots = [lot] })); break; }
                    held[(buyer, key)] = held.GetValueOrDefault((buyer, key)) + packs;
                    break;
                case 5 when held.Count > 0:
                    var ((owner, from), there) = held.ElementAt(random.Next(held.Count)); var part = random.Next(1, (int)there + 1);
                    var sale = Goods(owner, FinanceEventType.GoodsDelivered, $"S-{++number}", date, new() { Lots = [Lot(from, part, item: "tablets", unit: "pack")] }, part * 90, Books.Cedi);
                    if (random.Next(4) == 0) sale = Goods(owner, FinanceEventType.StockWrittenOff, $"X-{number}", date, new() { Lots = [Lot(from, part, item: "tablets", unit: "pack")] });
                    await Say(sale);
                    if (there == part) held.Remove((owner, from)); else held[(owner, from)] = there - part;
                    break;
                default:
                    if (open.Count == 0) break;
                    var due = open[random.Next(open.Count)]; var left = (await Look(due.Claim, due.Id)).Open;
                    if (left > 0) await Settle(due.Claim, due.Debt, date, (due.Id, random.Next(2) == 0 || left < 1 ? left : Math.Round(left / 3, 2)));
                    break;
            }
        }
        await Balanced(group, Day(1, 31), Day(2, 14), Day(3, 31), Day(4, 30));
        foreach (var id in companies) await Agrees(id, Day(2, 28), Day(4, 30));
        decimal profits = 0;
        foreach (var month in new[] { 1, 2, 3, 4 })
        {
            var (from, to) = (new DateOnly(2026, month, 1), new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1));
            var report = await Combined(group, from, to); profits += Owners(report);
            // Months added together are the results so far.
            var year = await Combined(group, First, to);
            Assert.True(Math.Abs(profits - Owners(year)) <= 0.10m, $"{month}: {profits} and {Owners(year)}");
            Assert.True(Math.Abs(Row(report, "Total equity") - Row(year, "Total equity")) <= 0.10m);
            foreach (var gone in new[] { "Owed by group companies", "Owed to group companies", "Sales and income from group companies", "Costs from group companies", "Shares in group companies" }) Assert.Equal((gone, 0m), (gone, Row(report, gone)));
            await Oracle(group, year, companies, to);
        }
    }

    /// <summary>What outsiders hold and owe, and the net assets of each company, straight from the lines.</summary>
    private async Task Oracle(Guid group, FinanceGroupReportDto report, Guid[] companies, DateOnly day)
    {
        await using var db = Books.Open();
        var closing = await db.FinanceGroupRates.Where(item => item.GroupId == group && item.Kind == FinanceGroupRateKind.Day && item.Date == day).Select(item => item.Rate).SingleAsync();
        decimal bank = 0, outside = 0;
        foreach (var id in companies)
        {
            var lines = await db.FinanceEntryLines.Where(line => line.Entry.CompanyId == id && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= day).Select(line => new { line.Account.Number, line.Account.Type, Amount = line.Debit - line.Credit }).ToListAsync();
            var rate = id == companies[2] ? closing : 1;
            bank += lines.Where(line => line.Number == "1000").Sum(line => line.Amount) / rate;
            outside += (id == companies[1] ? 0.25m : id == companies[2] ? 0.40m : 0) * lines.Where(line => line.Type is FinanceAccountType.Asset or FinanceAccountType.Liability).Sum(line => line.Amount) / rate;
        }
        // The outside owners of a seller also wait for their part of the profit left in stock.
        var waiting = report.Adjustments.Where(item => item.Kind == FinanceGroupAdjustmentKind.ProfitInStock).SelectMany(item => item.Lines).Where(line => line.Line == FinanceGroupLine.OutsideOwners).Sum(line => line.Amount);
        Assert.True(Math.Abs(bank - Row(report, "Bank")) <= 0.03m, $"Bank {bank} and {Row(report, "Bank")}");
        Assert.True(Math.Abs(outside - waiting - Line(report, FinanceGroupLine.OutsideOwners)) <= 0.10m, $"Outside owners {outside - waiting} and {Line(report, FinanceGroupLine.OutsideOwners)}");
        var stock = report.Adjustments.Where(item => item.Kind == FinanceGroupAdjustmentKind.ProfitInStock && item.CompanyId == companies[1]).SelectMany(item => item.Lines).Where(line => line.Number is { } number && number.StartsWith("12")).Sum(line => line.Amount);
        Assert.True(Math.Abs(-stock * 0.25m - waiting) <= 0.05m, $"{stock} and {waiting}");
    }
}

public class FinanceGroupTests : FinanceGroupRules, IAsyncLifetime
{
    public Task InitializeAsync() { Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Rule_profit_on_goods_still_in_the_group_waits_until_they_are_sold_outside() => Profit_on_goods_still_in_the_group_waits_until_they_are_sold_outside();
    [Fact] public Task Rule_profit_in_stock_follows_a_batch_into_production_and_to_a_third_company() => Profit_in_stock_follows_a_batch_into_production_and_to_a_third_company();
    [Fact] public Task Rule_a_company_in_another_currency_is_translated_and_the_difference_is_equity() => A_company_in_another_currency_is_translated_and_the_difference_is_equity();
    [Fact] public Task Rule_a_loan_between_companies_cancels_and_leaves_the_exchange_result() => A_loan_between_companies_cancels_and_leaves_the_exchange_result();
    [Fact] public Task Rule_shares_have_dates_and_earlier_reports_stay_as_they_were() => Shares_have_dates_and_earlier_reports_stay_as_they_were();
    [Fact] public Task Rule_dealings_inside_the_group_leave_the_combined_result() => Dealings_inside_the_group_leave_the_combined_result();
    [Fact] public Task Rule_outside_owners_of_the_seller_share_its_profit_left_in_stock_and_group_entries() => Outside_owners_of_the_seller_share_its_profit_left_in_stock_and_group_entries();
    [Fact] public Task Rule_what_is_missing_is_named_and_stops_the_report() => What_is_missing_is_named_and_stops_the_report();
    [Fact] public Task Rule_a_version_is_published_by_another_person_and_never_changes() => A_version_is_published_by_another_person_and_never_changes();
    [Fact] public Task Rule_a_dealing_is_posted_in_both_books_only_when_the_other_company_accepts() => A_dealing_is_posted_in_both_books_only_when_the_other_company_accepts();
    [Fact] public Task Rule_settlements_never_take_more_than_is_open_and_the_last_takes_the_rest() => Settlements_never_take_more_than_is_open_and_the_last_takes_the_rest();
    [Fact] public Task Rule_goods_from_a_group_company_wait_in_quarantine_and_a_cancelled_sale_gives_them_back() => Goods_from_a_group_company_wait_in_quarantine_and_a_cancelled_sale_gives_them_back();
    [Fact] public Task Rule_combined_figures_never_open_a_company_the_viewer_does_not_belong_to() => Combined_figures_never_open_a_company_the_viewer_does_not_belong_to();
    [Fact] public Task Rule_each_step_needs_its_own_key() => Each_step_needs_its_own_key();
    [Fact] public Task Rule_groups_shares_and_rates_refuse_what_could_not_be_combined() => Groups_shares_and_rates_refuse_what_could_not_be_combined();
    [Fact] public Task Rule_a_company_alone_never_sees_a_group_and_one_in_a_group_answers_before_it_closes() => A_company_alone_never_sees_a_group_and_one_in_a_group_answers_before_it_closes();
    [Theory, InlineData(120), InlineData(121), InlineData(122), InlineData(123)] public Task Rule_random_dealings(int seed) => Random_dealings_keep_both_books_equal_and_the_statements_balanced(seed);

    public static TheoryData<Type, string> Actions()
    {
        var data = new TheoryData<Type, string>();
        foreach (var controller in new[] { typeof(FinanceGroupsController), typeof(FinanceDealingsController) })
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)) data.Add(controller, action.Name);
        return data;
    }

    [Theory, MemberData(nameof(Actions))]
    public void Every_action_needs_one_key_of_its_own_area(Type controller, string action)
    {
        var method = controller.GetMethod(action)!;
        var policy = Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy!;
        Assert.StartsWith("Can", policy); Assert.Matches("FinanceGroup|FinancePracticeGroup", policy); Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == policy);
        // Looking and changing never share a key.
        var reads = method.GetCustomAttributes<HttpMethodAttribute>().Single().HttpMethods.Single() == "GET";
        if (!reads) Assert.DoesNotContain("CanView", policy);
    }
}

/// <summary>The same rules on real PostgreSQL, with the tables and triggers made by the migrations.</summary>
public class FinanceGroupPostgresTests(FinanceLedgerDatabase database) : FinanceGroupRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Rule_profit_on_goods_still_in_the_group_waits_until_they_are_sold_outside() => Run(Profit_on_goods_still_in_the_group_waits_until_they_are_sold_outside);
    [FinanceLedgerPostgresFact] public Task Rule_profit_in_stock_follows_a_batch_into_production_and_to_a_third_company() => Run(Profit_in_stock_follows_a_batch_into_production_and_to_a_third_company);
    [FinanceLedgerPostgresFact] public Task Rule_a_company_in_another_currency_is_translated_and_the_difference_is_equity() => Run(A_company_in_another_currency_is_translated_and_the_difference_is_equity);
    [FinanceLedgerPostgresFact] public Task Rule_a_loan_between_companies_cancels_and_leaves_the_exchange_result() => Run(A_loan_between_companies_cancels_and_leaves_the_exchange_result);
    [FinanceLedgerPostgresFact] public Task Rule_shares_have_dates_and_earlier_reports_stay_as_they_were() => Run(Shares_have_dates_and_earlier_reports_stay_as_they_were);
    [FinanceLedgerPostgresFact] public Task Rule_dealings_inside_the_group_leave_the_combined_result() => Run(Dealings_inside_the_group_leave_the_combined_result);
    [FinanceLedgerPostgresFact] public Task Rule_outside_owners_of_the_seller_share_its_profit_left_in_stock_and_group_entries() => Run(Outside_owners_of_the_seller_share_its_profit_left_in_stock_and_group_entries);
    [FinanceLedgerPostgresFact] public Task Rule_what_is_missing_is_named_and_stops_the_report() => Run(What_is_missing_is_named_and_stops_the_report);
    [FinanceLedgerPostgresFact] public Task Rule_a_version_is_published_by_another_person_and_never_changes() => Run(A_version_is_published_by_another_person_and_never_changes);
    [FinanceLedgerPostgresFact] public Task Rule_a_dealing_is_posted_in_both_books_only_when_the_other_company_accepts() => Run(A_dealing_is_posted_in_both_books_only_when_the_other_company_accepts);
    [FinanceLedgerPostgresFact] public Task Rule_settlements_never_take_more_than_is_open_and_the_last_takes_the_rest() => Run(Settlements_never_take_more_than_is_open_and_the_last_takes_the_rest);
    [FinanceLedgerPostgresFact] public Task Rule_goods_from_a_group_company_wait_in_quarantine_and_a_cancelled_sale_gives_them_back() => Run(Goods_from_a_group_company_wait_in_quarantine_and_a_cancelled_sale_gives_them_back);
    [FinanceLedgerPostgresFact] public Task Rule_combined_figures_never_open_a_company_the_viewer_does_not_belong_to() => Run(Combined_figures_never_open_a_company_the_viewer_does_not_belong_to);
    [FinanceLedgerPostgresFact] public Task Rule_each_step_needs_its_own_key() => Run(Each_step_needs_its_own_key);
    [FinanceLedgerPostgresFact] public Task Rule_groups_shares_and_rates_refuse_what_could_not_be_combined() => Run(Groups_shares_and_rates_refuse_what_could_not_be_combined);
    [FinanceLedgerPostgresFact] public Task Rule_a_company_alone_never_sees_a_group_and_one_in_a_group_answers_before_it_closes() => Run(A_company_alone_never_sees_a_group_and_one_in_a_group_answers_before_it_closes);
    [FinanceLedgerPostgresFact] public Task Rule_random_dealings() => Run(() => Random_dealings_keep_both_books_equal_and_the_statements_balanced(20_261_224));

    private async Task Stopped(string sql, string state = "FL001")
    {
        await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
        var error = await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql); await transaction.CommitAsync(); });
        Assert.Equal((sql, state), (sql, error.SqlState));
    }

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_make_the_two_sides_differ_or_change_what_was_decided() => Run(async () =>
    {
        var (group, parent, company) = await Pair();
        var sent = await Send(parent, Deal(Kind.Services, company, true, Day(1, 10), 100)); var done = await Agree(parent, Deal(Kind.Services, company, true, Day(1, 10), 100));
        var paid = await Settle(parent, company, Day(1, 12), (done, 60)); var draft = Good(await Dealings(d => d.Create(parent, Deal(Kind.Loan, company, true, Day(1, 10), 5), Books.Maker)));
        await Rate(group, FinanceGroupRateKind.Day, Day(1, 31), 12); var report = Good(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 2) }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceDealings" SET "Status" = 2, "AcceptedById" = '{Books.Checker}' WHERE "Id" = '{sent}'""");
        await Stopped($"""UPDATE "FinanceDealings" SET "Amount" = 1 WHERE "Id" = '{done}'"""); await Stopped($"""UPDATE "FinanceDealings" SET "Status" = 0 WHERE "Id" = '{done}'""");
        await Stopped($"""UPDATE "FinanceDealings" SET "Status" = 1, "ApprovedById" = '{Books.Maker}' WHERE "Id" = '{draft}'"""); await Stopped($"""UPDATE "FinanceDealings" SET "Status" = 2 WHERE "Id" = '{draft}'""");
        await Stopped($"""UPDATE "FinanceDealings" SET "Status" = 5, "CancelAskedById" = '{Books.Maker}', "CancelAcceptedById" = '{Books.Checker}' WHERE "Id" = '{paid}'""");
        await Stopped($"""UPDATE "FinanceDealingParts" SET "Amount" = 1 WHERE "DealingId" = '{paid}'"""); await Stopped($"""INSERT INTO "FinanceDealingParts" ("Id", "DealingId", "SettlesId", "Amount", "ClaimLedger", "DebtLedger") VALUES (gen_random_uuid(), '{paid}', '{sent}', 1, 0, 0)""");
        await Stopped($"""UPDATE "FinanceDealingPostings" SET "CompanyId" = '{company}' WHERE "DealingId" = '{done}'""");
        await Stopped($"""UPDATE "FinanceOwnershipChanges" SET "Share" = 90 WHERE "CompanyId" = '{company}'"""); await Stopped($"""UPDATE "FinanceGroupRates" SET "Rate" = 9 WHERE "GroupId" = '{group}'""");
        await Stopped($"UPDATE \"FinanceGroupReports\" SET \"Content\" = jsonb_build_object() WHERE \"Id\" = '{report}'"); await Stopped($"""UPDATE "FinanceGroupReports" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = '{Books.Maker}' WHERE "Id" = '{report}'""");
        await Stopped($"""UPDATE "FinanceGroups" SET "ParentCompanyId" = '{company}' WHERE "Id" = '{group}'"""); await Stopped($"""UPDATE "FinanceGroupCompanies" SET "GroupId" = gen_random_uuid() WHERE "CompanyId" = '{company}'""");
        await Stopped($"""INSERT INTO "FinanceOwnershipChanges" ("Id", "GroupId", "CompanyId", "Date", "Share", "Price", "Cost", "PostInBooks", "Reason", "Status", "CreatedAt", "CreatedById") VALUES (gen_random_uuid(), '{group}', '{company}', '2026-05-01', 100, 0, 0, false, 'X', 1, now(), '{Books.Maker}')""");
        // A posted entry on the shared accounts that no dealing made.
        await Stopped($"""
            INSERT INTO "FinanceEntries" ("Id", "CompanyId", "RequestId", "Date", "PeriodId", "Reason", "Kind", "Status", "CreatedAt", "CreatedById") SELECT '{draft}', '{parent}', gen_random_uuid(), '2026-01-15', "Id", 'X', 0, 0, now(), '{Books.Maker}' FROM "FinancePeriods" WHERE "CompanyId" = '{parent}' AND "Number" = 1;
            INSERT INTO "FinanceEntryLines" ("Id", "EntryId", "Order", "AccountId", "CurrencyId", "CurrencyAmount", "Debit", "Credit") SELECT gen_random_uuid(), '{draft}', row_number() OVER (ORDER BY "Number"), "Id", '{Books.Dollar}', 1, CASE "Number" WHEN '1170' THEN 1 ELSE 0 END, CASE "Number" WHEN '1170' THEN 0 ELSE 1 END FROM "FinanceAccounts" WHERE "CompanyId" = '{parent}' AND "Number" IN ('1000', '1170');
            UPDATE "FinanceEntries" SET "Status" = 1, "Number" = 9999, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{draft}';
            """);
        foreach (var table in new[] { "FinanceDealings", "FinanceOwnershipChanges", "FinanceGroupReports", "FinanceGroupCompanies", "FinanceGroupAccounts", "FinanceGroupAccountMatches", "FinanceGroupRates" })
        {
            await Stopped($"""DELETE FROM "{table}" WHERE "GroupId" = '{group}'"""); await Stopped($"""TRUNCATE "{table}" CASCADE""");
        }
        Assert.Equal(40m, (await Look(parent, done)).Open);
    });

    [FinanceLedgerPostgresFact]
    public Task The_same_dealing_accepted_by_many_at_once_is_posted_once_and_promises_never_overlap() => Run(async () =>
    {
        var (group, parent, company) = await Pair();
        var people = new List<Guid>();
        for (var i = 0; i < 6; i++) people.Add(await Books.Person(Keys));
        foreach (var side in new[] { parent, company }) Good(await Books.Setup(s => s.SetMembers(side, new() { UserIds = [Books.Maker, Books.Checker, .. people] }, Books.Maker)));
        var id = await Send(parent, Deal(Kind.Services, company, true, Day(1, 10), 100));
        Assert.Single(await Task.WhenAll(people.Select(person => Dealings(d => d.Accept(company, id, new() { Version = 1 }, person)))), answer => answer.IsSuccess);
        // Both ways at once: the locks are taken in one order, so nothing waits for ever.
        var many = new List<(Guid Id, Guid Accepts)>();
        for (var i = 0; i < 8; i++) { var (from, to) = i % 2 == 0 ? (parent, company) : (company, parent); many.Add((await Send(from, Deal(Kind.Loan, to, true, Day(1, 11), 10 + i)), to)); }
        Assert.All(await Task.WhenAll(many.Select((item, i) => Dealings(d => d.Accept(item.Accepts, item.Id, new() { Version = 1 }, people[i % 6])))), answer => Good(answer));
        var asked = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => { var part = Deal(Kind.Payment, company, true, Day(1, 12), 0); part.Parts = [new() { DealingId = id, Amount = 40 }]; return Dealings(d => d.Create(parent, part, Books.Maker)); }));
        Assert.Equal(2, asked.Count(answer => answer.IsSuccess));
        await Balanced(group, Day(1, 10), Day(1, 11), End); Assert.Equal(2, await database.Open().FinanceDealingPostings.CountAsync(item => item.DealingId == id));
    });

    [FinanceLedgerPostgresFact]
    public Task A_practice_group_can_be_removed_and_its_companies_reset() => Run(async () =>
    {
        var (group, parent, company) = await Pair(); var (other, _, _) = await Pair();
        var done = await Agree(parent, Deal(Kind.Services, company, true, Day(1, 10), 100)); await Settle(parent, company, Day(1, 12), (done, 60));
        Good(await Reports(r => r.Prepare(group, new() { From = First, To = Day(1, 31) }, Books.Maker)));
        Refused(await Practice(p => p.Reset(company, Books.Maker)), "FinanceLedger.InGroup");
        Good(await Groups(g => g.Delete(group, Books.Maker)));
        Assert.Equal([other], (await Groups(g => g.List(Books.Maker))).Select(item => item.Id));
        foreach (var id in new[] { parent, company }) { Good(await Practice(p => p.Reset(id, Books.Maker))); Assert.Empty(await Books.Balances(id, End)); }
        await Combined(other, First, Day(1, 31));
    });
}
