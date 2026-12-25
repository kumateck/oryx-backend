using DOMAIN.Entities.FinanceLedger;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>One figure of a payroll before joining: a department, an item, how many people it is for and the total.</summary>
/// <param name="Department">Empty only for a deduction that names no department.</param>
internal sealed record FinancePayrollCell(FinancePayDepartment Department, FinancePayItem Item, int People, decimal Amount);

/// <summary>
/// Turns the figures of a payroll into what the books may hold. A figure that stands for fewer people than the company allows
/// is joined with another before anything is saved, so the ledger never holds one person's pay.
/// </summary>
internal sealed class FinancePayrollTotals
{
    public const string SmallDepartments = "Small departments", Staff = "Staff";

    public decimal GrossPay { get; private init; }
    public decimal EmployerCost { get; private init; }
    public decimal Deductions { get; private init; }
    public decimal NetPay => GrossPay - Deductions;
    public List<FinancePayrollItemTotal> Items { get; private init; }
    public List<FinancePayrollCost> Costs { get; private init; }
    public List<FinancePayrollDebt> Debts { get; private init; }

    public static Result<FinancePayrollTotals> Of(IReadOnlyCollection<FinancePayrollCell> cells, int people, int smallest, Guid staffCosts, DateOnly periodEnd, DateOnly payDate, bool correction)
    {
        var few = Error.Validation("FinanceLedger.PayrollPeople", $"This payroll is for fewer than {smallest} people, so its totals could show one person's pay. Add it to the next payroll, or bring several in together as one.");
        // The rows must agree, or the number typed on the form would be the only protection.
        var paid = cells.Where(item => item.Item.Kind == FinancePayItemKind.Pay).GroupBy(item => item.Department).Select(group => group.Max(item => item.People)).ToList();
        if (people < smallest || (paid.Count > 0 ? paid.Sum() : cells.GroupBy(item => item.Item).Select(group => group.Sum(item => item.People)).DefaultIfEmpty().Max()) < smallest) return few;
        // Nobody is in two departments, but one person can have many items.
        var counted = cells.Where(item => item.Department is not null).GroupBy(item => item.Department).Sum(group => group.Max(item => item.People));
        if (counted > people || cells.Any(item => item.People > people))
            return Error.Validation("FinanceLedger.PayrollPeople", "The rows count more people than the payroll has. Check the number of people.");
        if (!correction && cells.Any(item => item.Amount < 0)) return Error.Validation("FinanceLedger.PayrollAmount", "Only a correction can hold amounts below zero.");

        decimal Sum(FinancePayItemKind kind) => cells.Where(item => item.Item.Kind == kind).Sum(item => item.Amount);
        if (CostTotals(cells, smallest, staffCosts) is not { } costs) return few;
        var totals = new FinancePayrollTotals
        {
            GrossPay = Sum(FinancePayItemKind.Pay), EmployerCost = Sum(FinancePayItemKind.EmployerCost), Deductions = Sum(FinancePayItemKind.Deduction),
            Items = ItemTotals(cells, smallest), Costs = costs, Debts = DebtTotals(cells, periodEnd, payDate),
        };
        if (!correction && totals.NetPay < 0) return Error.Validation("FinanceLedger.PayrollAmount", "The deductions are more than the pay.");
        return totals.Debts.Count == 0 ? Error.Validation("FinanceLedger.PayrollAmount", "This payroll holds no amounts.") : totals;
    }

    private static List<FinancePayrollItemTotal> ItemTotals(IReadOnlyCollection<FinancePayrollCell> cells, int smallest)
    {
        var totals = new List<FinancePayrollItemTotal>();
        foreach (var kind in cells.GroupBy(item => item.Item.Kind).OrderBy(group => group.Key))
        {
            var items = kind.GroupBy(item => item.Item).Select(group => (group.Key.Name, People: group.Sum(item => item.People), Amount: group.Sum(item => item.Amount))).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var few = items.Where(item => item.People < smallest).ToList();
            var shown = items.Except(few).ToList();
            var other = kind.Key switch { FinancePayItemKind.Pay => "other pay", FinancePayItemKind.Deduction => "other deductions", _ => "other employer costs" };
            // The same people may have several small items, so small ones together still count as few and go into a large one.
            if (few.Count > 0 && shown.Count > 0)
            {
                var host = shown.MinBy(item => Math.Abs(item.Amount));
                shown[shown.IndexOf(host)] = ($"{host.Name} and {other}", host.People, host.Amount + few.Sum(item => item.Amount));
            }
            else if (few.Count > 0) shown.Add(($"{char.ToUpperInvariant(other[0])}{other[1..]}", 0, few.Sum(item => item.Amount)));
            totals.AddRange(shown.Where(item => item.Amount != 0).Select(item => new FinancePayrollItemTotal { Name = item.Name, Kind = kind.Key, Amount = item.Amount }));
        }
        return totals;
    }

    private sealed class Group
    {
        public Guid Account; public string WorkCentre, Name; public decimal Amount;
        /// <summary>By department, so a department that is split over accounts counts its people once.</summary>
        public Dictionary<FinancePayDepartment, int> Who = [];
        public int People => Who.Values.Sum();

        public void Take(Group other)
        {
            Amount += other.Amount;
            foreach (var (department, people) in other.Who) Who[department] = Math.Max(Who.GetValueOrDefault(department), people);
        }
    }

    /// <summary>Null when even all of them together stand for too few people.</summary>
    private static List<FinancePayrollCost> CostTotals(IReadOnlyCollection<FinancePayrollCell> cells, int smallest, Guid staffCosts)
    {
        var groups = new Dictionary<(FinancePayDepartment, Guid, string), Group>();
        foreach (var cell in cells.Where(item => item.Item.Kind != FinancePayItemKind.Deduction))
        {
            var parts = cell.Item.AccountId is { } own ? [new FinancePayDepartmentPart { AccountId = own, Percent = 100 }] : cell.Department.Parts;
            var left = cell.Amount;
            for (var i = 0; i < parts.Count; i++)
            {
                var share = i == parts.Count - 1 ? left : Math.Round(cell.Amount * parts[i].Percent / 100, 2, MidpointRounding.AwayFromZero);
                left -= share;
                var key = (cell.Department, parts[i].AccountId, parts[i].WorkCentre);
                if (!groups.TryGetValue(key, out var group)) groups[key] = group = new() { Account = parts[i].AccountId, WorkCentre = parts[i].WorkCentre, Name = cell.Department.Name };
                group.Who[cell.Department] = Math.Max(group.Who.GetValueOrDefault(cell.Department), cell.People);
                group.Amount += share;
            }
        }
        // First inside the same work centre, then the same account, so the cost stays where it belongs when it can.
        var joined = Join(groups.Values.ToList(), group => (group.Account, group.WorkCentre), smallest);
        joined = Join(joined, group => (group.Account, null), smallest);
        var few = joined.Where(group => group.People < smallest).ToList();
        var shown = joined.Except(few).ToList();
        if (few.Count > 0)
        {
            var rest = new Group { Account = staffCosts, Name = SmallDepartments };
            foreach (var group in few) rest.Take(group);
            // Too few even together: they join the smallest group that is shown.
            if (rest.People < smallest && shown.Count > 0) Host(shown).Take(rest); else shown.Add(rest);
        }
        if (shown.Any(group => group.People < smallest)) return null;
        return shown.Where(group => group.Amount != 0).OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase).ThenBy(group => group.WorkCentre)
            .GroupBy(group => (group.Name, group.WorkCentre, group.Account)).Select(same => new FinancePayrollCost
            {
                Department = same.Key.Name, WorkCentre = same.Key.WorkCentre, AccountId = same.Key.Account, Amount = same.Sum(group => group.Amount),
                DepartmentId = same.SelectMany(group => group.Who.Keys).Distinct().ToList() is [var only] ? only.DepartmentId : null,
            }).ToList();
    }

    private static Group Host(IEnumerable<Group> groups)
    {
        var host = groups.OrderBy(group => group.People).ThenBy(group => group.Name, StringComparer.Ordinal).First();
        if (!host.Name.EndsWith(Joined)) host.Name += Joined;
        return host;
    }

    private const string Joined = " and small departments";

    private static List<Group> Join(List<Group> groups, Func<Group, (Guid, string)> place, int smallest)
    {
        var result = new List<Group>();
        foreach (var same in groups.GroupBy(place))
        {
            var few = same.Where(group => group.People < smallest).ToList();
            var shown = same.Except(few).ToList();
            if (few.Count == 1 && shown.Count == 0) { result.Add(few[0]); continue; }
            if (few.Count > 0)
            {
                var (account, centre) = same.Key;
                var rest = new Group { Account = account, WorkCentre = centre, Name = SmallDepartments };
                foreach (var group in few) rest.Take(group);
                if (rest.People < smallest && shown.Count > 0) Host(shown).Take(rest); else shown.Add(rest);
            }
            result.AddRange(shown);
        }
        return result;
    }

    private static List<FinancePayrollDebt> DebtTotals(IReadOnlyCollection<FinancePayrollCell> cells, DateOnly periodEnd, DateOnly payDate)
    {
        var month = new DateOnly(periodEnd.Year, periodEnd.Month, 1).AddMonths(1);
        DateOnly Due(int? day) => month.AddDays(Math.Min(day ?? 31, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
        var net = cells.Sum(item => item.Item.Kind switch { FinancePayItemKind.Pay => item.Amount, FinancePayItemKind.Deduction => -item.Amount, _ => 0 });
        return cells.Where(item => item.Item.Kind != FinancePayItemKind.Pay).GroupBy(item => (Use: item.Item.Use!.Value, Body: item.Item.Body.Trim().ToLowerInvariant()))
            .Select(group => new FinancePayrollDebt { Use = group.Key.Use, Body = group.First().Item.Body.Trim(), Amount = group.Sum(item => item.Amount), DueDate = group.Min(item => Due(item.Item.DueDay)) })
            .Prepend(new() { Use = FinanceAccountRole.NetPayOwed, Body = Staff, Amount = net, DueDate = payDate })
            .Where(item => item.Amount != 0).OrderBy(item => item.Use).ThenBy(item => item.Body, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
