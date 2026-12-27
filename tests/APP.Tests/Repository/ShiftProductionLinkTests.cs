using APP.Repository;
using SHARED;
using APP.Services.Background;
using APP.Services.Hr;
using APP.Services.NotificationService;
using APP.Services.Production;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ShiftHandovers;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.StaffingNeeds;
using DOMAIN.Entities.StaffTraining;
using DOMAIN.Entities.StepSigning;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Training, staffing needs, the check on who signs batch steps, and shift handover.</summary>
public sealed partial class ShiftRosterTests
{
    private static readonly DateTime LongAgo = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    private static TrainingRepository Training(World w) => new(w.Db, w.Actor);
    private static StaffingNeedRepository Needs(World w) => new(w.Db);
    private static StepSigningRepository Signing(World w) => new(w.Db, HrTestWorld.Stub<IBackgroundWorkerService>(), w.Actor);
    private static ShiftHandoverRepository Handovers(World w) => new(w.Db, HrTestWorld.Stub<IBackgroundWorkerService>(), w.Actor);

    private static async Task<Guid> SkillFor(World w, string name, bool supervisory = false, int? months = null, params Guid[] operations)
    {
        var made = await Training(w).CreateSkill(new SaveSkillRequest { Name = name, IsSupervisory = supervisory, ValidMonths = months, OperationIds = [.. operations] });
        Assert.True(made.IsSuccess);
        return made.Value;
    }

    private static async Task Train(World w, Guid skill, DateTime on, DateTime? until, params Employee[] people)
    {
        var saved = await Training(w).CreateRecords(new CreateTrainingRecordsRequest { SkillId = skill, CompletedOn = on, ExpiresOn = until, EmployeeIds = people.Select(item => item.Id).ToList() });
        Assert.True(saved.IsSuccess);
    }

    private static SaveStaffingNeedRequest Need(World w, int people, int supervisors = 0, Guid? shift = null, params SaveStaffingNeedSkillRequest[] skills) => new()
    {
        DepartmentId = w.Department.Id, ShiftCategoryId = w.Category.Id, ShiftTypeId = shift, MinimumPeople = people, MinimumSupervisors = supervisors, Skills = [.. skills],
    };

    private static Task<DOMAIN.Entities.ShiftSchedules.ShiftSchedule> ScheduleOf(World w, Guid id) => w.Db.ShiftSchedules.SingleAsync(item => item.Id == id);

    private static async Task<ProductionActivityStep> Step(World w)
    {
        var operation = new Operation { Id = Guid.NewGuid(), Name = "Blistering", Order = 1 };
        var product = new Product { Id = Guid.NewGuid(), Name = "Tablet", Code = "T1", DepartmentId = w.Department.Id };
        var schedule = new ProductionSchedule { Id = Guid.NewGuid(), Code = "PS1", DepartmentId = w.Department.Id };
        var batch = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductionScheduleId = schedule.Id, ProductId = product.Id, BatchNumber = "B001" };
        var activity = new ProductionActivity { Id = Guid.NewGuid(), Code = "A1", ProductionScheduleProductId = batch.Id, Status = ProductionStatus.InProgress };
        var step = new ProductionActivityStep { Id = Guid.NewGuid(), ProductionActivityId = activity.Id, OperationId = operation.Id, Order = 3, Status = ProductionStatus.New };
        w.Db.AddRange(operation, product, schedule, batch, activity, step);
        await w.Db.SaveChangesAsync();
        return step;
    }

    private static async Task Check(World w, StepSigningMode mode, DateTime? stopFrom = null, bool shift = true, bool training = true) =>
        Assert.True((await Signing(w).UpdateRules(new StepSigningRulesDto { Mode = mode, StopFrom = stopFrom, CheckShift = shift, CheckTraining = training, GraceMinutes = 30 })).IsSuccess);

    private static async Task<string?> Sign(World w, ProductionActivityStep step, Guid user, DateTime now, string? reason = null)
    {
        var refused = await StepSigningCheck.Check(w.Db, step, StepSigningAction.Start, user, reason, now);
        if (refused is null) await w.Db.SaveChangesAsync(); else w.Db.ChangeTracker.Clear();
        return refused?.Code;
    }

    [Fact]
    public async Task A_roster_shows_each_shortage_with_its_days()
    {
        await using var w = await World.Create();
        var lead = await SkillFor(w, "Shift supervisor", supervisory: true);
        var blister = await SkillFor(w, "Blister line");
        await Train(w, lead, LongAgo, null, w.Ama);
        // Kofi's training runs out on the Tuesday, so the line is short from Wednesday.
        await Train(w, blister, LongAgo, w.Monday.AddDays(1), w.Kofi);
        Assert.True((await Needs(w).CreateNeed(Need(w, 3, 1, null, new SaveStaffingNeedSkillRequest { SkillId = blister, MinimumPeople = 1 }))).IsSuccess);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(schedule, w.Morning, w.Ama, w.Kofi);

        var gaps = (await w.Repo.GetRoster(schedule)).Value.Gaps;
        Assert.Equal(["0 of 1 trained in Blister line.", "2 of 3 people."], gaps.Select(item => item.Reason).Order());
        Assert.Equal(5, gaps.Single(item => item.Reason == "2 of 3 people.").Days.Count);
        Assert.Equal(w.Monday.AddDays(2), gaps.Single(item => item.Reason.Contains("Blister")).Days[0]);
        Assert.All(gaps, item => Assert.Equal(("Packing", "Morning"), (item.LineName, item.ShiftName)));
    }

    [Fact]
    public async Task A_need_for_one_shift_replaces_the_need_for_every_shift()
    {
        await using var w = await World.Create();
        Assert.True((await Needs(w).CreateNeed(Need(w, 3))).IsSuccess);
        Assert.True((await Needs(w).CreateNeed(Need(w, 1, shift: w.Morning.Id))).IsSuccess);
        Assert.Equal("StaffingNeed.Exists", (await Needs(w).CreateNeed(Need(w, 2))).Error.Code);
        Assert.Equal("StaffingNeed.Supervisors", (await Needs(w).CreateNeed(Need(w, 1, 2, w.Night.Id))).Error.Code);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning, w.Night);
        await w.Assign(schedule, w.Morning, w.Ama);

        var gap = Assert.Single((await w.Repo.GetRoster(schedule)).Value.Gaps);
        Assert.Equal(("Night", "Nobody is on it. It needs 3."), (gap.ShiftName, gap.Reason));
    }

    [Fact]
    public async Task A_short_roster_is_refused_only_when_the_rules_say_so()
    {
        await using var w = await World.Create();
        Assert.True((await Needs(w).CreateNeed(Need(w, 2))).IsSuccess);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(schedule, w.Morning, w.Ama);
        var rules = new ShiftRosterRulesRepository(w.Db);
        await rules.UpdateRules(new ShiftRosterRulesDto { ApprovalRequired = false, NoticeDays = 14, StopShortRosters = true });
        Assert.Equal("ShiftRoster.Short", (await w.Repo.SubmitRoster(schedule, NoComment)).Error.Code);

        await rules.UpdateRules(new ShiftRosterRulesDto { ApprovalRequired = false, NoticeDays = 14 });
        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);
        Assert.Equal(RosterStatus.Published, (await ScheduleOf(w, schedule)).RosterStatus);
    }

    [Fact]
    public async Task Training_runs_out_is_replaced_and_is_withdrawn_but_never_removed()
    {
        await using var w = await World.Create();
        var skill = await SkillFor(w, "Dispensing", months: 12);
        var today = HrTestWorld.Today;
        await Train(w, skill, today.AddMonths(-13), null, w.Ama);
        await Train(w, skill, today.AddMonths(-12).AddDays(10), null, w.Kofi);
        async Task<Dictionary<string, TrainingState>> States() => (await Training(w).GetRecords(1, 50, null, skill, null, null)).Value.Data
            .ToDictionary(item => $"{item.StaffNumber} {item.CompletedOn:yyyy-MM-dd}", item => item.State);
        var states = await States();
        Assert.Equal([TrainingState.Expired, TrainingState.EndingSoon], [states.Single(item => item.Key.StartsWith("Ama")).Value, states.Single(item => item.Key.StartsWith("Kofi")).Value]);

        await Train(w, skill, today, null, w.Ama);
        Assert.Equal(1, (await States()).Count(item => item.Value == TrainingState.Replaced));
        Assert.Equal("TrainingRecord.Exists", (await Training(w).CreateRecords(new CreateTrainingRecordsRequest { SkillId = skill, CompletedOn = today, EmployeeIds = [w.Ama.Id, w.Kofi.Id] })).Error.Code);
        Assert.Equal("TrainingRecord.CompletedOn", (await Training(w).CreateRecords(new CreateTrainingRecordsRequest { SkillId = skill, CompletedOn = today.AddDays(1), EmployeeIds = [w.Ama.Id] })).Error.Code);

        var latest = await w.Db.TrainingRecords.SingleAsync(item => item.EmployeeId == w.Ama.Id && item.CompletedOn == today);
        Assert.Equal("TrainingRecord.Reason", (await Training(w).WithdrawRecord(latest.Id, new WithdrawTrainingRecordRequest())).Error.Code);
        Assert.True((await Training(w).WithdrawRecord(latest.Id, new WithdrawTrainingRecordRequest { Reason = "Wrong person" })).IsSuccess);
        Assert.Equal(3, await w.Db.TrainingRecords.CountAsync());
        Assert.Contains(TrainingState.Expired, (await States()).Values);
        Assert.Equal("Skill.HasRecords", (await Training(w).DeleteSkill(skill, w.Planner)).Error.Code);
    }

    [Fact]
    public async Task Ending_training_is_reminded_once()
    {
        await using var w = await World.Create();
        await w.User(null, PermissionKeys.CanCreateTrainingRecord);
        var skill = await SkillFor(w, "Dispensing");
        await Train(w, skill, LongAgo, HrTestWorld.Today.AddDays(10), w.Ama);
        await Train(w, skill, LongAgo, HrTestWorld.Today.AddDays(90), w.Kofi);
        var jobs = new HrDailyJobs(w.Db, new AlertRequestStager(w.Db));
        Assert.Equal(1, await jobs.RemindEndingTraining(DateTime.UtcNow));
        Assert.Equal(0, await jobs.RemindEndingTraining(DateTime.UtcNow.AddDays(1)));
        Assert.Contains("Dispensing", (await w.Db.Set<AlertDispatchRequest>().SingleAsync()).Message);
    }

    /// <summary>Puts people who hold the key in this production department, another one, and a non-production one.</summary>
    private static async Task<(Guid Own, Guid Elsewhere, Guid Office)> Three(World w, params string[] keys)
    {
        var office = new Department { Id = Guid.NewGuid(), Name = "Quality", Type = DepartmentType.NonProduction };
        w.Department.Type = w.Other.Type = DepartmentType.Production;
        w.Db.Add(office);
        await w.Db.SaveChangesAsync();
        return (await w.User(w.Department.Id, keys), await w.User(w.Other.Id, keys), await w.User(office.Id, keys));
    }

    [Fact]
    public async Task Ending_training_is_not_told_to_another_production_department()
    {
        await using var w = await World.Create();
        var (own, elsewhere, office) = await Three(w, PermissionKeys.CanCreateTrainingRecord);
        await Train(w, await SkillFor(w, "Dispensing"), LongAgo, HrTestWorld.Today.AddDays(10), w.Ama);
        Assert.Equal(1, await new HrDailyJobs(w.Db, new AlertRequestStager(w.Db)).RemindEndingTraining(DateTime.UtcNow));
        var told = (await w.Db.Set<AlertDispatchRequest>().SingleAsync()).AssignedUserIds;
        Assert.Equal(new[] { own, office }.Order(), told.Order());
        Assert.DoesNotContain(elsewhere, told);
    }

    [Fact]
    public async Task A_step_exception_is_told_to_its_own_department_and_every_non_production_approver()
    {
        await using var w = await World.Create();
        var (own, _, office) = await Three(w, PermissionKeys.CanApproveStepException);
        // Without a workflow the system grants the exception and nobody has to be told.
        await TestWorkflow.Set(w.Db, nameof(StepException), own);
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        await Check(w, StepSigningMode.Stop);
        w.Actor.UserId = ama;
        Assert.True((await new StepSigningRepository(w.Db, w.Background, w.Actor)
            .RequestException(new RequestStepExceptionRequest { ProductionActivityStepId = step.Id, Reason = "Called in" })).IsSuccess);
        Assert.Equal(new[] { own, office }.Order(), w.Sent[^1].To.Order());
    }

    [Fact]
    public async Task Planners_for_every_department_are_not_told_about_another_production_department()
    {
        await using var w = await World.Create();
        var (own, _, office) = await Three(w, PermissionKeys.CanPlanAllDepartmentShifts, PermissionKeys.CanApproveShiftRoster);
        async Task<List<Guid>> Told() => (await ShiftPlanner.Holders(w.Db, PermissionKeys.CanApproveShiftRoster, w.Department.Id)).Select(user => user.Id).ToList();
        Assert.Equal([own], await Told());
        (await w.Db.Users.SingleAsync(user => user.Id == own)).IsDisabled = true;
        await w.Db.SaveChangesAsync();
        Assert.Equal([office], await Told());
    }

    [Fact]
    public async Task Nothing_is_checked_until_the_rules_are_saved()
    {
        await using var w = await World.Create();
        var step = await Step(w);
        await SkillFor(w, "Blister line", operations: step.OperationId);
        Assert.Null(await Sign(w, step, Guid.NewGuid(), DateTime.UtcNow));
        Assert.Equal("StepSigning.Checks", (await Signing(w).UpdateRules(new StepSigningRulesDto { Mode = StepSigningMode.Warn })).Error.Code);
    }

    [Fact]
    public async Task Someone_on_shift_and_trained_signs_without_being_asked()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        var skill = await SkillFor(w, "Blister line", operations: step.OperationId);
        await Train(w, skill, LongAgo, null, w.Ama);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Night);
        await w.Assign(schedule, w.Night, w.Ama);
        await Check(w, StepSigningMode.Stop);

        // A draft roster is not a shift yet.
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday.AddHours(23)));
        await SetRules(w, approval: false);
        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);

        // The night shift runs from 22:00 to 06:00 the next day, with half an hour either side.
        foreach (var hour in new[] { 21.5, 23, 29, 30.5 }) Assert.Null(await Sign(w, step, ama, w.Monday.AddHours(hour)));
        foreach (var hour in new[] { 21.4, 30.6 }) Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday.AddHours(hour)));
        Assert.Empty(w.Db.StepExceptions);
    }

    [Fact]
    public async Task A_safety_certificate_counts_for_a_step_like_any_training_whoever_records_it()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama); var step = await Step(w); var officer = await w.User(null, PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanRecordSafetyCertificate, PermissionKeys.CanWithdrawSafetyCertificate);
        await Check(w, StepSigningMode.Stop, shift: false);
        var skill = await SkillFor(w, "Working with solvents", operations: step.OperationId);
        Assert.True((await Training(w).UpdateSkill(skill, new SaveSkillRequest { Name = "Working with solvents", IsSafetyCertificate = true, OperationIds = [step.OperationId] })).IsSuccess);
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday));
        var made = await new APP.Services.Ehs.EhsCertificates(w.Db).Record(new CreateTrainingRecordsRequest { SkillId = skill, CompletedOn = LongAgo, ExpiresOn = w.Monday, EmployeeIds = [w.Ama.Id] }, officer);
        Assert.True(made.IsSuccess);
        Assert.Null(await Sign(w, step, ama, w.Monday));
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday.AddDays(1)));
        Assert.True((await new APP.Services.Ehs.EhsCertificates(w.Db).Withdraw(made.Value.Single(), new WithdrawTrainingRecordRequest { Reason = "Wrong" }, officer)).IsSuccess);
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday));
    }

    [Fact]
    public async Task Approved_overtime_counts_as_being_on_shift()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        await Check(w, StepSigningMode.Stop, training: false);
        var overtime = new OvertimeRequest
        {
            Id = Guid.NewGuid(), Code = "OT1", DepartmentId = w.Department.Id, OvertimeDate = w.Monday, StartTime = "14:00", EndTime = "18:00",
            Employees = [await w.Db.Employees.SingleAsync(item => item.Id == w.Ama.Id)], Status = OvertimeStatus.Pending,
        };
        w.Db.Add(overtime);
        await w.Db.SaveChangesAsync();
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday.AddHours(16)));
        (await w.Db.OvertimeRequests.SingleAsync()).Status = OvertimeStatus.Approved;
        await w.Db.SaveChangesAsync();
        Assert.Null(await Sign(w, step, ama, w.Monday.AddHours(16)));
    }

    [Fact]
    public async Task A_warning_asks_for_a_reason_and_keeps_it_with_the_batch_until_the_trial_ends()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        await SkillFor(w, "Blister line", operations: step.OperationId);
        await Check(w, StepSigningMode.Warn, stopFrom: w.Monday);
        var before = w.Monday.AddDays(-1).AddHours(9);

        Assert.Equal("ProductionStep.ReasonNeeded", await Sign(w, step, ama, before));
        Assert.Equal("ProductionStep.Reason", await Sign(w, step, ama, before, new string('x', 501)));
        Assert.Null(await Sign(w, step, ama, before, "Covering for Kofi"));
        var kept = await w.Db.StepExceptions.SingleAsync();
        Assert.Equal((StepExceptionStatus.Recorded, true, true, "Covering for Kofi"), (kept.Status, kept.OffShift, kept.Untrained, kept.Reason));
        Assert.Contains("Covering for Kofi", (await w.Db.ProductionActivityLogs.IgnoreAutoIncludes().SingleAsync()).Message);

        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, w.Monday.AddHours(9), "Covering for Kofi"));
    }

    [Fact]
    public async Task An_exception_is_decided_by_someone_else_and_used_once()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        await Check(w, StepSigningMode.Stop);
        await TestWorkflow.Set(w.Db, nameof(StepException), w.Planner);
        var request = new RequestStepExceptionRequest { ProductionActivityStepId = step.Id, Action = StepSigningAction.Start, Reason = "Called in" };

        w.Actor.UserId = ama;
        var id = (await Signing(w).RequestException(request)).Value;
        Assert.Equal("ProductionStep.ExceptionWaiting", (await Signing(w).RequestException(request)).Error.Code);
        Assert.Equal("ProductionStep.ExceptionWaiting", await Sign(w, step, ama, DateTime.UtcNow));
        Assert.Equal("StepException.Own", (await Signing(w).ApproveException(id, null)).Error.Code);

        w.Actor.UserId = w.Planner;
        Assert.Equal("ProductionStep.Reason", (await Signing(w).RejectException(id, " ")).Error.Code);
        Assert.True((await Signing(w).ApproveException(id, null)).IsSuccess);
        Assert.Equal("StepException.Decided", (await Signing(w).RejectException(id, "No")).Error.Code);

        // It does not carry over to another person, or past a day.
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, await w.Login(w.Kofi), DateTime.UtcNow));
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, DateTime.UtcNow.AddHours(25)));
        Assert.Null(await Sign(w, step, ama, DateTime.UtcNow));
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, DateTime.UtcNow));
        Assert.Equal(StepExceptionStatus.Used, (await w.Db.StepExceptions.SingleAsync()).Status);
    }

    [Fact]
    public async Task Whoever_asked_for_an_exception_decides_it_when_the_workflow_names_them()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        await Check(w, StepSigningMode.Stop);
        await TestWorkflow.Set(w.Db, nameof(StepException), ama);
        await SharedDensityTransferTests.Grant(w.Db, ama, PermissionKeys.CanApproveStepException);
        w.Actor.UserId = ama;
        var id = (await Signing(w).RequestException(new() { ProductionActivityStepId = step.Id, Action = StepSigningAction.Start, Reason = "Called in" })).Value;
        Assert.False(Assert.Single((await Signing(w).GetExceptions(1, 10, null)).Value.Data).IsOwn);
        var approved = await Signing(w).ApproveException(id, null);
        Assert.True(approved.IsSuccess, approved.IsSuccess ? "" : approved.Error.ToString());
    }

    [Fact]
    public async Task An_exception_for_the_shift_does_not_excuse_missing_training()
    {
        await using var w = await World.Create();
        var ama = await w.Login(w.Ama);
        var step = await Step(w);
        await Check(w, StepSigningMode.Stop);
        await TestWorkflow.Set(w.Db, nameof(StepException), w.Planner);
        w.Actor.UserId = ama;
        var id = (await Signing(w).RequestException(new RequestStepExceptionRequest { ProductionActivityStepId = step.Id, Reason = "Called in" })).Value;
        w.Actor.UserId = w.Planner;
        Assert.True((await Signing(w).ApproveException(id, null)).IsSuccess);
        await SkillFor(w, "Blister line", operations: step.OperationId);
        Assert.Equal("ProductionStep.ExceptionNeeded", await Sign(w, step, ama, DateTime.UtcNow));
    }

    [Fact]
    public async Task One_shift_hands_over_and_someone_else_receives_it()
    {
        await using var w = await World.Create();
        var step = await Step(w);
        var leaving = await w.User(w.Department.Id, PermissionKeys.CanWriteShiftHandover);
        var coming = await w.User(w.Department.Id, PermissionKeys.CanReceiveShiftHandover);
        SaveShiftHandoverRequest Note() => new()
        {
            DepartmentId = w.Department.Id, ShiftCategoryId = w.Category.Id, Date = HrTestWorld.Today, OutgoingShiftTypeId = w.Morning.Id, IncomingShiftTypeId = w.Night.Id,
            Batches = [new SaveHandoverBatchRequest { ProductionActivityId = step.ProductionActivityId, Note = "Half done" }],
        };

        w.Actor.UserId = leaving;
        var options = (await Handovers(w).GetOptions()).Value;
        Assert.Equal("Blistering", Assert.Single(Assert.Single(options.Departments).OpenBatches).StepName);
        var id = (await Handovers(w).CreateHandover(Note())).Value;
        Assert.Equal("ShiftHandover.Exists", (await Handovers(w).CreateHandover(Note())).Error.Code);
        Assert.Equal("ShiftHandover.WorkDone", (await Handovers(w).HandOver(id)).Error.Code);
        var written = Note();
        written.WorkDone = "Two batches packed";
        Assert.True((await Handovers(w).UpdateHandover(id, written)).IsSuccess);
        Assert.True((await Handovers(w).HandOver(id)).IsSuccess);
        Assert.Equal("ShiftHandover.Signed", (await Handovers(w).UpdateHandover(id, written)).Error.Code);
        Assert.Equal("ShiftHandover.Signed", (await Handovers(w).DeleteHandover(id, leaving)).Error.Code);
        Assert.Equal("ShiftHandover.Own", (await Handovers(w).Receive(id, new ReceiveShiftHandoverRequest())).Error.Code);

        // Another department neither sees it nor receives it.
        w.Actor.UserId = await w.User(w.Other.Id, PermissionKeys.CanReceiveShiftHandover);
        Assert.Equal("ShiftHandover.NotFound", (await Handovers(w).GetHandover(id)).Error.Code);
        Assert.Equal("ShiftHandover.NotFound", (await Handovers(w).Receive(id, new ReceiveShiftHandoverRequest())).Error.Code);
        Assert.Empty((await Handovers(w).GetHandovers(1, 10, null)).Value.Data);

        w.Actor.UserId = coming;
        Assert.True((await Handovers(w).Receive(id, new ReceiveShiftHandoverRequest { Comment = "Checked the line" })).IsSuccess);
        Assert.Equal("ShiftHandover.Received", (await Handovers(w).Receive(id, new ReceiveShiftHandoverRequest())).Error.Code);
        var read = (await Handovers(w).GetHandover(id)).Value;
        Assert.Equal((ShiftHandoverStatus.Received, "Checked the line", "Half done"), (read.Status, read.ReceivedComment, Assert.Single(read.Batches).Note));
    }
}
