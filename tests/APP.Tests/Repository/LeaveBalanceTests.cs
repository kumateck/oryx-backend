using APP.Repository;
using APP.Services.Hr;
using APP.Services.Leave;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Designations;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Holidays;
using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.LeaveEntitlements;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using INFRASTRUCTURE.Migrations;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public sealed class LeaveBalanceTests
{
    private static DateTime Day(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>One person on 20 days a year, the annual leave type and saved rules. The days are given only when a test asks.</summary>
    private sealed class World : IAsyncDisposable
    {
        public HrTestWorld Hr { get; } = new();
        public Designation Analyst { get; } = new() { Id = Guid.NewGuid(), Name = "Analyst", MaximumLeaveDays = 20 };
        public LeaveType Annual { get; } = new() { Id = Guid.NewGuid(), Name = "Annual", IsPaid = true, DeductFromBalance = true, IsActive = true, NumberOfDays = 20 };
        public LeaveRules Rules { get; } = new() { Id = Guid.NewGuid() };
        public Employee Ama { get; }

        public World(Action<LeaveRules>? rules = null, bool saved = true, DateTime? employed = null)
        {
            rules?.Invoke(Rules);
            Ama = New("Ama", employed);
            Db.AddRange(Analyst, Annual);
            if (saved) Db.Add(Rules);
            Db.SaveChanges();
        }

        public INFRASTRUCTURE.Context.ApplicationDbContext Db => Hr.Db;
        public LeaveLedger Ledger => new(Db);
        public LeaveBalanceRepository Balances => new(Db, HrTestWorld.Stub<ICurrentUserService>());
        public HrDailyJobs Jobs => new(Db, new AlertRequestStager(Db));

        public Employee New(string name, DateTime? employed = null)
        {
            var person = new Employee
            {
                Id = Guid.NewGuid(), FirstName = name, LastName = "Test", StaffNumber = name, Status = EmployeeStatus.Active, Type = EmployeeType.Permanent,
                DepartmentId = Hr.Department.Id, DesignationId = Analyst.Id, DateEmployed = employed ?? Day(2020, 1, 1),
            };
            Db.Add(person);
            return person;
        }

        public async Task<LeaveRequest> Request(DateTime from, DateTime to, DateTime now, LeaveStatus status = LeaveStatus.Approved, LeaveType? type = null)
        {
            var request = new LeaveRequest
            {
                Id = Guid.NewGuid(), EmployeeId = Ama.Id, LeaveTypeId = (type ?? Annual).Id, StartDate = from, EndDate = to, LeaveStatus = status,
                Approved = status == LeaveStatus.Approved, RequestCategory = RequestCategory.LeaveRequest,
            };
            Db.Add(request);
            await Ledger.Settle(request, "Requested", now);
            return request;
        }

        public Task<int> Give(DateTime now) => Ledger.Give([Ama], now);
        public async Task<decimal> Left(int year) => await Db.LeaveEntries.Where(e => e.EmployeeId == Ama.Id && e.Year == year).SumAsync(e => e.Days);
        public ValueTask DisposeAsync() => Hr.DisposeAsync();
    }

    [Fact]
    public async Task The_whole_year_is_given_once_and_a_joiner_gets_the_months_that_are_left()
    {
        await using var w = new World();
        var kofi = w.New("Kofi", Day(2027, 7, 12));
        await w.Db.SaveChangesAsync();

        Assert.Equal(1, await w.Give(Day(2027, 1, 1)));
        Assert.Equal(0, await w.Give(Day(2027, 1, 2)));
        Assert.Equal(20, w.Ama.AnnualLeaveDays);
        Assert.Equal(0, await w.Ledger.Give([kofi], Day(2027, 3, 1)));
        await w.Ledger.Give([kofi], Day(2027, 7, 12));
        Assert.Equal(10, kofi.AnnualLeaveDays);

        // A person's own figure adds the difference. The designation and the first line stay as they were.
        w.Db.Add(new LeaveEntitlement { Id = Guid.NewGuid(), EmployeeId = w.Ama.Id, Year = 2027, DaysAllowed = 25 });
        await w.Db.SaveChangesAsync();
        Assert.Equal(1, await w.Give(Day(2027, 2, 1)));
        Assert.Equal([5m, 20m], await w.Db.LeaveEntries.Where(e => e.EmployeeId == w.Ama.Id).Select(e => e.Days).Order().ToListAsync());
    }

    [Fact]
    public async Task Nobody_gets_fewer_days_than_the_minimum()
    {
        await using var w = new World();
        w.Analyst.MaximumLeaveDays = 10;
        await w.Db.SaveChangesAsync();
        await w.Give(Day(2027, 1, 1));
        Assert.Equal(15, w.Ama.AnnualLeaveDays);
    }

    [Fact]
    public async Task Monthly_shares_add_up_to_the_year_and_missed_months_are_caught_up()
    {
        await using var w = new World(rules => (rules.Grant, rules.YearStartMonth) = (LeaveGrantMethod.MonthlyShare, 4));
        await w.Give(Day(2027, 4, 1));
        Assert.Equal(1.67m, w.Ama.AnnualLeaveDays);
        await w.Give(Day(2027, 6, 30));
        Assert.Equal(5, w.Ama.AnnualLeaveDays);
        await w.Give(Day(2028, 3, 31));
        Assert.Equal(20, w.Ama.AnnualLeaveDays);
        Assert.Equal(0, await w.Give(Day(2028, 3, 31)));
    }

    [Fact]
    public async Task Unused_days_carry_up_to_the_limit_and_expire_unless_used_in_time()
    {
        await using var w = new World(rules => (rules.CarryOverDays, rules.CarryOverMonths) = (5, 3));
        await w.Give(Day(2027, 1, 1));
        await w.Request(Day(2027, 6, 7), Day(2027, 6, 18), Day(2027, 5, 1));
        Assert.Equal(10, await w.Left(2027));

        await w.Give(Day(2028, 1, 1));
        Assert.Equal((0m, 25m), (await w.Left(2027), await w.Left(2028)));
        await w.Request(Day(2028, 2, 7), Day(2028, 2, 9), Day(2028, 1, 10));
        await w.Give(Day(2028, 3, 31));
        Assert.Equal(22, await w.Left(2028));
        await w.Give(Day(2028, 4, 1));
        await w.Give(Day(2028, 4, 2));
        Assert.Equal(20, await w.Left(2028));
    }

    [Fact]
    public async Task Days_taken_in_advance_come_off_the_next_year()
    {
        await using var w = new World();
        await w.Give(Day(2027, 1, 1));
        await w.Ledger.Adjust(w.Ama, -23, "Leave taken before the record began", Day(2027, 5, 1));
        await w.Give(Day(2028, 1, 1));
        Assert.Equal((0m, 17m), (await w.Left(2027), await w.Left(2028)));
    }

    [Fact]
    public async Task A_request_costs_working_days_without_holidays_and_gives_them_back_when_it_ends_early()
    {
        await using var w = new World();
        var now = Day(2027, 2, 1);
        await w.Give(now);
        w.Db.Add(new Holiday { Id = Guid.NewGuid(), Name = "Founders", Date = Day(2027, 3, 5) });
        await w.Db.SaveChangesAsync();

        // Monday 1 March to Friday 12 March, with the holiday on the first Friday.
        var request = await w.Request(Day(2027, 3, 1), Day(2027, 3, 12), now);
        Assert.Equal((9, 0, 11m), (request.PaidDays, request.UnpaidDays, w.Ama.AnnualLeaveDays));
        Assert.False(await w.Ledger.Settle(request, "Again", now));

        (request.LeaveStatus, request.RecallDate) = (LeaveStatus.Recalled, Day(2027, 3, 8));
        await w.Ledger.Settle(request, "Recalled", now);
        Assert.Equal((4, 16m), (request.PaidDays, w.Ama.AnnualLeaveDays));

        request.LeaveStatus = LeaveStatus.Cancelled;
        await w.Ledger.Settle(request, "Cancelled", now);
        Assert.Equal(20, w.Ama.AnnualLeaveDays);
        Assert.Equal([-9m, 4m, 5m], await w.Db.LeaveEntries.Where(e => e.LeaveRequestId == request.Id).Select(e => e.Days).Order().ToListAsync());
    }

    [Fact]
    public async Task A_holiday_announced_later_gives_the_day_back()
    {
        await using var w = new World();
        var now = Day(2027, 2, 1);
        await w.Give(now);
        await w.Request(Day(2027, 3, 1), Day(2027, 3, 5), now);
        Assert.Equal(0, await w.Jobs.RecountLeave(now));
        w.Db.Add(new Holiday { Id = Guid.NewGuid(), Name = "New holiday", Date = Day(2027, 3, 3) });
        await w.Db.SaveChangesAsync();
        Assert.Equal(1, await w.Jobs.RecountLeave(now));
        Assert.Equal(16, w.Ama.AnnualLeaveDays);
        Assert.Equal(0, await w.Jobs.RecountLeave(now));
    }

    [Fact]
    public async Task Leave_across_the_year_end_is_taken_from_each_year()
    {
        await using var w = new World();
        var now = Day(2027, 12, 1);
        await w.Give(now);
        // Monday 27 December to Friday 7 January.
        Assert.Null(await w.Ledger.Check(w.Ama, w.Annual, Day(2027, 12, 27), Day(2028, 1, 7), null, now));
        await w.Request(Day(2027, 12, 27), Day(2028, 1, 7), now);
        Assert.Equal((15m, -5m), (await w.Left(2027), await w.Left(2028)));
        await w.Give(Day(2028, 1, 1));
        Assert.Equal((0m, 30m), (await w.Left(2027), await w.Left(2028)));
    }

    [Fact]
    public async Task A_booking_counts_days_to_come_but_not_carried_days_that_will_have_expired()
    {
        await using var w = new World(rules => (rules.CarryOverDays, rules.CarryOverMonths) = (5, 3));
        await w.Give(Day(2027, 1, 1));
        await w.Give(Day(2028, 1, 1));
        var now = Day(2028, 1, 3);
        Assert.Equal(25, w.Ama.AnnualLeaveDays);

        // Five weeks from June need 25 days, but five of them expire in March.
        var refused = await w.Ledger.Check(w.Ama, w.Annual, Day(2028, 6, 5), Day(2028, 7, 7), null, now);
        Assert.Contains("20 are left", refused!.Description);
        Assert.Null(await w.Ledger.Check(w.Ama, w.Annual, Day(2028, 6, 5), Day(2028, 6, 30), null, now));
        Assert.Null(await w.Ledger.Check(w.Ama, w.Annual, Day(2028, 2, 14), Day(2028, 3, 17), null, now));

        await using var monthly = new World(rules => rules.Grant = LeaveGrantMethod.MonthlyShare);
        await monthly.Give(now);
        Assert.NotNull(await monthly.Ledger.Check(monthly.Ama, monthly.Annual, Day(2028, 2, 7), Day(2028, 2, 11), null, now));
        Assert.Null(await monthly.Ledger.Check(monthly.Ama, monthly.Annual, Day(2028, 3, 6), Day(2028, 3, 10), null, now));
    }

    [Fact]
    public async Task A_leave_type_cannot_be_used_for_more_days_than_it_allows()
    {
        await using var w = new World();
        var now = Day(2027, 2, 1);
        await w.Give(now);
        var casual = new LeaveType { Id = Guid.NewGuid(), Name = "Casual", IsPaid = true, DeductFromBalance = true, IsActive = true, NumberOfDays = 5 };
        var sick = new LeaveType { Id = Guid.NewGuid(), Name = "Sick", IsPaid = true, IsActive = true, NumberOfDays = 5 };
        w.Db.AddRange(casual, sick);
        await w.Db.SaveChangesAsync();

        foreach (var type in new[] { casual, sick })
        {
            var offset = type == casual ? 0 : 28;
            var (from, to) = (Day(2027, 3, 1).AddDays(offset), Day(2027, 3, 12).AddDays(offset));
            Assert.Equal("LeaveType.LimitReached", (await w.Ledger.Check(w.Ama, type, from, to, null, now))!.Code);
            Assert.Null(await w.Ledger.Check(w.Ama, type, from, from.AddDays(4), null, now));
            await w.Request(from, from.AddDays(2), now, LeaveStatus.Pending, type);
            Assert.Equal("LeaveType.LimitReached", (await w.Ledger.Check(w.Ama, type, from.AddDays(7), from.AddDays(9), null, now))!.Code);
        }
        Assert.Equal(17, w.Ama.AnnualLeaveDays);
    }

    [Fact]
    public async Task Changing_a_waiting_request_counts_its_own_days_as_free()
    {
        await using var w = new World();
        var now = Day(2027, 2, 1);
        await w.Give(now);
        var request = await w.Request(Day(2027, 3, 1), Day(2027, 3, 26), now, LeaveStatus.Pending);
        Assert.Equal(0, w.Ama.AnnualLeaveDays);
        Assert.Null(await w.Ledger.Check(w.Ama, w.Annual, Day(2027, 4, 5), Day(2027, 4, 30), request.Id, now));
        Assert.Equal("LeaveRequest.InsufficientBalance", (await w.Ledger.Check(w.Ama, w.Annual, Day(2027, 4, 5), Day(2027, 5, 3), request.Id, now))!.Code);
    }

    [Fact]
    public async Task A_confirmed_opening_balance_replaces_what_was_there_and_stands_for_the_year()
    {
        await using var w = new World();
        await w.Give(Day(2027, 1, 1));
        await w.Ledger.Open(w.Ama, 12.5m, Day(2028, 6, 1));
        Assert.Equal((0m, 12.5m), (await w.Left(2027), await w.Left(2028)));
        await w.Give(Day(2028, 6, 2));
        Assert.Equal(12.5m, w.Ama.AnnualLeaveDays);
        await w.Give(Day(2029, 1, 1));
        Assert.Equal(32.5m, w.Ama.AnnualLeaveDays);
    }

    [Fact]
    public async Task Opening_balances_are_all_set_or_none()
    {
        await using var w = new World(saved: false);
        w.New("Kofi");
        await w.Db.SaveChangesAsync();
        static SetOpeningBalancesRequest List(params (string, decimal)[] rows) =>
            new() { Balances = rows.Select(row => new OpeningBalanceDto { StaffNumber = row.Item1, Days = row.Item2 }).ToList() };

        Assert.Equal("LeaveBalance.Unknown", (await w.Balances.SetOpeningBalances(List(("Ama", 8), ("Yaw", 5)))).Error.Code);
        Assert.Equal("LeaveBalance.Duplicate", (await w.Balances.SetOpeningBalances(List(("Ama", 8), ("ama ", 5)))).Error.Code);
        Assert.Empty(w.Db.LeaveEntries);
        Assert.Equal(2, (await w.Balances.SetOpeningBalances(List(("ama", 8), ("Kofi", -2)))).Value);
        Assert.Equal(8, w.Ama.AnnualLeaveDays);
    }

    [Fact]
    public async Task Days_are_given_only_after_the_rules_are_saved_and_then_the_year_is_fixed()
    {
        await using var w = new World(saved: false);
        Assert.Equal(0, await w.Give(DateTime.UtcNow));
        var rules = (await w.Balances.GetRules()).Value;
        Assert.Equal((false, false), (rules.Saved, rules.YearStartFixed));

        rules.MinimumDays = 14;
        Assert.Equal("LeaveRules.Minimum", (await w.Balances.UpdateRules(rules)).Error.Code);
        rules.MinimumDays = 15;
        rules.Grades = [new LeaveGradeRuleDto { Level = EmployeeLevel.SeniorStaff, DaysPerYear = 28, CarryOverDays = 10 }];
        w.Ama.Level = EmployeeLevel.SeniorStaff;
        await w.Db.SaveChangesAsync();
        Assert.True((await w.Balances.UpdateRules(rules)).IsSuccess);
        Assert.Equal(28, w.Ama.AnnualLeaveDays);

        rules.YearStartMonth = 4;
        Assert.Equal("LeaveRules.YearStart", (await w.Balances.UpdateRules(rules)).Error.Code);
        var saved = (await w.Balances.GetRules()).Value;
        Assert.Equal((true, true, 10), (saved.Saved, saved.YearStartFixed, Assert.Single(saved.Grades).CarryOverDays));
    }

    [Fact]
    public async Task Somebody_who_leaves_is_owed_what_they_earned_and_not_the_leave_they_never_took()
    {
        await using var w = new World();
        await w.Give(Day(2027, 1, 1));
        await w.Request(Day(2027, 8, 2), Day(2027, 8, 6), Day(2027, 5, 1));
        await w.Request(Day(2027, 3, 1), Day(2027, 3, 5), Day(2027, 1, 5));
        // 184 of 365 days were not worked, so 10.08 of the 20 days were not earned.
        Assert.Equal(4.92m, await w.Ledger.OnLeaving(w.Ama, Day(2027, 6, 30)));
        Assert.Null(await w.Ledger.OnLeaving(w.New("Kofi"), Day(2027, 6, 30)));
    }

    [Fact]
    public async Task The_statement_explains_the_balance_line_by_line()
    {
        await using var w = new World();
        var now = DateTime.UtcNow;
        await w.Give(now);
        await w.Ledger.Adjust(w.Ama, 2, "Worked on a public holiday", now);
        var statement = (await w.Balances.GetStatement(w.Ama.Id, null)).Value;
        Assert.Equal(22, statement.Balance.Balance);
        Assert.Equal(statement.Balance.Balance, statement.Lines[^1].Balance);
        Assert.Contains(statement.Lines, line => line.Note == "Worked on a public holiday");
        Assert.Equal("LeaveBalance.Reason", (await w.Balances.Adjust(w.Ama.Id, new AdjustLeaveBalanceRequest { Days = 1, Reason = " " })).Error.Code);
        Assert.Equal("LeaveBalance.Days", (await w.Balances.Adjust(w.Ama.Id, new AdjustLeaveBalanceRequest { Days = 0, Reason = "None" })).Error.Code);
        Assert.False((await w.Balances.GetMyLeave(null)).Value.IsEmployee);
    }

    [Fact]
    public async Task Only_requests_nobody_decided_expire_and_their_days_come_back()
    {
        await using var w = new World();
        var now = Day(2027, 6, 1);
        await w.Give(now);
        var approved = await w.Request(Day(2027, 3, 1), Day(2027, 3, 5), now);
        var undecided = await w.Request(Day(2027, 3, 8), Day(2027, 3, 12), now, LeaveStatus.Pending);
        var rejected = await w.Request(Day(2027, 3, 15), Day(2027, 3, 19), now, LeaveStatus.Rejected);
        Assert.Equal(10, w.Ama.AnnualLeaveDays);

        // The time allowed runs from the day the request was made, which the database stamps with today.
        var later = new[] { now, DateTime.UtcNow.AddDays(40) }.Max();
        Assert.Equal(1, await w.Jobs.ExpireLeaveRequests(later));
        Assert.Equal([LeaveStatus.Approved, LeaveStatus.Expired, LeaveStatus.Rejected], new[] { approved, undecided, rejected }.Select(r => r.LeaveStatus));
        Assert.Equal(15, await w.Left(2027) + await w.Left(2028));
    }

    [Fact]
    public async Task Leave_under_way_is_recalled_not_deleted_and_future_leave_returns_its_days_when_cancelled()
    {
        await using var w = new HrTestWorld();
        var type = new LeaveType { Id = Guid.NewGuid(), Name = "Annual", IsPaid = true, DeductFromBalance = true, IsActive = true };
        w.Db.Add(type);
        var ama = w.Person("Ama");
        await w.Db.SaveChangesAsync();
        async Task<Guid> Approved(int from, int to)
        {
            var created = await w.Leave.CreateLeaveOrAbsenceRequest(new CreateLeaveRequest
            {
                EmployeeId = ama.Id, LeaveTypeId = type.Id, StartDate = HrTestWorld.Today.AddDays(from), EndDate = HrTestWorld.Today.AddDays(to),
                RequestCategory = RequestCategory.LeaveRequest, ContactPerson = "Esi", ContactPersonNumber = "0200000000",
            });
            var row = await w.Db.LeaveRequests.SingleAsync(l => l.Id == created.Value);
            (row.LeaveStatus, row.Approved) = (LeaveStatus.Approved, true);
            await w.Db.SaveChangesAsync();
            return row.Id;
        }

        var current = await Approved(-7, 6);
        var future = await Approved(14, 20);
        Assert.Equal(5, ama.AnnualLeaveDays);
        Assert.Equal("LeaveRequest.Taken", (await w.Leave.DeleteLeaveRequest(current, Guid.NewGuid())).Error.Code);
        Assert.True((await w.Leave.CancelLeaveRequest(future)).IsSuccess);
        Assert.Equal(10, ama.AnnualLeaveDays);
        Assert.False((await w.Leave.CancelLeaveRequest(future)).IsSuccess);

        // Seven days of the fortnight remain, whatever weekday the test runs on, and they hold five working days.
        Assert.True((await w.Leave.SubmitLeaveRecallRequest(new CreateLeaveRecallRequest { EmployeeId = ama.Id, LeaveRequestId = current, RecallDate = HrTestWorld.Today })).IsSuccess);
        Assert.Equal(15, ama.AnnualLeaveDays);
    }

    [Fact]
    public void New_keys_go_to_the_roles_that_already_do_the_work()
    {
        var keys = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToHashSet();
        Assert.Equal(6, AddLeaveRecord.Grants.Select(grant => grant.Granted).Distinct().Count());
        Assert.All(AddLeaveRecord.Grants, grant => Assert.True(keys.Contains(grant.Existing) && keys.Contains(grant.Granted)));
    }
}
