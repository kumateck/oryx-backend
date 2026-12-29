using System.Reflection;
using APP.IRepository;
using APP.Repository;
using APP.Services.Background;
using APP.Services.Employees;
using APP.Services.Hr;
using APP.Services.Leave;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Designations;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.LeaveTypes;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Recruitment;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.StaffCases;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Contracts and job history, leavers, recruitment, discipline and grievance, and leave people ask for themselves.</summary>
public sealed class HrFunctionTests
{
    private static readonly DateTime Today = HrTestWorld.Today;

    /// <summary>A login whose role holds exactly these keys.</summary>
    private static async Task<Guid> User(HrTestWorld w, Guid? department, params string[] keys)
    {
        var user = new User { Id = Guid.NewGuid(), UserName = Guid.NewGuid().ToString(), FirstName = "Login", LastName = "Test", DepartmentId = department };
        var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
        w.Db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        var claim = (await w.Db.RoleClaims.MaxAsync(item => (int?)item.Id) ?? 0) + 1;
        foreach (var key in keys)
        {
            w.Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            w.Db.PermissionTypes.Add(new PermissionType { RoleClaimId = claim++, Key = key, Type = "Access" });
        }
        await w.Db.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<Employee> Person(HrTestWorld w, string name, DateTime? employed = null)
    {
        var person = w.Person(name, employed);
        await w.Db.SaveChangesAsync();
        return person;
    }

    private static HrDailyJobs Jobs(HrTestWorld w) => new(w.Db, new AlertRequestStager(w.Db));

    // ---------------------------------------------------------------- contracts

    private static EmploymentContractRepository Contracts(HrTestWorld w) => new(w.Db, HrTestWorld.Stub<SHARED.Services.Identity.ICurrentUserService>());

    private static SaveEmploymentContractRequest Contract(Employee person, ContractKind kind, int from, int? to = null, int? probation = null) => new()
    {
        EmployeeId = person.Id, Kind = kind, StartDate = Today.AddDays(from), EndDate = to is { } end ? Today.AddDays(end) : null,
        ProbationEndDate = probation is { } day ? Today.AddDays(day) : null,
    };

    [Fact]
    public async Task A_new_contract_closes_the_one_before_it_and_the_employee_record_follows()
    {
        await using var w = new HrTestWorld();
        var ama = await Person(w, "Ama");
        Assert.True((await Contracts(w).Create(Contract(ama, ContractKind.Temporary, -60, 10))).IsSuccess);
        Assert.Equal(EmployeeType.Casual, ama.Type);
        Assert.Equal("EmploymentContract.Start", (await Contracts(w).Create(Contract(ama, ContractKind.Permanent, -60))).Error.Code);
        Assert.True((await Contracts(w).Create(Contract(ama, ContractKind.Permanent, 0, probation: 90))).IsSuccess);

        Assert.Equal(EmployeeType.Permanent, ama.Type);
        var file = (await Contracts(w).GetFile(ama.Id)).Value;
        Assert.Equal([null, Today], file.Contracts.Select(item => item.ClosedOn));
        Assert.Equal(["Casual", "Permanent"], file.History.Where(item => item.What == "Type of employment").Select(item => item.To).Order());
    }

    [Fact]
    public async Task Contract_dates_must_make_sense()
    {
        await using var w = new HrTestWorld();
        var ama = await Person(w, "Ama", Today.AddDays(-100));
        async Task<string> Code(SaveEmploymentContractRequest request) => (await Contracts(w).Create(request)).Error.Code;
        Assert.Equal("EmploymentContract.Start", await Code(Contract(ama, ContractKind.Permanent, -101)));
        Assert.Equal("EmploymentContract.End", await Code(Contract(ama, ContractKind.Permanent, 0, 30)));
        Assert.Equal("EmploymentContract.End", await Code(Contract(ama, ContractKind.FixedTerm, 0)));
        Assert.Equal("EmploymentContract.End", await Code(Contract(ama, ContractKind.FixedTerm, 0, -1)));
        Assert.Equal("EmploymentContract.Probation", await Code(Contract(ama, ContractKind.FixedTerm, 0, 30, 31)));
    }

    [Fact]
    public async Task Probation_is_extended_with_a_reason_and_confirmed_once()
    {
        await using var w = new HrTestWorld();
        var ama = await Person(w, "Ama");
        var id = (await Contracts(w).Create(Contract(ama, ContractKind.Permanent, -90, probation: 5))).Value;
        Assert.Equal(ContractAttention.ProbationEnding, (await Contracts(w).GetFile(ama.Id)).Value.Attention);
        Assert.Equal("EmploymentContract.Probation", (await Contracts(w).ExtendProbation(id, new ExtendProbationRequest { ProbationEndDate = Today, Reason = "x" })).Error.Code);
        Assert.Equal("EmploymentContract.Reason", (await Contracts(w).ExtendProbation(id, new ExtendProbationRequest { ProbationEndDate = Today.AddDays(90) })).Error.Code);
        Assert.True((await Contracts(w).ExtendProbation(id, new ExtendProbationRequest { ProbationEndDate = Today.AddDays(90), Reason = "Long absence" })).IsSuccess);
        Assert.Equal(ContractAttention.None, (await Contracts(w).GetFile(ama.Id)).Value.Attention);

        Assert.Equal("EmploymentContract.ConfirmDate", (await Contracts(w).Confirm(id, new ConfirmEmploymentRequest { Date = Today.AddDays(1) })).Error.Code);
        Assert.True((await Contracts(w).Confirm(id, new ConfirmEmploymentRequest { Date = Today })).IsSuccess);
        Assert.Equal("EmploymentContract.Confirmed", (await Contracts(w).Confirm(id, new ConfirmEmploymentRequest { Date = Today })).Error.Code);
    }

    [Fact]
    public void Temporary_contracts_without_a_break_count_together_towards_the_limit()
    {
        var day = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc);
        var person = new Employee { Id = Guid.NewGuid(), Type = EmployeeType.Casual, DateEmployed = day.AddYears(-1) };
        EmploymentContract Job(DateTime from, DateTime to, DateTime? closed) => new() { Kind = ContractKind.Temporary, StartDate = from, EndDate = to, ClosedOn = closed };
        var rules = new EmploymentRules();

        // 1 February to 31 March, then 1 April on: one stretch, so six months are up on 1 August.
        var joined = new[] { Job(new(2026, 2, 1), new(2026, 3, 31), new DateTime(2026, 4, 1)), Job(new(2026, 4, 1), new(2026, 9, 30), null) };
        Assert.Equal((ContractAttention.None, null), ContractWatch.Look(person, joined, rules, day));
        Assert.Equal((ContractAttention.TemporaryLimit, new DateTime(2026, 8, 1)), ContractWatch.Look(person, joined, rules, day.AddDays(1)));

        // A week between them starts the count again.
        var broken = new[] { Job(new(2026, 2, 1), new(2026, 3, 24), new DateTime(2026, 4, 1)), Job(new(2026, 4, 1), new(2026, 9, 30), null) };
        Assert.Equal(new DateTime(2026, 4, 1), ContractWatch.TemporarySince(person, broken));
        Assert.Equal(person.DateEmployed, ContractWatch.TemporarySince(person, []));
    }

    [Fact]
    public async Task Ending_contracts_are_reminded_once_and_not_to_the_person_themselves()
    {
        await using var w = new HrTestWorld();
        var keeper = await User(w, null, PermissionKeys.CanCreateEmploymentContract);
        var ama = await Person(w, "Ama");
        var hr = await Person(w, "Hana");
        hr.UserId = keeper;
        await Contracts(w).Create(Contract(ama, ContractKind.FixedTerm, -300, 10));
        await Contracts(w).Create(Contract(hr, ContractKind.FixedTerm, -300, 10));
        Assert.Equal(1, await Jobs(w).RemindContracts(DateTime.UtcNow));
        await w.Db.SaveChangesAsync();
        Assert.Equal(0, await Jobs(w).RemindContracts(DateTime.UtcNow));
        // Once more when it is over.
        Assert.Equal(1, await Jobs(w).RemindContracts(DateTime.UtcNow.AddDays(11)));
    }

    [Fact]
    public async Task Casual_staff_with_no_contract_recorded_are_one_alert_a_month()
    {
        await using var w = new HrTestWorld();
        await User(w, null, PermissionKeys.CanCreateEmploymentContract);
        foreach (var name in new[] { "Ama", "Kofi", "Esi" })
            (await Person(w, name)).Type = EmployeeType.Casual;
        await w.Db.SaveChangesAsync();
        Assert.Equal(1, await Jobs(w).RemindContracts(Today.AddYears(2)));
        await w.Db.SaveChangesAsync();
        Assert.Contains("3 casual staff have worked more than 6 months with no contract recorded", (await w.Db.Set<DOMAIN.Entities.Notifications.AlertDispatchRequest>().SingleAsync()).Message);
        Assert.Equal(0, await Jobs(w).RemindContracts(Today.AddYears(2)));
        Assert.Equal(1, await Jobs(w).RemindContracts(Today.AddYears(2).AddMonths(1)));
    }

    [Fact]
    public async Task Contract_and_leaver_reminders_do_not_reach_another_production_department()
    {
        await using var w = new HrTestWorld();
        w.Department.Type = DepartmentType.Production;
        var other = new Department { Id = Guid.NewGuid(), Name = "Ointment", Type = DepartmentType.Production };
        w.Db.Add(other);
        await w.Db.SaveChangesAsync();
        string[] keys = [PermissionKeys.CanCreateEmploymentContract, PermissionKeys.CanCompleteLeaver];
        var own = await User(w, w.Department.Id, keys);
        await User(w, other.Id, keys);
        var hr = await User(w, null, keys);
        var ama = await Person(w, "Ama");
        await Contracts(w).Create(Contract(ama, ContractKind.FixedTerm, -300, 10));
        w.Db.Add(new LeaverCase { Id = Guid.NewGuid(), EmployeeId = ama.Id, LastDay = Today.AddDays(-2), Status = LeaverStatus.Open });
        await w.Db.SaveChangesAsync();

        Assert.Equal(1, await Jobs(w).RemindLeavers(DateTime.UtcNow));
        Assert.Equal(1, await Jobs(w).RemindContracts(DateTime.UtcNow));
        await w.Db.SaveChangesAsync();
        var alerts = await w.Db.Set<DOMAIN.Entities.Notifications.AlertDispatchRequest>().ToListAsync();
        Assert.All(alerts, alert => Assert.Equal(new[] { own, hr }.Order(), alert.AssignedUserIds.Order()));

        // The count for the whole company is only for people outside Production.
        (await Person(w, "Kofi")).Type = EmployeeType.Casual;
        await w.Db.SaveChangesAsync();
        await Jobs(w).RemindContracts(Today.AddYears(2));
        await w.Db.SaveChangesAsync();
        var company = await w.Db.Set<DOMAIN.Entities.Notifications.AlertDispatchRequest>().SingleAsync(alert => alert.SourceKey.StartsWith("contract:unrecorded"));
        Assert.Equal([hr], company.AssignedUserIds);
    }

    [Fact]
    public async Task Moves_are_written_to_the_history_with_the_names_of_the_time()
    {
        await using var w = new HrTestWorld();
        var quality = new Department { Id = Guid.NewGuid(), Name = "Quality" };
        w.Db.Add(quality);
        var ama = await Person(w, "Ama");
        (ama.DepartmentId, ama.Level) = (quality.Id, EmployeeLevel.SeniorStaff);
        await JobHistory.Record(w.Db, ama, Today);
        await w.Db.SaveChangesAsync();
        quality.Name = "Quality Assurance";
        await w.Db.SaveChangesAsync();
        var lines = await w.Db.JobHistory.OrderBy(item => item.What).Select(item => new { item.What, item.From, item.To }).ToListAsync();
        Assert.Equal([new { What = "Department", From = (string?)"Production", To = (string?)"Quality" }, new { What = "Grade", From = (string?)null, To = (string?)"Senior staff" }], lines!);
    }

    // ---------------------------------------------------------------- leavers

    private static LeaverRepository Leavers(HrTestWorld w, Guid user) => new(w.Db, HrTestWorld.Stub<IBackgroundWorkerService>(), new As(user));

    private static readonly string[] Hr = [PermissionKeys.CanViewLeavers, PermissionKeys.CanCreateLeaver, PermissionKeys.CanEditLeaver, PermissionKeys.CanClearLeaverItem, PermissionKeys.CanCompleteLeaver];

    private static StartLeaverRequest Leaving(Employee person, int lastDay = 0) => new()
    {
        EmployeeId = person.Id, Reason = EmployeeInactiveStatus.Resignation, NoticeDate = Today.AddDays(-30), LastDay = Today.AddDays(lastDay),
    };

    [Fact]
    public async Task A_deceased_leaver_keeps_the_interview_visible_without_requiring_sign_off()
    {
        await using var w = new HrTestWorld();
        var repo = Leavers(w, await User(w, null, Hr));
        var ama = await Person(w, "Ama");
        await repo.SaveChecklist(new SaveLeaverChecklistRequest { Items = [new() { Name = "Exit interview held" }, new() { Name = "Laptop" }] });
        var id = (await repo.Start(Leaving(ama))).Value;
        UpdateLeaverRequest Change(EmployeeInactiveStatus reason) => new() { Reason = reason, NoticeDate = Today.AddDays(-30), LastDay = Today, LeaveDaysToPay = 0 };
        Assert.True((await repo.Update(id, Change(EmployeeInactiveStatus.Deceased))).IsSuccess);
        var record = (await repo.GetLeaver(id)).Value;
        Assert.True(record.Checklist[0].NotApplicable);
        Assert.False(record.Checklist[0].IsMine);
        Assert.Equal(1, Assert.Single((await repo.GetLeavers(1, 10, null, null)).Value.Data).Items);
        var sign = new ClearLeaverItemRequest { Cleared = true };
        Assert.Equal("Leaver.NotApplicable", (await repo.Clear(id, record.Checklist[0].Id, sign)).Error.Code);
        Assert.Equal("Leaver.Waiting", (await repo.Complete(id)).Error.Code);
        Assert.True((await repo.Clear(id, record.Checklist[1].Id, sign)).IsSuccess);
        await repo.Update(id, Change(EmployeeInactiveStatus.Resignation));
        Assert.Equal("Leaver.Waiting", (await repo.Complete(id)).Error.Code);
        await repo.Update(id, Change(EmployeeInactiveStatus.Deceased));
        Assert.True((await repo.Complete(id)).IsSuccess);
    }

    [Fact]
    public async Task A_leaver_is_completed_after_the_last_day_with_everything_signed_off_and_the_sign_in_closes()
    {
        await using var w = new HrTestWorld();
        var (hr, it) = (await User(w, null, Hr), new Department { Id = Guid.NewGuid(), Name = "IT" });
        w.Db.Add(it);
        var clerk = await User(w, it.Id, PermissionKeys.CanViewLeavers, PermissionKeys.CanClearLeaverItem);
        var ama = await Person(w, "Ama");
        ama.UserId = await User(w, w.Department.Id);
        await Contracts(w).Create(Contract(ama, ContractKind.Permanent, -200));
        Assert.True((await Leavers(w, hr).SaveChecklist(new SaveLeaverChecklistRequest { Items = [new() { Name = "Laptop", DepartmentId = it.Id }, new() { Name = "Exit interview" }] })).IsSuccess);

        var id = (await Leavers(w, hr).Start(Leaving(ama))).Value;
        Assert.Equal("Leaver.Exists", (await Leavers(w, hr).Start(Leaving(ama))).Error.Code);
        var seen = (await Leavers(w, clerk).GetLeaver(id)).Value;
        Assert.Null(seen.Details);
        Assert.Equal([true, false], seen.Checklist.Select(item => item.IsMine));
        var done = new ClearLeaverItemRequest { Cleared = true };
        Assert.Equal("Leaver.OtherDepartment", (await Leavers(w, clerk).Clear(id, seen.Checklist[1].Id, done)).Error.Code);
        Assert.True((await Leavers(w, clerk).Clear(id, seen.Checklist[0].Id, done)).IsSuccess);

        Assert.Equal("Leaver.Waiting", (await Leavers(w, hr).Complete(id)).Error.Code);
        Assert.True((await Leavers(w, hr).Clear(id, seen.Checklist[1].Id, done)).IsSuccess);
        Assert.Equal("Leaver.LeaveDays", (await Leavers(w, hr).Complete(id)).Error.Code);
        Assert.True((await Leavers(w, hr).Update(id, new UpdateLeaverRequest { Reason = EmployeeInactiveStatus.Resignation, NoticeDate = Today.AddDays(-30), LastDay = Today, LeaveDaysToPay = 4.5m })).IsSuccess);
        Assert.True((await Leavers(w, hr).Complete(id)).IsSuccess);

        Assert.Equal((EmployeeStatus.Inactive, EmployeeInactiveStatus.Resignation, Today), (ama.Status, ama.InactiveStatus!.Value, ama.ExitDate!.Value));
        Assert.True((await w.Db.Users.SingleAsync(item => item.Id == ama.UserId)).IsDisabled);
        Assert.Equal(Today, (await w.Db.EmploymentContracts.SingleAsync()).ClosedOn);
        Assert.Contains(await w.Db.JobHistory.ToListAsync(), item => item is { What: "Left", To: "Resignation" });
        Assert.Equal("Leaver.Closed", (await Leavers(w, hr).Complete(id)).Error.Code);
    }

    [Fact]
    public async Task Nobody_completes_before_the_last_day_or_handles_their_own_leaving()
    {
        await using var w = new HrTestWorld();
        var hr = await User(w, null, Hr);
        var ama = await Person(w, "Ama");
        var id = (await Leavers(w, hr).Start(Leaving(ama, 5))).Value;
        await Leavers(w, hr).Update(id, new UpdateLeaverRequest { NoticeDate = Today, LastDay = Today.AddDays(5), LeaveDaysToPay = 0 });
        Assert.Equal("Employee.ExitDate", (await Leavers(w, hr).Complete(id)).Error.Code);
        Assert.Equal(EmployeeStatus.Active, (await w.Db.Employees.AsNoTracking().SingleAsync()).Status);

        var me = await Person(w, "Hana");
        me.UserId = hr;
        await w.Db.SaveChangesAsync();
        Assert.Equal("Access.Self", (await Leavers(w, hr).Start(Leaving(me))).Error.Code);
        Assert.Equal("Leaver.Reason", (await Leavers(w, hr).Cancel(id, new CancelLeaverRequest())).Error.Code);
        Assert.True((await Leavers(w, hr).Cancel(id, new CancelLeaverRequest { Reason = "Stays" })).IsSuccess);
        Assert.True((await Leavers(w, hr).Start(Leaving(ama, 9))).IsSuccess);
    }

    [Fact]
    public async Task An_open_leaver_whose_last_day_passed_is_reminded_weekly()
    {
        await using var w = new HrTestWorld();
        var hr = await User(w, null, Hr);
        await Leavers(w, hr).Start(Leaving(await Person(w, "Ama")));
        async Task<int> On(int day) { var sent = await Jobs(w).RemindLeavers(DateTime.UtcNow.AddDays(day)); await w.Db.SaveChangesAsync(); return sent; }
        var sent = new List<int>();
        foreach (var day in new[] { 0, 1, 2, 8 }) sent.Add(await On(day));
        Assert.Equal([0, 1, 0, 1], sent);
    }

    // ---------------------------------------------------------------- recruitment

    private static RecruitmentRepository Hiring(HrTestWorld w, Guid user, bool sent = true)
    {
        var employees = DispatchProxy.Create<IEmployeeRepository, Inviter>();
        ((Inviter)(object)employees).Sent = sent;
        return new RecruitmentRepository(w.Db, employees, new As(user));
    }

    private static async Task<Guid> Requisition(HrTestWorld w, StaffRequisitionStatus status = StaffRequisitionStatus.Approved, int staff = 1)
    {
        var job = new Designation { Id = Guid.NewGuid(), Name = "Analyst" };
        var requisition = new StaffRequisition { Id = Guid.NewGuid(), StaffRequired = staff, StaffRequisitionStatus = status, DepartmentId = w.Department.Id, DesignationId = job.Id, RequestUrgency = Today.AddDays(60) };
        w.Db.AddRange(job, requisition);
        await w.Db.SaveChangesAsync();
        return requisition.Id;
    }

    [Fact]
    public async Task A_vacancy_comes_from_an_approved_requisition_and_only_once()
    {
        await using var w = new HrTestWorld();
        var hr = Hiring(w, Guid.NewGuid());
        var waiting = await Requisition(w, StaffRequisitionStatus.Pending);
        Assert.Equal("Vacancy.Requisition", (await hr.CreateVacancy(new CreateVacancyRequest { StaffRequisitionId = waiting })).Error.Code);
        var approved = await Requisition(w);
        Assert.Equal([approved], (await hr.GetChoices()).Value.Select(item => item.Id));
        Assert.True((await hr.CreateVacancy(new CreateVacancyRequest { StaffRequisitionId = approved })).IsSuccess);
        Assert.Equal("Vacancy.Exists", (await hr.CreateVacancy(new CreateVacancyRequest { StaffRequisitionId = approved })).Error.Code);
        Assert.Empty((await hr.GetChoices()).Value);
    }

    [Fact]
    public async Task A_candidate_goes_from_applying_to_an_invitation_and_the_vacancy_fills()
    {
        await using var w = new HrTestWorld();
        var maker = await User(w, null, PermissionKeys.CanMakeJobOffer);
        var viewer = await User(w, null, PermissionKeys.CanViewCandidates);
        var hr = Hiring(w, maker);
        var vacancy = (await hr.CreateVacancy(new CreateVacancyRequest { StaffRequisitionId = await Requisition(w) })).Value;
        Assert.Equal("Candidate.Contact", (await hr.CreateCandidate(vacancy, new SaveCandidateRequest { Name = "Yaw" })).Error.Code);
        var yaw = (await hr.CreateCandidate(vacancy, new SaveCandidateRequest { Name = "Yaw", Email = "yaw@example.test" })).Value;
        var efua = (await hr.CreateCandidate(vacancy, new SaveCandidateRequest { Name = "Efua", PhoneNumber = "0200000000" })).Value;
        Assert.Equal("Candidate.Exists", (await hr.CreateCandidate(vacancy, new SaveCandidateRequest { Name = "Y", Email = "YAW@example.test" })).Error.Code);

        var offer = new JobOfferRequest { Type = EmployeeType.Permanent, Salary = 5000, StartDate = Today.AddDays(30) };
        Assert.Equal("Candidate.Changed", (await hr.Offer(yaw, offer)).Error.Code);
        Assert.True((await hr.Shortlist(yaw)).IsSuccess);
        Assert.True((await hr.PlanInterview(yaw, new PlanInterviewRequest { InterviewAt = DateTime.UtcNow.AddDays(2) })).IsSuccess);
        Assert.Equal("Candidate.Score", (await hr.AddInterviewNote(yaw, new InterviewNoteRequest { Score = 6, Text = "Good" })).Error.Code);
        Assert.True((await hr.AddInterviewNote(yaw, new InterviewNoteRequest { Score = 4, Text = "Good" })).IsSuccess);
        Assert.Equal("Candidate.Changed", (await hr.Hire(yaw)).Error.Code);
        Assert.True((await hr.Offer(yaw, offer)).IsSuccess);
        Assert.Equal(5000, (await hr.GetCandidate(yaw)).Value.Offer.Salary);
        Assert.Null((await Hiring(w, viewer).GetCandidate(yaw)).Value.Offer);
        Assert.True((await hr.AcceptOffer(yaw)).IsSuccess);

        Assert.Equal("Candidate.Invitation", (await Hiring(w, maker, sent: false).Hire(yaw)).Error.Code);
        Assert.Equal(CandidateStage.OfferAccepted, (await w.Db.Candidates.AsNoTracking().SingleAsync(item => item.Id == yaw)).Stage);
        Assert.True((await hr.Hire(yaw)).IsSuccess);
        Assert.Equal(VacancyStatus.Filled, (await hr.GetVacancy(vacancy)).Value.Status);
        Assert.Equal("Vacancy.NotOpen", (await hr.Shortlist(efua)).Error.Code);
        // The invitation can be sent again after the vacancy is filled.
        Assert.True((await hr.Hire(yaw)).IsSuccess);
    }

    [Fact]
    public async Task Erasing_a_closed_candidate_removes_what_identifies_them()
    {
        await using var w = new HrTestWorld();
        var hr = Hiring(w, Guid.NewGuid());
        var vacancy = (await hr.CreateVacancy(new CreateVacancyRequest { StaffRequisitionId = await Requisition(w) })).Value;
        var yaw = (await hr.CreateCandidate(vacancy, new SaveCandidateRequest { Name = "Yaw", Email = "yaw@example.test", PhoneNumber = "020", Summary = "Chemist" })).Value;
        Assert.Equal("Candidate.Open", (await hr.Erase(yaw)).Error.Code);
        Assert.True((await hr.Close(yaw, new CloseCandidateRequest { Reason = "Not enough experience" })).IsSuccess);
        Assert.True((await hr.Erase(yaw)).IsSuccess);
        var row = await w.Db.Candidates.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        Assert.Equal(("Erased", null, null, null, null), (row.Name, row.Email, row.PhoneNumber, row.Summary, row.CloseReason));
        Assert.Empty((await hr.GetCandidates(vacancy)).Value);
    }

    // ---------------------------------------------------------------- discipline and grievance

    private static StaffCaseRepository Cases(HrTestWorld w, Guid user) => new(w.Db, new As(user));

    private static SaveStaffCaseRequest Case(Employee person, StaffCaseKind kind = StaffCaseKind.Discipline) => new()
    {
        EmployeeId = person.Id, Kind = kind, Title = "Late", Details = "Late three times", HappenedOn = Today,
    };

    private static DecideStaffCaseRequest Decision(StaffCaseOutcome outcome, int? until = null, int? from = null) => new()
    {
        Outcome = outcome, Reason = "After the hearing", Until = until is { } last ? Today.AddDays(last) : null, From = from is { } first ? Today.AddDays(first) : null,
    };

    [Fact]
    public async Task Forms_offer_everyone_who_works_here_except_the_person_signed_in()
    {
        await using var w = new HrTestWorld();
        var me = await User(w, null, Hr);
        var (ama, gone, own) = (await Person(w, "Ama"), await Person(w, "Kofi"), await Person(w, "Esi"));
        (gone.Status, own.UserId) = (EmployeeStatus.Inactive, me);
        await w.Db.SaveChangesAsync();
        var offered = (await Leavers(w, me).GetOptions()).Value;
        Assert.Contains(offered.People, item => item.Id == ama.Id);
        Assert.DoesNotContain(offered.People, item => item.Id == gone.Id || item.Id == own.Id);
        Assert.Equal(30, offered.NoticeDays);
        Assert.Equal(offered.People.Select(item => item.Id), (await Cases(w, me).GetPeople()).Value.Select(item => item.Id));
    }

    [Fact]
    public async Task Nobody_sees_or_opens_a_case_that_names_them()
    {
        await using var w = new HrTestWorld();
        var (hr, me) = (Guid.NewGuid(), Guid.NewGuid());
        var ama = await Person(w, "Ama");
        ama.UserId = me;
        await w.Db.SaveChangesAsync();
        Assert.Equal("StaffCase.Own", (await Cases(w, me).Create(Case(ama))).Error.Code);
        var id = (await Cases(w, hr).Create(Case(ama))).Value;
        Assert.Single((await Cases(w, hr).GetCases(1, 10, null, null, null)).Value.Data);
        Assert.Empty((await Cases(w, me).GetCases(1, 10, null, null, null)).Value.Data);
        Assert.Equal("StaffCase.NotFound", (await Cases(w, me).GetCase(id)).Error.Code);
        Assert.Equal("StaffCase.NotFound", (await Cases(w, me).Decide(id, Decision(StaffCaseOutcome.NoAction))).Error.Code);
    }

    [Fact]
    public async Task A_warning_shows_on_the_record_until_its_last_day_and_an_earlier_one_comes_back()
    {
        await using var w = new HrTestWorld();
        var ama = await Person(w, "Ama");
        var hr = Cases(w, Guid.NewGuid());
        var first = (await hr.Create(Case(ama))).Value;
        Assert.Equal("StaffCase.Outcome", (await hr.Decide(first, Decision(StaffCaseOutcome.GrievanceUpheld))).Error.Code);
        Assert.Equal("StaffCase.Until", (await hr.Decide(first, Decision(StaffCaseOutcome.WrittenWarning))).Error.Code);
        Assert.True((await hr.Decide(first, Decision(StaffCaseOutcome.WrittenWarning, 100))).IsSuccess);
        Assert.Equal(EmployeeActiveStatus.Warning, ama.ActiveStatus);
        Assert.Equal("StaffCase.Changed", (await hr.Decide(first, Decision(StaffCaseOutcome.NoAction))).Error.Code);

        var second = (await hr.Create(Case(ama))).Value;
        Assert.Equal("StaffCase.From", (await hr.Decide(second, Decision(StaffCaseOutcome.Suspension, 5))).Error.Code);
        Assert.True((await hr.Decide(second, Decision(StaffCaseOutcome.Suspension, 5, 1))).IsSuccess);
        Assert.Equal((EmployeeActiveStatus.Suspension, Today.AddDays(1), Today.AddDays(5)), (ama.ActiveStatus, ama.SuspensionStartDate, ama.SuspensionEndDate));

        async Task End(int day) { await Jobs(w).EndSuspensions(DateTime.UtcNow.AddDays(day)); await Jobs(w).EndWarnings(DateTime.UtcNow.AddDays(day)); }
        await End(5);
        Assert.Equal(EmployeeActiveStatus.Suspension, ama.ActiveStatus);
        await End(6);
        Assert.Equal((EmployeeActiveStatus.Warning, null), (ama.ActiveStatus, ama.SuspensionEndDate));
        await End(101);
        Assert.Null(ama.ActiveStatus);
    }

    [Fact]
    public async Task Someone_else_answers_the_appeal_and_withdrawing_clears_the_warning()
    {
        await using var w = new HrTestWorld();
        var ama = await Person(w, "Ama");
        var (one, two) = (Cases(w, Guid.NewGuid()), Cases(w, Guid.NewGuid()));
        var id = (await one.Create(Case(ama))).Value;
        await one.Decide(id, Decision(StaffCaseOutcome.FinalWarning, 365));
        Assert.True((await one.Appeal(id, new AppealStaffCaseRequest { Reason = "I was on approved leave" })).IsSuccess);
        var withdrawn = new DecideAppealRequest { Outcome = AppealOutcome.DecisionWithdrawn, Answer = "The leave was approved" };
        Assert.Equal("StaffCase.SameDecider", (await one.DecideAppeal(id, withdrawn)).Error.Code);
        Assert.True((await two.DecideAppeal(id, withdrawn)).IsSuccess);
        Assert.Null(ama.ActiveStatus);
        Assert.Equal("StaffCase.Closed", (await two.AddNote(id, new StaffCaseNoteRequest { Text = "Late note" })).Error.Code);
    }

    [Fact]
    public async Task A_status_set_by_hand_stays_when_a_case_ends()
    {
        await using var w = new HrTestWorld();
        var ama = await Person(w, "Ama");
        var hr = Cases(w, Guid.NewGuid());
        await hr.Decide((await hr.Create(Case(ama))).Value, Decision(StaffCaseOutcome.WrittenWarning, 3));
        ama.ActiveStatus = EmployeeActiveStatus.FinalWarning;
        await w.Db.SaveChangesAsync();
        Assert.Equal(1, await Jobs(w).EndWarnings(DateTime.UtcNow.AddDays(4)));
        Assert.Equal(EmployeeActiveStatus.FinalWarning, ama.ActiveStatus);
        Assert.Equal(0, await Jobs(w).EndWarnings(DateTime.UtcNow.AddDays(4)));
    }

    // ---------------------------------------------------------------- own leave

    [Fact]
    public async Task People_ask_for_and_take_back_only_their_own_leave()
    {
        await using var w = new HrTestWorld();
        var (me, other) = (Guid.NewGuid(), Guid.NewGuid());
        var (ama, kofi) = (await Person(w, "Ama"), await Person(w, "Kofi"));
        (ama.UserId, kofi.UserId) = (me, other);
        var annual = new LeaveType { Id = Guid.NewGuid(), Name = "Annual", IsActive = true, IsPaid = true, Designations = [] };
        var closed = new LeaveType { Id = Guid.NewGuid(), Name = "Old", Designations = [] };
        w.Db.AddRange(annual, closed);
        await w.Db.SaveChangesAsync();
        Assert.Equal(["Annual"], (await w.Leave.GetOwnLeaveTypes(me)).Value.Select(item => item.Name));

        var monday = Today.AddDays(8 - (int)Today.DayOfWeek);
        RequestOwnLeaveRequest Ask(int from, int to) => new()
        {
            LeaveTypeId = annual.Id, StartDate = monday.AddDays(from), EndDate = monday.AddDays(to), ContactPerson = "Esi", ContactPersonNumber = "0200000000",
        };
        Assert.Equal("MyLeave.NoEmployee", (await w.Leave.RequestOwnLeave(Ask(0, 4), Guid.NewGuid())).Error.Code);
        var week = (await w.Leave.RequestOwnLeave(Ask(0, 4), me)).Value;
        var day = (await w.Leave.RequestOwnLeave(Ask(7, 7), me)).Value;
        var rows = await w.Db.LeaveRequests.AsNoTracking().ToDictionaryAsync(item => item.Id);
        Assert.All(rows.Values, row => Assert.Equal((ama.Id, LeaveStatus.Pending), (row.EmployeeId, row.LeaveStatus)));
        Assert.Equal((RequestCategory.LeaveRequest, RequestCategory.AbsenceRequest), (rows[week].RequestCategory, rows[day].RequestCategory));

        w.Db.Add(new LeaveRequestApproval { Id = Guid.NewGuid(), LeaveRequestId = week, ApprovalId = Guid.NewGuid(), Status = ApprovalStatus.Pending });
        await w.Db.SaveChangesAsync();
        Assert.Equal("LeaveRequest.NotFound", (await w.Leave.CancelOwnLeave(week, other)).Error.Code);
        Assert.True((await w.Leave.CancelOwnLeave(week, me)).IsSuccess);
        Assert.Empty(await w.Db.LeaveRequestApprovals.ToListAsync());
        Assert.Equal("MyLeave.Decided", (await w.Leave.CancelOwnLeave(week, me)).Error.Code);

        // HR takes back a waiting request for anyone, whether or not they have an account.
        w.Db.Add(new LeaveRequestApproval { Id = Guid.NewGuid(), LeaveRequestId = day, ApprovalId = Guid.NewGuid(), Status = ApprovalStatus.Pending });
        await w.Db.SaveChangesAsync();
        Assert.True((await w.Leave.CancelLeaveRequest(day)).IsSuccess);
        Assert.Empty(await w.Db.LeaveRequestApprovals.ToListAsync());
        Assert.Equal(LeaveStatus.Cancelled, (await w.Db.LeaveRequests.AsNoTracking().SingleAsync(item => item.Id == day)).LeaveStatus);
        Assert.Equal("LeaveRequest.Decided", (await w.Leave.CancelLeaveRequest(day)).Error.Code);
    }

    [Fact]
    public void Nobody_decides_a_leave_request_that_is_closed()
    {
        LeaveRequest Request(LeaveStatus status) => new() { LeaveStatus = status };
        Assert.Null(LeaveDecision.Refused(Request(LeaveStatus.Pending)));
        Assert.Null(LeaveDecision.Refused(Request(LeaveStatus.Reapplied)));
        Assert.Equal("LeaveRequest.Closed", LeaveDecision.Refused(Request(LeaveStatus.Cancelled))!.Code);
    }

    private sealed class As(Guid user) : SHARED.Services.Identity.ICurrentUserService
    {
        public Guid? UserId => user;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    /// <summary>Stands in for the invitation email.</summary>
    public class Inviter : DispatchProxy
    {
        public bool Sent { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            Assert.Equal(nameof(IEmployeeRepository.OnboardEmployees), method?.Name);
            var invite = Assert.Single(((OnboardEmployeeDto)arguments![0]!).EmailList);
            return Task.FromResult<Result<List<EmployeeInvitationResult>>>(new List<EmployeeInvitationResult> { new() { Email = invite.Email, Sent = Sent, Problem = Sent ? null : "Not sent." } });
        }
    }
}
