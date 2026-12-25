using System.Text.Json;
using APP.Services.FinanceLedger;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Use = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

/// <summary>What the payroll tests share: example R of FIN-R16 as a sheet and as an ORYX run, with invented people.</summary>
public abstract class FinancePayrollBase : FinanceOpenItemRules
{
    private protected const string Production = "Tablet production", Quality = "Quality", Administration = "Administration", Line = "Tablet line";
    private protected static readonly DateOnly MonthEnd = new(2026, 1, 31);

    private protected async Task<T> Payrolls<T>(Func<FinancePayrolls, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }
    private protected async Task<T> Setup<T>(Func<FinancePayrollSetup, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Provisions<T>(Func<FinanceStaffProvisions, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }
    private protected async Task<T> Labour<T>(Func<FinanceLabourCosts, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> ProductionRates<T>(Func<FinanceProductionRates, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }

    private protected async Task<Dictionary<Use, Guid>> Uses(Guid id) => Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Where(item => item.Role is not null).ToDictionary(item => item.Role!.Value, item => item.Id);

    /// <summary>Dollar books with the usual items, a labour rate and three departments. Production goes to labour, quality to an expense of its own.</summary>
    private protected async Task<Guid> Ready(params (string Name, Guid? Oryx)[] oryx)
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Books.Rate(12.5m, new(2026, 1, 28), id);
        Assert.Equal(14, Good(await Setup(s => s.AddUsualItems(id, Books.Maker))));
        Assert.Equal(0, Good(await Setup(s => s.AddUsualItems(id, Books.Maker))));
        var rate = Good(await ProductionRates(r => r.Create(id, new() { WorkCentre = Line, MonthlyCost = 5_000, NormalHours = 500, FromDate = new(2026, 1, 1) }, Books.Maker)));
        Good(await ProductionRates(r => r.Decide(id, rate, FinanceDecision.Approved, null, Books.Checker)));
        var uses = await Uses(id);
        var lab = Good(await Books.Setup(s => s.CreateAccount(id, new() { Number = "6950", Name = "Quality staff", Type = FinanceAccountType.Expense }, Books.Maker)));
        Guid? Of(string name) => oryx.FirstOrDefault(item => item.Name == name).Oryx;
        await Department(id, Production, Of(Production), (uses[Use.LabourPool], Line, 100));
        await Department(id, Quality, Of(Quality), (lab, null, 100));
        await Department(id, Administration, Of(Administration), (uses[Use.StaffCosts], null, 100));
        return id;
    }

    private protected async Task<Guid> Department(Guid id, string name, Guid? oryx, params (Guid Account, string Centre, decimal Percent)[] parts) => Good(await Setup(s => s.SaveDepartment(id, new()
    {
        Name = name, DepartmentId = oryx, Parts = parts.Select(item => new FinancePayDepartmentPart { AccountId = item.Account, WorkCentre = item.Centre, Percent = item.Percent }).ToList(),
    }, Books.Maker)));

    private protected static IFormFile Sheet(params (string Department, string Code, int People, decimal Amount)[] rows) => File(sheet =>
    {
        for (var i = 0; i < rows.Length; i++)
            (sheet.Cells[i + 2, 1].Value, sheet.Cells[i + 2, 2].Value, sheet.Cells[i + 2, 3].Value, sheet.Cells[i + 2, 4].Value) = (rows[i].Department, rows[i].Code, rows[i].People, rows[i].Amount);
    });

    private protected static IFormFile File(Action<ExcelWorksheet> fill, string[] titles = null)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();
        var sheet = package.Workbook.Worksheets.Add("Totals");
        titles ??= ["Department", "Pay item", "People", "Amount"];
        for (var i = 0; i < titles.Length; i++) sheet.Cells[1, i + 1].Value = titles[i];
        fill(sheet);
        var content = package.GetAsByteArray();
        return new FormFile(new MemoryStream(content), 0, content.Length, "file", "payroll.xlsx");
    }

    /// <summary>Example R: 80,000 basic, 15,000 allowances and 5,000 overtime, shared 60, 20 and 20 percent.</summary>
    private protected static (string, string, int, decimal)[] ExampleR(decimal part = 1)
    {
        var rows = new List<(string, string, int, decimal)>();
        foreach (var (name, share, people) in new[] { (Production, 0.6m, 30), (Quality, 0.2m, 10), (Administration, 0.2m, 10) })
            rows.AddRange(new[] { ("BASIC", 80_000m), ("ALLOWANCES", 15_000m), ("OVERTIME", 5_000m), ("SSNIT-EMPLOYER", 6_400m), ("TIER-2", 4_000m) }.Select(item => (name, item.Item1, people, item.Item2 * share * part)));
        rows.AddRange([(null, "PAYE", 50, 14_000 * part), (null, "SSNIT-STAFF", 50, 4_400 * part), (null, "LOAN-REPAYMENT", 8, 2_000 * part), (null, "UNION-DUES", 20, 500 * part)]);
        return [.. rows];
    }

    private protected UploadFinancePayrollRequest Form(string reference, IFormFile file, decimal net, int people = 50, DateOnly? end = null, FinancePayrollKind kind = FinancePayrollKind.Regular, Guid? corrects = null, string group = null)
    {
        var last = end ?? MonthEnd;
        return new()
        {
            RequestId = Guid.NewGuid(), Kind = kind, Reference = reference, StaffGroup = group, PeriodStart = new(last.Year, last.Month, 1), PeriodEnd = last, PayDate = last, CurrencyId = Books.Cedi, People = people, NetPay = net, CorrectsId = corrects, File = file,
        };
    }

    private protected async Task<Guid> Upload(Guid id, UploadFinancePayrollRequest form)
    {
        var made = Good(await Payrolls(p => p.Upload(id, form, Books.Maker)));
        Assert.Empty(made.Errors);
        return made.Id!.Value;
    }

    private protected async Task<FinancePayrollDto> Approve(Guid id, Guid payroll)
    {
        Good(await Payrolls(p => p.Decide(id, payroll, true, null, Books.Checker)));
        await PostAll();
        var made = Good(await Payrolls(p => p.Read(id, payroll, Books.Maker)));
        Assert.Null(made.WaitReason); Assert.Equal(FinanceEntryStatus.Posted, made.Entry.Status);
        return made;
    }

    private protected async Task<FinancePayrollDto> BringIn(Guid id, string reference, decimal part = 1, DateOnly? end = null) => await Approve(id, await Upload(id, Form(reference, Sheet(ExampleR(part)), 79_100 * part, end: end)));

    private protected async Task Undo(Guid id, Guid entry, DateOnly date)
    {
        var made = Good(await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Cancelled" }, Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(id, made, Books.Checker)));
    }

    private protected FinanceEvent PayBody(Guid id, string key, DateOnly date, Guid payroll, Use use, string body, decimal amount, decimal? part = null, Guid? currency = null) => new()
    {
        CompanyId = id, Type = FinanceEventType.PayrollDebtPaid, SourceKey = key, EffectKey = key, Reference = key, Date = date, Description = key, CreatedById = Books.Maker, PartyKey = FinancePayrollPosting.PartyKey(use, body), PartyName = body,
        Amounts = [new() { Name = "paid", Amount = amount, CurrencyId = currency ?? Books.Cedi }], Settles = [For($"payroll:{payroll}", part)],
    };

    private protected async Task<Dictionary<string, decimal>> Owed(Guid id, DateOnly day, FinanceItemArea area = FinanceItemArea.Payroll) => (await Ageing(id, area, day)).Rows.Where(row => row.Total != 0).ToDictionary(row => row.Name, row => row.Total);

    private protected sealed record Person(Guid Id, string First, string Last, string Number, Payslip Slip);

    /// <summary>
    /// An approved ORYX run that comes to example R: 6 people make tablets, 5 check quality and 5 are in the office. Every pay is
    /// different and none is a round figure, so a leak of one is found.
    /// </summary>
    private protected async Task<(Guid Run, Guid[] Departments, List<Person> People)> OryxRun(DateTime? start = null)
    {
        var first = start ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = first, PeriodEnd = first.AddMonths(1).AddDays(-1), Status = PayrollRunStatus.Approved, Approved = true };
        var places = new[] { Production, Quality, Administration }.Select(name => new Department { Id = Guid.NewGuid(), Name = $"{name} {Guid.NewGuid():N}"[..40], Code = Guid.NewGuid().ToString("N")[..8] }).ToArray();
        var extra = new OvertimeRequest { Id = Guid.NewGuid(), Code = Guid.NewGuid().ToString("N"), DepartmentId = places[0].Id, StartTime = "17:00", EndTime = "19:00", OvertimeDate = first, Status = OvertimeStatus.Approved, Approved = true };
        var people = new List<Person>();
        var deductions = new List<PayrollDeduction>();
        foreach (var (place, share, count) in new[] { (places[0], 0.6m, 6), (places[1], 0.2m, 5), (places[2], 0.2m, 5) })
        {
            decimal[] Split(decimal total)
            {
                var parts = Enumerable.Range(0, count).Select(i => Math.Round(total * share / count, 2) + (i - 2) * 7.37m + 1.13m + (i == 0 ? 0.19m : 0)).ToArray();
                parts[^1] += total * share - parts.Sum();
                return parts;
            }
            var (basic, allowance, overtime, tax, staff, employer, second) = (Split(80_000), Split(15_000), Split(5_000), Split(14_000), Split(4_400), Split(10_400), Split(4_000));
            for (var i = 0; i < count; i++)
            {
                var number = people.Count;
                var person = new Employee { Id = Guid.NewGuid(), FirstName = $"Firstname{number}Zed", LastName = $"Lastname{number}Quo", StaffNumber = $"STAFF-{number}-XQ", DepartmentId = place.Id, Status = EmployeeStatus.Active };
                // Two people pay back a loan and ten pay the union.
                var (loan, union) = (number switch { 0 => 1_234.56m, 1 => 765.44m, _ => 0 }, number < 10 ? 50m : 0);
                var slip = new Payslip
                {
                    Id = Guid.NewGuid(), PayrollRunId = run.Id, EmployeeId = person.Id, BasicSalary = basic[i], TotalAllowances = allowance[i], TotalAdditions = overtime[i], GrossPay = basic[i] + allowance[i] + overtime[i],
                    PayeTax = tax[i], SsnitEmployeeContribution = staff[i], SsnitEmployerContribution = employer[i], Tier2Contribution = second[i], TotalDeductions = tax[i] + staff[i] + loan + union,
                    LineItems = [new() { Id = Guid.NewGuid(), Type = PayslipLineItemType.Addition, Description = $"Overtime of {person.FirstName}", Amount = overtime[i], OvertimeRequestId = extra.Id }],
                };
                slip.NetPay = slip.GrossPay - slip.TotalDeductions;
                foreach (var (type, amount) in new[] { (PayrollDeductionType.LoanRepayment, loan), (PayrollDeductionType.UnionDues, union) }.Where(item => item.Item2 > 0))
                {
                    deductions.Add(new() { Id = Guid.NewGuid(), EmployeeId = person.Id, Type = type, Amount = amount, Description = $"{type} of {person.LastName}", IsRecurring = true });
                    slip.LineItems.Add(new() { Id = Guid.NewGuid(), Type = PayslipLineItemType.OtherDeduction, Description = $"{type} of {person.LastName}", Amount = amount });
                }
                people.Add(new(person.Id, person.FirstName, person.LastName, person.StaffNumber, slip));
                await using var one = Books.Open();
                if (people.Count == 1) { one.Departments.AddRange(places); one.OvertimeRequests.Add(extra); one.PayrollRuns.Add(run); await one.SaveChangesAsync(); }
                one.Employees.Add(person); await one.SaveChangesAsync();
                one.Payslips.Add(slip); await one.SaveChangesAsync();
            }
        }
        await using var db = Books.Open();
        db.PayrollDeductions.AddRange(deductions); await db.SaveChangesAsync();
        return (run.Id, [.. places.Select(item => item.Id)], people);
    }

    private protected async Task<(Guid Company, Guid Run, Guid[] Departments, List<Person> People)> ReadyRun()
    {
        var (run, places, people) = await OryxRun();
        return (await Ready((Production, places[0]), (Quality, places[1]), (Administration, places[2])), run, places, people);
    }

    private protected ImportFinancePayrollRunRequest Import(Guid run, string reference = "PR-01") => new() { RequestId = Guid.NewGuid(), RunId = run, Reference = reference, CurrencyId = Books.Cedi, PayDate = MonthEnd };

    /// <summary>No name, number, id or single figure of a person is in the text. Net pay, gross pay and the like of one person are all looked for.</summary>
    private protected static void NoPerson(string where, string text, List<Person> people)
    {
        Assert.NotEmpty(text);
        foreach (var person in people)
            foreach (var id in new[] { person.Id, person.Slip.Id }) Assert.False(text.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase), $"{where} names a person: {id}");
        // The other ids and the 64-digit fingerprints are random letters and digits, in which any figure can turn up.
        text = System.Text.RegularExpressions.Regex.Replace(text, "[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", "id");
        text = System.Text.RegularExpressions.Regex.Replace(text, "(?<![0-9a-zA-Z])[0-9a-fA-F]{64}(?![0-9a-zA-Z])", "fingerprint");
        // So are the ends of the names the tests make: six or more of such letters and digits, with at least one letter. A figure has none.
        text = System.Text.RegularExpressions.Regex.Replace(text, "(?<![0-9a-zA-Z.])(?=[0-9]*[a-f])[0-9a-f]{6,}(?![0-9a-zA-Z])", "random");
        foreach (var person in people)
        {
            foreach (var word in new[] { person.First, person.Last, person.Number }) Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"{where} names a person: {word}");
            foreach (var figure in new[] { person.Slip.BasicSalary, person.Slip.TotalAllowances, person.Slip.TotalAdditions, person.Slip.GrossPay, person.Slip.PayeTax, person.Slip.SsnitEmployeeContribution, person.Slip.SsnitEmployerContribution, person.Slip.Tier2Contribution, person.Slip.TotalDeductions, person.Slip.NetPay })
                Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![\d.]){System.Text.RegularExpressions.Regex.Escape(FormattableString.Invariant($"{figure:0.##}"))}0*(?!\d)"), $"{where} holds the figure of one person: {figure}");
        }
    }

    private protected static string Json<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
}

public abstract class FinancePayrollRules : FinancePayrollBase
{
    /// <summary>Example R and PY1.</summary>
    protected async Task Example_R_balances_and_goes_to_its_accounts()
    {
        var id = await Ready();
        var made = await BringIn(id, "PR-01");
        Assert.Equal((100_000m, 10_400m, 20_900m, 79_100m, 50), (made.GrossPay, made.EmployerCost, made.Deductions, made.NetPay, made.People));
        Assert.Equal([(Administration, 22_080m, (string)null), (Quality, 22_080m, null), (Production, 66_240m, Line)], made.Costs.Select(item => (item.Department, item.Amount, item.WorkCentre)));
        Assert.Equal([(Use.NetPayOwed, "Staff", 79_100m), (Use.StaffIncomeTax, "Ghana Revenue Authority", 14_000m), (Use.SocialSecurity, "SSNIT", 10_800m), (Use.SecondPension, "Second-tier pension trustee", 4_000m), (Use.OtherPayDeductions, "Staff union", 500m), (Use.StaffLoans, "Staff", 2_000m)],
            made.Debts.Select(item => (item.Use, item.Body, item.Amount)));
        Assert.Equal([MonthEnd, new(2026, 2, 15), new(2026, 2, 14), new(2026, 2, 14), new(2026, 2, 28), new(2026, 2, 28)], made.Debts.Select(item => item.DueDate));
        var entry = Good(await Books.Ledger(l => l.Entry(id, made.Entry.Id, Books.Maker)));
        Assert.Equal((110_400m, 110_400m), (entry.Lines.Where(line => line.Debit > 0).Sum(line => line.CurrencyAmount), entry.Lines.Where(line => line.Credit > 0).Sum(line => line.CurrencyAmount)));
        Assert.Equal((8_832m, 8_832m, MonthEnd), (entry.Lines.Sum(line => line.Debit), entry.Lines.Sum(line => line.Credit), entry.Date));
        Assert.Equal(new Dictionary<string, decimal>
        {
            ["Labour not shared to batches"] = 5_299.20m, ["Quality staff"] = 1_766.40m, ["Staff costs"] = 1_766.40m, ["Net pay owed to staff"] = -6_328, ["Income tax taken from staff"] = -1_120, ["Social security owed"] = -864,
            ["Second-tier pension owed"] = -320, ["Other payroll deductions owed"] = -40, ["Loans and advances to staff"] = -160,
        }.Values.Order(), (await Books.Balances(id, End)).Values.Order());
        Assert.Equal(6_328m, (await Owed(id, End))["Staff"]);
        await Agrees(id, MonthEnd.AddDays(-1), MonthEnd, End);
    }

    /// <summary>PY2: net pay is paid at 13, and the difference is a gain, never lower pay.</summary>
    protected async Task Net_pay_paid_at_another_rate_is_an_exchange_gain()
    {
        var id = await Ready();
        var made = await BringIn(id, "PR-01");
        var before = await Books.Balances(id, MonthEnd);
        await Books.Rate(13, new(2026, 2, 2), id);
        await Say(PayBody(id, "PAY-1", new(2026, 2, 3), made.Id, Use.NetPayOwed, "Staff", 79_100));
        Assert.Null(await Why(id, "PAY-1"));
        var after = await Books.Balances(id, End);
        Assert.Equal((-6_084.62m, -243.38m, false), (after["Bank"], after["Exchange gains and losses"], after.ContainsKey("Net pay owed to staff")));
        Assert.Equal(before["Salaries and staff costs"], after["Salaries and staff costs"]);
        Assert.DoesNotContain("Staff", (await Owed(id, End)).Keys);
        Assert.Equal(6_328, (await Owed(id, new(2026, 2, 2)))["Staff"]);
        await Agrees(id, MonthEnd, new(2026, 2, 2), new(2026, 2, 3), End);

        // Tax paid with an entry by hand and matched afterwards comes to the same, and undoing the match takes the gain back.
        await Books.Rate(13, new(2026, 2, 12), id);
        var uses = await Uses(id);
        Guid party;
        await using (var db = Books.Open()) party = await db.FinanceParties.Where(item => item.CompanyId == id && item.Name == "Ghana Revenue Authority").Select(item => item.Id).SingleAsync();
        await Books.Post(id, new(2026, 2, 13), new() { AccountId = uses[Use.StaffIncomeTax], Side = FinanceSide.Debit, Amount = 14_000, CurrencyId = Books.Cedi, PartyId = party }, new() { AccountId = uses[Use.Bank], Side = FinanceSide.Credit, Amount = 14_000, CurrencyId = Books.Cedi });
        var pair = (await Items(id, FinanceItemArea.Payroll)).Where(item => item.PartyId == party).ToList();
        Assert.Equal(2, pair.Count);
        var match = Good(await Open(o => o.Match(id, Pair(new(2026, 2, 13), 43.08m, [.. pair.Select(item => (item.Id, 14_000m))]), Books.Maker)));
        Assert.DoesNotContain("Ghana Revenue Authority", (await Owed(id, End)).Keys);
        Assert.Equal(-286.46m, (await Books.Balances(id, End))["Exchange gains and losses"]);
        await Agrees(id, new(2026, 2, 12), new(2026, 2, 13), End);
        Good(await Open(o => o.Undo(id, match, new() { RequestId = Guid.NewGuid(), Date = new(2026, 2, 14), Reason = "Wrong month" }, Books.Maker)));
        Assert.Equal(-243.38m, (await Books.Balances(id, End))["Exchange gains and losses"]);
        await Agrees(id, new(2026, 2, 13), new(2026, 2, 14), End);
    }

    /// <summary>PY3: a run that is cancelled after it was posted is reversed by people, and both entries stay.</summary>
    protected async Task A_cancelled_run_is_shown_and_reversed_and_can_come_in_again()
    {
        var (id, run, _, _) = await ReadyRun();
        var made = await Approve(id, Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker))));
        Assert.Empty(made.Attention.Where(item => item.Contains("cancelled")));
        async Task State(PayrollRunStatus status) { await using var db = Books.Open(); (await db.PayrollRuns.SingleAsync(item => item.Id == run)).Status = status; await db.SaveChangesAsync(); }
        async Task<FinanceCheckDto> Check() => Good(await Books.Begin(s => s.Readiness(id, MonthEnd, Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.PayrollDebts);
        Assert.Equal(FinanceCheckState.Ready, (await Check()).State);
        await State(PayrollRunStatus.Cancelled);
        Assert.Contains("The ORYX payroll run was cancelled. Reverse the entry.", Good(await Payrolls(p => p.Read(id, made.Id, Books.Maker))).Attention);
        Assert.Contains("cancelled", (await Check()).Detail);
        await Undo(id, made.Entry.Id, MonthEnd);
        Assert.Equal(FinanceCheckState.Ready, (await Check()).State);
        Assert.Empty(await Books.Balances(id, End)); Assert.Empty(await Owed(id, End));
        var kept = Good(await Payrolls(p => p.Read(id, made.Id, Books.Maker)));
        Assert.Equal((FinanceEntryStatus.Posted, FinanceEntryStatus.Posted), (kept.Entry.Status, kept.ReversedBy.Status));
        Refused(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker)), "FinanceLedger.PayrollRun");
        await State(PayrollRunStatus.Approved);
        Assert.Contains(run, Good(await Payrolls(p => p.Runs(id, Books.Maker))).Select(item => item.Id));
        await Approve(id, Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker))));
        Assert.Equal(FinancePayrollStatus.Reversed, Good(await Payrolls(p => p.Read(id, made.Id, Books.Maker))).Status);
        Assert.Equal(6_328, (await Owed(id, End))["Staff"]);
        await Agrees(id, MonthEnd, End);
    }

    /// <summary>The cost of one department names its cost centre. A joined group names none, because it is more than one.</summary>
    protected async Task The_cost_of_a_department_goes_to_its_cost_centre()
    {
        var (id, run, places, _) = await ReadyRun();
        await using (var db = Books.Open()) Good(await new FinanceCostCentres(db).Create(id, new() { Code = "QC", Name = "Quality", DepartmentId = places[1] }, Books.Maker));
        var made = await Approve(id, Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker))));
        var lines = Good(await Books.Ledger(l => l.Entry(id, made.Entry.Id, Books.Maker))).Lines;
        var own = made.Costs.SingleOrDefault(item => item.Department == Quality);
        Assert.Equal(own is null ? [] : new[] { "QC Quality" }, lines.Where(line => line.CostCentre is not null).Select(line => line.CostCentre));
        if (own is not null) Assert.Equal(own.Amount, lines.Single(line => line.CostCentre is not null).CurrencyAmount);
        await Agrees(id, MonthEnd, End);
    }

    /// <summary>PY4, for a run, a sheet and a form sent twice.</summary>
    protected async Task The_same_payroll_never_posts_twice()
    {
        var (id, run, places, _) = await ReadyRun();
        var request = Import(run);
        var first = Good(await Payrolls(p => p.ImportRun(id, request, Books.Maker)));
        Assert.Equal(first, Good(await Payrolls(p => p.ImportRun(id, request, Books.Maker))));
        Refused(await Payrolls(p => p.ImportRun(id, Import(run, "PR-OTHER"), Books.Checker)), "FinanceLedger.PayrollTwice");
        Assert.DoesNotContain(run, Good(await Payrolls(p => p.Runs(id, Books.Maker))).Select(item => item.Id));
        await Approve(id, first);
        Refused(await Payrolls(p => p.Decide(id, first, true, null, Books.Checker)), "FinanceLedger.Decided");
        Refused(await Payrolls(p => p.ImportRun(id, Import(run, "PR-OTHER"), Books.Maker)), "FinanceLedger.PayrollTwice");
        // The same month again from a sheet, under another number.
        Refused(await Payrolls(p => p.Upload(id, Form("SHEET-1", Sheet(ExampleR()), 79_100), Books.Maker)), "FinanceLedger.PayrollTwice");

        // ORYX has one payroll, so another company cannot take the run either, until it is reversed.
        var other = await Ready();
        Assert.DoesNotContain(run, Good(await Payrolls(p => p.Runs(other, Books.Maker))).Select(item => item.Id));
        await using (var db = Books.Open()) { foreach (var item in await db.FinancePayDepartments.Where(item => item.CompanyId == other).ToListAsync()) item.DepartmentId = places[item.Name == Production ? 0 : item.Name == Quality ? 1 : 2]; await db.SaveChangesAsync(); }
        Refused(await Payrolls(p => p.ImportRun(other, Import(run), Books.Maker)), "FinanceLedger.PayrollTwice");
        await Undo(id, Good(await Payrolls(p => p.Read(id, first, Books.Maker))).Entry.Id, MonthEnd);
        await Approve(other, Good(await Payrolls(p => p.ImportRun(other, Import(run), Books.Maker))));
        Refused(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker)), "FinanceLedger.PayrollTwice");

        var sheets = await Ready();
        await BringIn(sheets, "S-1");
        Refused(await Payrolls(p => p.Upload(sheets, Form("S-1", Sheet(ExampleR(0.5m)), 39_550, kind: FinancePayrollKind.OffCycle), Books.Maker)), "FinanceLedger.PayrollTwice");
        Refused(await Payrolls(p => p.Upload(sheets, Form("S-2", Sheet(ExampleR()), 79_100, kind: FinancePayrollKind.OffCycle), Books.Maker)), "FinanceLedger.PayrollTwice");
        await Approve(sheets, await Upload(sheets, Form("S-3", Sheet(ExampleR(0.5m)), 39_550, kind: FinancePayrollKind.OffCycle)));
        Assert.Equal(9_492, (await Owed(sheets, End))["Staff"]);
        await using var read = Books.Open();
        Assert.Equal(2, await read.FinanceEntries.CountAsync(item => item.CompanyId == sheets && item.Event.Type == FinanceEventType.PayrollApproved));
    }

    /// <summary>PY5: a move to another department after the payroll changes nothing that is in the books or on its way.</summary>
    protected async Task Someone_who_moves_department_leaves_the_old_month_as_it_was()
    {
        var (id, run, places, people) = await ReadyRun();
        var waiting = Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker)));
        async Task Move(Guid person, Guid place) { await using var db = Books.Open(); (await db.Employees.SingleAsync(item => item.Id == person)).DepartmentId = place; await db.SaveChangesAsync(); }
        await Move(people[0].Id, places[2]);
        var made = await Approve(id, waiting);
        (string, decimal)[] expected = [(Administration, 22_080), (Quality, 22_080), (Production, 66_240)];
        Assert.Equal(expected, made.Costs.Select(item => (item.Department, item.Amount)));
        var before = await Books.Balances(id, End);
        await Move(people[1].Id, places[1]);
        Assert.Equal(expected, Good(await Payrolls(p => p.Read(id, waiting, Books.Maker))).Costs.Select(item => (item.Department, item.Amount)));
        Assert.Equal(before, await Books.Balances(id, End));
    }

    protected async Task A_run_that_changed_since_it_came_in_is_not_approved()
    {
        var (id, run, _, people) = await ReadyRun();
        var waiting = Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker)));
        async Task Change(Action<Payslip> change) { await using var db = Books.Open(); change(await db.Payslips.SingleAsync(item => item.Id == people[0].Slip.Id)); await db.SaveChangesAsync(); }
        await Change(slip => { slip.BasicSalary++; slip.GrossPay++; slip.NetPay++; });
        Refused(await Payrolls(p => p.Decide(id, waiting, true, null, Books.Checker)), "FinanceLedger.PayrollChanged");
        await Change(slip => slip.NetPay--);
        Refused(await Payrolls(p => p.ImportRun(id, Import(run, "PR-2"), Books.Maker)), "FinanceLedger.PayrollRun");
        await Change(slip => { slip.BasicSalary--; slip.GrossPay--; });
        await using (var db = Books.Open()) { (await db.PayrollRuns.SingleAsync(item => item.Id == run)).Status = PayrollRunStatus.Cancelled; await db.SaveChangesAsync(); }
        Refused(await Payrolls(p => p.Decide(id, waiting, true, null, Books.Checker)), "FinanceLedger.PayrollChanged");
        Good(await Payrolls(p => p.Decide(id, waiting, false, new() { Reason = "Cancelled by HR" }, Books.Checker)));
        Assert.Empty(await Books.Balances(id, End));
    }

    /// <summary>PY6: what a finance user can open, and what the books hold, is totals only.</summary>
    protected async Task No_answer_and_no_ledger_record_holds_a_person_or_one_pay()
    {
        var (id, run, _, people) = await ReadyRun();
        var waiting = Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker)));
        var made = await Approve(id, waiting);
        Assert.Equal((16, 79_100m), (made.People, made.NetPay));
        // Two people pay back a loan, too few to stand alone among the items.
        Assert.DoesNotContain(made.Items, item => item.Name.StartsWith("Loan"));
        NoPerson("The payroll", Json(made), people);
        NoPerson("The list", Json(Good(await Payrolls(p => p.List(id, null, 1, 20, Books.Maker)))), people);
        NoPerson("The runs", Json(Good(await Payrolls(p => p.Runs(id, Books.Maker)))) + "runs", people);
        NoPerson("The entry", Json(Good(await Books.Ledger(l => l.Entry(id, made.Entry.Id, Books.Maker)))), people);
        NoPerson("The facts", Json(Good(await Fact(f => f.List(id, null, 1, 20, Books.Maker)))), people);
        NoPerson("The setup", Json(Good(await Setup(s => s.Read(id, Books.Maker)))), people);
        NoPerson("The debts", Json(await Ageing(id, FinanceItemArea.Payroll, End)) + Json(await Items(id, FinanceItemArea.Payroll)) + Json(await Items(id, FinanceItemArea.StaffLoans)), people);
        NoPerson("The labour cost", Json(Good(await Labour(l => l.Compare(id, new(2026, 1, 1), MonthEnd, Books.Maker)))), people);
        await using var db = Books.Open();
        NoPerson("The ledger", Json(await db.FinancePayrolls.AsNoTracking().ToListAsync()) + Json(await db.FinanceEvents.AsNoTracking().Select(item => new { item.Description, item.Reference, item.SourceKey, item.Amounts, item.PartyKey, item.PartyName }).ToListAsync())
            + Json(await db.FinanceEntryLines.AsNoTracking().Select(item => new { item.Note, item.Document, item.Debit, item.Credit, item.CurrencyAmount }).ToListAsync()) + Json(await db.FinanceParties.AsNoTracking().Select(item => new { item.Key, item.Name }).ToListAsync()), people);
    }

    /// <summary>A figure for fewer people than the company allows is joined with another before it is saved.</summary>
    protected async Task Few_people_are_joined_before_anything_is_saved()
    {
        var id = await Ready();
        (string, string, int, decimal)[] rows = [(Production, "BASIC", 20, 20_000), (Quality, "BASIC", 2, 9_000), (Administration, "BASIC", 1, 17_777), (Production, "BONUS", 1, 3_333), (Production, "OVERTIME", 6, 600), (null, "PAYE", 23, 5_000), (null, "UNION-DUES", 2, 111)];
        var made = await Approve(id, await Upload(id, Form("P-1", Sheet(rows), 45_599, 23)));
        Assert.Equal([("Tablet production and small departments", 50_710m)], made.Costs.Select(item => (item.Department, item.Amount)));
        Assert.Equal([("Basic pay", 46_777m), ("Overtime and other pay", 3_933m), ("Income tax of staff and other deductions", 5_111m)], made.Items.Select(item => (item.Name, item.Amount)));
        await using var db = Books.Open();
        var kept = Json(await db.FinancePayrolls.AsNoTracking().Where(item => item.CompanyId == id).ToListAsync());
        foreach (var figure in new[] { "17777", "9000", "3333" }) Assert.DoesNotContain(figure, kept);

        // Fewer than five in all, or a number of people that the rows do not bear out, is refused.
        Refused(await Payrolls(p => p.Upload(id, Form("P-2", Sheet((Quality, "BASIC", 4, 9_000)), 9_000, 4, new(2026, 2, 28)), Books.Maker)), "FinanceLedger.PayrollPeople");
        Refused(await Payrolls(p => p.Upload(id, Form("P-2", Sheet((Quality, "BASIC", 1, 9_000)), 9_000, 50, new(2026, 2, 28)), Books.Maker)), "FinanceLedger.PayrollPeople");
        Refused(await Payrolls(p => p.Upload(id, Form("P-2", Sheet((Quality, "BASIC", 60, 9_000)), 9_000, 50, new(2026, 2, 28)), Books.Maker)), "FinanceLedger.PayrollPeople");
        // One person per row is refused too, because a department and an item have one row.
        var single = Good(await Payrolls(p => p.Upload(id, Form("P-2", Sheet([.. Enumerable.Range(1, 6).Select(i => (Quality, "BASIC", 1, 1_000m + i))]), 6_021, 6, new(2026, 2, 28)), Books.Maker)));
        Assert.Null(single.Id); Assert.Equal(5, single.Errors.Count);
    }

    /// <summary>PY7: payroll takes no more than the loan, and the loan closes. HR works out the instalment; the books show when too much came back.</summary>
    protected async Task A_loan_closes_when_payroll_took_the_rest_and_too_much_is_shown()
    {
        var id = await Ready(); var uses = await Uses(id);
        var staff = await Books.Party("Staff loans", company: id);
        await Books.Post(id, new(2026, 1, 28), new() { AccountId = uses[Use.StaffLoans], Side = FinanceSide.Debit, Amount = 300, CurrencyId = Books.Cedi, PartyId = staff }, new() { AccountId = uses[Use.Bank], Side = FinanceSide.Credit, Amount = 300, CurrencyId = Books.Cedi });
        Assert.Equal(24, (await Owed(id, new(2026, 1, 30), FinanceItemArea.StaffLoans)).Values.Sum());
        async Task<FinancePayrollDto> Month(string reference, decimal loan, DateOnly end) =>
            await Approve(id, await Upload(id, Form(reference, Sheet((Quality, "BASIC", 10, 9_000), (null, "LOAN-REPAYMENT", 1, loan)), 9_000 - loan, 10, end)));
        Assert.Empty((await Month("P-1", 300, MonthEnd)).Attention);
        Assert.Equal(0, (await Ageing(id, FinanceItemArea.StaffLoans, End)).Total.Total);
        await Agrees(id, new(2026, 1, 28), MonthEnd, End);
        await Books.Rate(12.5m, new(2026, 2, 27), id);
        Assert.Contains("More was taken back", (await Month("P-2", 200, new(2026, 2, 28))).Attention.Single());
    }

    /// <summary>PY8: a payment list that is not what the payroll owes is stopped, for staff and for each body.</summary>
    protected async Task A_payment_that_differs_from_the_debt_is_stopped()
    {
        var id = await Ready(); var made = await BringIn(id, "PR-01"); var day = new DateOnly(2026, 2, 2);
        foreach (var (key, amount, part) in new (string, decimal, decimal?)[] { ("SHORT", 79_000, null), ("LONG", 79_200, null), ("PART", 40_000, 39_000), ("MORE", 80_000, 80_000) })
        {
            await Say(PayBody(id, key, day, made.Id, Use.NetPayOwed, "Staff", amount, part));
            Assert.NotNull(await Why(id, key));
            Good(await Fact(async f => await f.Dismiss(id, (await Read(id, key)).Id, new() { Reason = "Wrong list" }, Books.Maker)));
        }
        await Say(PayBody(id, "NOBODY", day, made.Id, Use.NetPayOwed, "Someone else", 79_100), PayBody(id, "WRONG", day, made.Id, Use.StaffIncomeTax, "SSNIT", 10_800));
        Assert.NotNull(await Why(id, "NOBODY")); Assert.NotNull(await Why(id, "WRONG"));
        Assert.DoesNotContain("Bank", (await Books.Balances(id, End)).Keys);
        // A part that is named as a part is right, such as when some payments failed.
        await Say(PayBody(id, "FIRST", day, made.Id, Use.NetPayOwed, "Staff", 70_000, 70_000), PayBody(id, "TAX", day, made.Id, Use.StaffIncomeTax, "Ghana Revenue Authority", 14_000), PayBody(id, "SOCIAL", day, made.Id, Use.SocialSecurity, "SSNIT", 10_800));
        Assert.Null(await Why(id, "FIRST"));
        var owed = await Owed(id, End);
        Assert.Equal((728m, false, false), (owed["Staff"], owed.ContainsKey("Ghana Revenue Authority"), owed.ContainsKey("SSNIT")));
        // Paid from a dollar account, only the source knows how many cedis it stands for.
        await Say(PayBody(id, "REST", day, made.Id, Use.NetPayOwed, "Staff", 700, 9_100, Books.Dollar));
        Assert.Null(await Why(id, "REST"));
        Assert.DoesNotContain("Staff", (await Owed(id, End)).Keys);
        await Agrees(id, MonthEnd, day, End);
    }

    protected async Task A_correction_lowers_or_adds_to_what_is_owed()
    {
        var id = await Ready(); var first = await BringIn(id, "PR-01");
        var less = Form("PR-01-C", Sheet((Quality, "BASIC", 10, -1_000), (null, "PAYE", 10, -100)), -900, 10, kind: FinancePayrollKind.Correction, corrects: first.Id);
        var regular = Form("PR-02", Sheet((Quality, "BASIC", 10, -1_000)), -1_000, 10, new(2026, 2, 28));
        Refused(await Payrolls(p => p.Upload(id, regular, Books.Maker)), "FinanceLedger.PayrollAmount");
        var none = Form("PR-01-D", Sheet((Quality, "BASIC", 10, -1_000)), -1_000, 10, kind: FinancePayrollKind.Correction);
        Refused(await Payrolls(p => p.Upload(id, none, Books.Maker)), "FinanceLedger.PayrollCorrects");
        var made = await Approve(id, await Upload(id, less));
        Assert.Equal((first.Id, "PR-01", -900m), (made.CorrectsId, made.CorrectsReference, made.NetPay));
        var owed = await Owed(id, End);
        Assert.Equal((6_256m, 1_112m), (owed["Staff"], owed["Ghana Revenue Authority"]));
        Assert.Equal(1_686.40m, (await Books.Balances(id, End))["Quality staff"]);
        await Agrees(id, MonthEnd, End);
    }

    protected async Task A_sheet_is_refused_as_a_whole_and_says_what_is_wrong_without_repeating_it()
    {
        var id = await Ready();
        var bad = Good(await Payrolls(p => p.Upload(id, Form("X", Sheet((Quality, "BASIC", 10, 9_000), ("Kwame Secret", "BASIC", 5, 1), (Quality, "Ama Hidden", 5, 1), (null, "BASIC", 5, 1), (Quality, "BONUS", 0, 1), (Quality, "OVERTIME", 5, 1.234m)), 9_000, 10), Books.Maker)));
        Assert.Null(bad.Id);
        Assert.Equal([(3, "Department"), (4, "Pay item"), (5, "Department"), (6, "People"), (7, "Amount")], bad.Errors.Select(item => (item.Row, item.Column)));
        Assert.DoesNotContain("Secret", Json(bad)); Assert.DoesNotContain("Hidden", Json(bad));
        var names = Good(await Payrolls(p => p.Upload(id, Form("X", File(sheet => sheet.Cells[2, 5].Value = "Kwame Secret", ["Department", "Pay item", "People", "Amount", "Name"]), 9_000, 10), Books.Maker)));
        Assert.Contains("Remove every other column", names.Errors.Single().Problem);
        var content = "Department,Pay item"u8.ToArray();
        Assert.Contains("not an Excel workbook", Good(await Payrolls(p => p.Upload(id, Form("X", new FormFile(new MemoryStream(content), 0, content.Length, "file", "x.csv"), 1, 10), Books.Maker))).Errors.Single().Problem);
        Refused(await Payrolls(p => p.Upload(id, Form("X", Sheet((Quality, "BASIC", 10, 9_000)), 8_999, 10), Books.Maker)), "FinanceLedger.PayrollNet");
        Refused(await Payrolls(p => p.Upload(id, Form("X", null, 8_999, 10), Books.Maker)), "FinanceLedger.PayrollFile");
        var template = Good(await Payrolls(p => p.Template(id, Books.Maker)));
        Assert.Contains("The sheet has no rows", Good(await Payrolls(p => p.Upload(id, Form("X", new FormFile(new MemoryStream(template.Content), 0, template.Content.Length, "file", "x.xlsx"), 1, 10), Books.Maker))).Errors.Single().Problem);
        await using var db = Books.Open();
        Assert.False(await db.FinancePayrolls.AnyAsync(item => item.CompanyId == id));
    }

    protected async Task What_is_set_aside_for_leave_follows_the_amount_owed()
    {
        var id = await Ready();
        async Task<Guid> Enter(DateOnly date, decimal amount, FinanceStaffProvisionKind kind = FinanceStaffProvisionKind.Leave) => Good(await Provisions(p => p.Create(id, Wanted(date, amount, kind), Books.Maker)));
        async Task Decide(Guid provision) => Good(await Provisions(p => p.Decide(id, provision, FinanceDecision.Approved, null, Books.Checker)));
        CreateFinanceStaffProvisionRequest Wanted(DateOnly date, decimal amount, FinanceStaffProvisionKind kind = FinanceStaffProvisionKind.Leave, int people = 50) =>
            new() { RequestId = Guid.NewGuid(), Kind = kind, Date = date, CurrencyId = Books.Dollar, Amount = amount, People = people, Basis = "Days not taken at daily pay" };
        async Task<decimal> Leave(DateOnly day) => -(await Books.Balances(id, day)).GetValueOrDefault("Leave owed to staff");
        Refused(await Provisions(p => p.Create(id, Wanted(MonthEnd, 1, people: 4), Books.Maker)), "FinanceLedger.PayrollPeople");
        var first = await Enter(MonthEnd, 1_000);
        Refused(await Provisions(p => p.Create(id, Wanted(End, 5), Books.Maker)), "FinanceLedger.ProvisionWaiting");
        Refused(await Provisions(p => p.Decide(id, first, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        await Decide(first); await PostAll();
        // The same day again corrects it, an earlier one is refused.
        await Decide(await Enter(MonthEnd, 900)); await PostAll();
        Assert.Equal(900, await Leave(MonthEnd));
        Refused(await Provisions(p => p.Create(id, Wanted(MonthEnd.AddDays(-1), 5), Books.Maker)), "FinanceLedger.ProvisionDate");
        await Decide(await Enter(new(2026, 2, 28), 1_250)); await Decide(await Enter(new(2026, 3, 31), 400)); await Decide(await Enter(new(2026, 3, 31), 7_000, FinanceStaffProvisionKind.EndOfService));
        await PostAll();
        Assert.Equal((900m, 1_250m, 400m), (await Leave(MonthEnd), await Leave(new(2026, 2, 28)), await Leave(End)));
        Assert.Equal((7_400m, -7_000m), ((await Books.Balances(id, End))["Salaries and staff costs"], (await Books.Balances(id, End))["End of service owed to staff"]));
        Assert.All(Good(await Provisions(p => p.List(id, 1, 20, Books.Maker))).Data, item => { Assert.Null(item.WaitReason); Assert.NotNull(item.Entry); });
    }

    /// <summary>What is posted is a change, so an amount never overtakes the one before it.</summary>
    protected async Task Amounts_set_aside_are_posted_in_the_order_of_their_days()
    {
        var id = await Ready();
        async Task Enter(DateOnly date, decimal amount, Guid currency)
        {
            var made = Good(await Provisions(p => p.Create(id, new() { RequestId = Guid.NewGuid(), Date = date, CurrencyId = currency, Amount = amount, People = 50, Basis = "Days" }, Books.Maker)));
            Good(await Provisions(p => p.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
        }
        await Enter(new(2026, 3, 31), 1_300, Books.Cedi); await Enter(new(2026, 4, 30), 250, Books.Dollar);
        await PostAll();
        Assert.Contains("earlier amount", Good(await Provisions(p => p.List(id, 1, 20, Books.Maker))).Data[0].WaitReason);
        Assert.Empty(await Books.Balances(id, End));
        await Books.Rate(13, new(2026, 3, 30), id);
        await PostAll();
        Assert.Equal((-100m, -250m), ((await Books.Balances(id, new(2026, 3, 31)))["Leave owed to staff"], (await Books.Balances(id, End))["Leave owed to staff"]));
    }

    protected async Task The_actual_cost_of_labour_stands_beside_the_rate_and_changes_nothing()
    {
        var id = await Ready(); var made = await BringIn(id, "PR-01");
        async Task<FinanceLabourCostDto> January() => Good(await Labour(l => l.Compare(id, new(2026, 1, 1), MonthEnd, Books.Maker)));
        var row = Assert.Single((await January()).Rows);
        Assert.Equal((Line, 5_299.20m, 5_000m, 0m, 0m, (decimal?)null), (row.WorkCentre, row.Actual, row.Planned!.Value, row.Hours, row.Charged, row.ActualHourly));
        await Say(new FinanceEvent
        {
            CompanyId = id, Type = FinanceEventType.GoodsReceived, SourceKey = "R", EffectKey = "R", Reference = "R", Date = new(2026, 1, 5), Description = "R", CreatedById = Books.Maker, PartyKey = "party:S", PartyName = "S",
            Amounts = [new() { Name = "value", Amount = 100, CurrencyId = Books.Dollar }], Stock = new() { Lots = [new() { Key = "M", Number = "M", ItemKey = "m", ItemName = "m", Unit = "kg", Quantity = 10 }] },
        }, new FinanceEvent { CompanyId = id, Type = FinanceEventType.QualityDecided, SourceKey = "Q", EffectKey = "Q", Reference = "Q", Date = new(2026, 1, 6), Description = "Q", CreatedById = Books.Maker, Stock = new() { Lots = [new() { Key = "M", Quantity = 10 }] } },
        new FinanceEvent
        {
            CompanyId = id, Type = FinanceEventType.BatchCharged, SourceKey = "C", EffectKey = "C", Reference = "C", Date = new(2026, 1, 20), Description = "C", CreatedById = Books.Maker,
            Stock = new() { Batch = new() { Key = "B", Number = "B", ItemKey = "t", ItemName = "t", Unit = "pack" }, Lots = [new() { Key = "M", Quantity = 5 }], Hours = [new() { Kind = FinanceProductionCost.Labour, WorkCentre = Line, Hours = 400 }] },
        });
        Assert.Null(await Why(id, "C"));
        var full = await January(); row = Assert.Single(full.Rows);
        Assert.Equal((5_299.20m, 400m, 4_000m, 13.248m, 1_299.20m), (row.Actual, row.Hours, row.Charged, row.ActualHourly!.Value, full.Ledger));
        Assert.Equal((5_000m, 500m), (Good(await ProductionRates(r => r.List(id, null, 1, 20, Books.Maker))).Data.Select(item => (item.MonthlyCost, item.NormalHours)).Single()));
        await Undo(id, made.Entry.Id, new(2026, 2, 1));
        Assert.Equal((5_299.20m, 0m), ((await January()).Actual, Good(await Labour(l => l.Compare(id, new(2026, 1, 1), new(2026, 2, 28), Books.Maker))).Actual));
        Refused(await Labour(l => l.Compare(id, new(2026, 1, 2), MonthEnd, Books.Maker)), "FinanceLedger.Months");
    }

    protected async Task The_smallest_group_changes_only_when_another_person_agrees()
    {
        var id = await Ready();
        async Task<int> Now() => Good(await Setup(s => s.Read(id, Books.Maker))).SmallestGroup;
        Refused(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 2, Reason = "Less" }, Books.Maker)), "FinanceLedger.PayrollPeople");
        Refused(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 5, Reason = "Same" }, Books.Maker)), "FinanceLedger.PayrollPeople");
        Refused(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 10 }, Books.Maker)), "FinanceLedger.Reason");
        var change = Good(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 12, Reason = "Our rule" }, Books.Maker)));
        Refused(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 8, Reason = "Our rule" }, Books.Maker)), "FinanceLedger.PayrollGroupWaits");
        Assert.Equal(5, await Now());
        Refused(await Setup(s => s.DecideSmallestGroup(id, change, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Setup(s => s.DecideSmallestGroup(id, change, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal(12, await Now());
        Refused(await Setup(s => s.DecideSmallestGroup(id, change, FinanceDecision.Rejected, new() { Reason = "Late" }, Books.Checker)), "FinanceLedger.Decided");
        Refused(await Payrolls(p => p.Upload(id, Form("P", Sheet((Quality, "BASIC", 11, 9_000)), 9_000, 11), Books.Maker)), "FinanceLedger.PayrollPeople");
        var row = Good(await Setup(s => s.Read(id, Books.Maker))).GroupChanges.Single();
        Assert.Equal((5, 12, "Our rule", FinanceDecision.Approved), (row.OldPeople, row.People, row.Reason, row.Status));
    }

    protected async Task The_setup_refuses_what_could_not_be_posted()
    {
        var id = await Ready(); var uses = await Uses(id);
        Task<Result<Guid>> Item(SaveFinancePayItemRequest request) => Setup(s => s.SaveItem(id, request, Books.Maker));
        Refused(await Item(new() { Code = "BASIC", Name = "Again" }), "FinanceLedger.PayItem");
        Refused(await Item(new() { Code = "a b", Name = "Space" }), "FinanceLedger.PayItem");
        Refused(await Item(new() { Code = "X", Name = "No debt", Kind = FinancePayItemKind.Deduction }), "FinanceLedger.PayItem");
        Refused(await Item(new() { Code = "X", Name = "Net", Kind = FinancePayItemKind.Deduction, Use = Use.NetPayOwed, Body = "Staff" }), "FinanceLedger.PayItem");
        Refused(await Item(new() { Code = "X", Name = "Day", Kind = FinancePayItemKind.Deduction, Use = Use.OtherPayDeductions, Body = "Court", DueDay = 32 }), "FinanceLedger.PayItem");
        Refused(await Item(new() { Code = "X", Name = "Bank", AccountId = uses[Use.Bank] }), "FinanceLedger.PayAccount");
        // Leave that is taken comes out of what was set aside for it.
        var leave = Good(await Item(new() { Code = "leave-pay", Name = "Leave pay", AccountId = uses[Use.LeaveOwed] }));
        Refused(await Item(new() { Id = leave, Name = "Leave pay", Version = 7 }), "FinanceLedger.Changed");
        var made = await Approve(id, await Upload(id, Form("P", Sheet((Quality, "BASIC", 10, 9_000), (Quality, "LEAVE-PAY", 6, 500)), 9_500, 10)));
        Assert.Equal(40, (await Books.Balances(id, End))["Leave owed to staff"]); Assert.Equal(2, made.Costs.Count);

        Task<Result<Guid>> Place(params FinancePayDepartmentPart[] parts) => Setup(s => s.SaveDepartment(id, new() { Name = "Stores", Parts = [.. parts] }, Books.Maker));
        FinancePayDepartmentPart Part(Use use, decimal percent, string centre = null) => new() { AccountId = uses[use], Percent = percent, WorkCentre = centre };
        Refused(await Place(), "FinanceLedger.PayDepartment"); Refused(await Place(Part(Use.StaffCosts, 99)), "FinanceLedger.PayDepartment");
        Refused(await Place(Part(Use.StaffCosts, 100, Line)), "FinanceLedger.PayDepartment"); Refused(await Place(Part(Use.LabourPool, 100, "Unknown")), "FinanceLedger.PayDepartment");
        Refused(await Place(Part(Use.Bank, 100)), "FinanceLedger.PayAccount"); Refused(await Place(Part(Use.StaffCosts, 50), Part(Use.StaffCosts, 50)), "FinanceLedger.PayDepartment");
        Good(await Place(Part(Use.StaffCosts, 33.33m), Part(Use.LabourPool, 66.67m, "tablet LINE")));
        Refused(await Place(Part(Use.StaffCosts, 100)), "FinanceLedger.PayDepartment");
        // The shares of a department always add up to its cost, to the cent.
        var split = await Approve(id, await Upload(id, Form("Q", Sheet(("Stores", "BASIC", 10, 100.01m)), 100.01m, 10, kind: FinancePayrollKind.OffCycle)));
        Assert.Equal([33.33m, 66.68m], split.Costs.Select(item => item.Amount).Order());
    }

    protected async Task Each_step_needs_its_own_key_and_membership()
    {
        var id = await Ready(); var (run, _, _) = await OryxRun(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        var payroll = await Upload(id, Form("P", Sheet((Quality, "BASIC", 10, 9_000)), 9_000, 10));
        var change = Good(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 9, Reason = "X" }, Books.Maker)));
        CreateFinanceStaffProvisionRequest leave = new() { RequestId = Guid.NewGuid(), Date = MonthEnd, CurrencyId = Books.Dollar, Amount = 5, People = 50, Basis = "X" };
        var provision = Good(await Provisions(p => p.Create(id, leave, Books.Maker)));
        FinanceDecisionRequest why = new() { Reason = "X" };
        var steps = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            ["CanImportFinancePayrollRun"] = async who => await Payrolls(p => p.ImportRun(id, Import(run), who)),
            ["CanUploadFinancePayrollSheet"] = async who => await Payrolls(p => p.Upload(id, Form("Z", Sheet((Quality, "BASIC", 10, 9_000)), 9_000, 10), who)),
            ["CanApproveFinancePayroll"] = async who => await Payrolls(p => p.Decide(id, payroll, true, null, who)),
            ["CanRejectFinancePayroll"] = async who => await Payrolls(p => p.Decide(id, payroll, false, why, who)),
            ["CanEditFinancePayrollMapping"] = async who => await Setup(s => s.SaveItem(id, new() { Code = "N", Name = "N" }, who)),
            ["CanEditFinancePayrollPrivacy"] = async who => await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 9, Reason = "X" }, who)),
            ["CanApproveFinancePayrollPrivacy"] = async who => await Setup(s => s.DecideSmallestGroup(id, change, FinanceDecision.Approved, null, who)),
            ["CanRejectFinancePayrollPrivacy"] = async who => await Setup(s => s.DecideSmallestGroup(id, change, FinanceDecision.Rejected, why, who)),
            ["CanCreateFinanceStaffProvision"] = async who => await Provisions(p => p.Create(id, leave, who)),
            ["CanApproveFinanceStaffProvision"] = async who => await Provisions(p => p.Decide(id, provision, FinanceDecision.Approved, null, who)),
            ["CanRejectFinanceStaffProvision"] = async who => await Provisions(p => p.Decide(id, provision, FinanceDecision.Rejected, why, who)),
        };
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && (key.Contains("FinancePayroll") || key.Contains("FinanceStaffProvision"))).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var person = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(person)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outsider)).Errors[0].Code));
        }
        Refused(await Setup(s => s.SaveDepartment(id, new(), outsider)), "FinanceLedger.Company"); Refused(await Setup(s => s.AddUsualItems(id, outsider)), "FinanceLedger.Company");
        Refused(await Payrolls(p => p.List(id, null, 1, 20, outsider)), "FinanceLedger.Company"); Refused(await Payrolls(p => p.Read(id, payroll, outsider)), "FinanceLedger.Company");
        Refused(await Payrolls(p => p.Runs(id, outsider)), "FinanceLedger.Company"); Refused(await Payrolls(p => p.Template(id, outsider)), "FinanceLedger.Company");
        Refused(await Setup(s => s.Read(id, outsider)), "FinanceLedger.Company"); Refused(await Provisions(p => p.List(id, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Labour(l => l.Compare(id, new(2026, 1, 1), MonthEnd, outsider)), "FinanceLedger.Company"); Refused(await Open(o => o.Ageing(id, FinanceItemArea.Payroll, End, outsider)), "FinanceLedger.Company");
        var second = await Company("pharmaceutical", Books.Dollar);
        Refused(await Payrolls(p => p.Read(second, payroll, Books.Maker)), "FinanceLedger.Payroll"); Refused(await Payrolls(p => p.Decide(second, payroll, true, null, Books.Checker)), "FinanceLedger.Payroll");
        // Allowed: exactly the one key is enough for its step.
        static void Allowed(Result done) => Assert.True(done.IsSuccess, done.IsFailure ? done.Errors[0].Description : null);
        var approver = await Books.Person("CanApproveFinancePayroll");
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, approver] }, Books.Maker)));
        Refused(await Payrolls(p => p.Decide(id, payroll, true, null, Books.Maker)), "FinanceLedger.OwnWork");
        Allowed(await steps["CanApproveFinancePayroll"](approver));
        foreach (var key in steps.Keys.Where(key => !key.Contains("Reject") && key is not "CanApproveFinancePayroll" and not "CanImportFinancePayrollRun" and not "CanUploadFinancePayrollSheet" and not "CanEditFinancePayrollPrivacy"))
        {
            var one = await Books.Person(key);
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, one] }, Books.Maker)));
            Allowed(await steps[key](one));
        }
    }

    /// <summary>The test that decides this area: after any work, what is owed to each body equals its ledger accounts on every day.</summary>
    protected async Task Random_months_equal_the_ledger_on_every_day(int seed)
    {
        var random = new Random(seed); var id = await Ready();
        for (var day = new DateOnly(2026, 1, 31); day <= new DateOnly(2026, 6, 30); day = day.AddDays(7)) await Books.Rate(Math.Round(11 + (decimal)random.NextDouble() * 4, 4), day, id);
        var made = new List<FinancePayrollDto>(); var days = new HashSet<DateOnly> { new(2026, 1, 30), End };
        for (var month = 1; month <= 5; month++)
        {
            var end = new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1);
            decimal Any(int most) => Math.Round((decimal)random.NextDouble() * most + 1, 2);
            foreach (var kind in new[] { FinancePayrollKind.Regular, FinancePayrollKind.OffCycle, FinancePayrollKind.Correction })
            {
                var sign = kind == FinancePayrollKind.Correction && random.Next(2) == 0 ? -1 : 1;
                (string, string, int, decimal)[] rows = [(Production, "BASIC", 30, sign * (20_000 + Any(9_000))), (Quality, "BASIC", random.Next(1, 12), sign * Any(9_000)), (Administration, "SSNIT-EMPLOYER", 12, sign * Any(900)), (Administration, "TIER-2", 12, sign * Any(900)),
                    (null, "PAYE", 30, sign * Any(3_000)), (null, "SSNIT-STAFF", 30, sign * Any(900)), (null, "TIER-3", 9, sign * Any(300)), (null, "LOAN-REPAYMENT", 3, sign * Any(300))];
                var net = rows.Where(row => row.Item2 == "BASIC").Sum(row => row.Item4) - rows.Where(row => row.Item1 is null).Sum(row => row.Item4);
                made.Add(await Approve(id, await Upload(id, Form($"{month}-{kind}", Sheet(rows), net, 60, end, kind, kind == FinancePayrollKind.Correction ? made[^2].Id : null))));
            }
            days.Add(end);
            foreach (var debt in made[^3].Debts.Where(debt => debt.Use != Use.StaffLoans))
            {
                if (random.Next(4) == 0) continue;
                var (paid, part) = (end.AddDays(random.Next(1, 20)), random.Next(3) == 0 ? Math.Round(debt.Amount / 2, 2) : debt.Amount);
                var key = $"PAY-{month}-{debt.Use}";
                await Say(PayBody(id, key, paid, made[^3].Id, debt.Use, debt.Body, part, part));
                Assert.Equal((key, (string)null), (key, await Why(id, key))); days.Add(paid);
            }
            if (random.Next(2) == 0) { await Undo(id, made[^2].Entry.Id, end.AddDays(2)); days.Add(end.AddDays(2)); }
        }
        await Agrees(id, [.. days]);
        // Worked out another way: what each body is owed is its debts less its payments, in cedis.
        await using var db = Books.Open();
        foreach (var use in FinanceEventTypes.PayrollDebts.Keys)
        {
            var posted = await db.FinanceEntryLines.Where(line => line.Entry.CompanyId == id && line.Entry.Status == FinanceEntryStatus.Posted && line.Account.Control == use && line.CurrencyId == Books.Cedi).SumAsync(line => line.Credit > 0 ? line.CurrencyAmount : -line.CurrencyAmount);
            var reversed = made.Where(item => db.FinanceEntries.Any(entry => entry.ReversesEntryId == item.Entry.Id)).Select(item => item.Id).ToHashSet();
            var debts = made.Where(item => !reversed.Contains(item.Id)).SelectMany(item => item.Debts).Where(debt => debt.Use == use).Sum(debt => debt.Amount);
            var paid = (await db.FinanceEvents.Where(item => item.CompanyId == id && item.Type == FinanceEventType.PayrollDebtPaid).ToListAsync()).Where(item => item.PartyKey.StartsWith($"payroll:{use}:")).Sum(item => item.Amounts[0].Amount);
            Assert.Equal((use, debts - paid), (use, posted));
        }
    }
}
