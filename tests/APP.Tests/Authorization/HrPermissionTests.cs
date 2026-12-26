using System.Reflection;
using API.Controllers;
using APP.Utils;
using INFRASTRUCTURE.Migrations;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace APP.Tests.Authorization;

/// <summary>HR and settings writes: each task needs its own key on the server (audit phase 4).</summary>
public sealed class HrPermissionTests
{
    private static IReadOnlyList<string> Policies(Type controller, string action) =>
        controller.GetMethods().Where(method => method.Name == action)
            .Select(method => Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy!).ToList();

    [Theory]
    [InlineData(typeof(DepartmentController), "CreateDepartment", PermissionKeys.CanCreateNewDepartment)]
    [InlineData(typeof(DesignationController), "DeleteDesignation", PermissionKeys.CanDeleteDesignation)]
    [InlineData(typeof(HolidayController), "UpdateHoliday", PermissionKeys.CanEditHoliday)]
    [InlineData(typeof(LeaveTypeController), "CreateLeaveType", PermissionKeys.CanCreateLeaveType)]
    [InlineData(typeof(LeaveEntitlementController), "UpdateLeaveEntitlement", PermissionKeys.CanEditLeaveEntitlement)]
    [InlineData(typeof(LeaveRequestController), "CreateLeaveOrAbsenceRequest", PermissionKeys.CanCreateLeaveRequest)]
    [InlineData(typeof(LeaveRequestController), "SubmitLeaveRequest", PermissionKeys.CanRecallLeave)]
    [InlineData(typeof(LeaveRequestController), "CancelLeaveRequest", PermissionKeys.CanCancelLeave)]
    [InlineData(typeof(PerformanceController), "RecordSelfAssessment", PermissionKeys.CanRecordSelfAssessment)]
    [InlineData(typeof(PerformanceController), "SubmitSelfAssessment", PermissionKeys.CanSubmitSelfAssessment)]
    [InlineData(typeof(LeaveRequestController), "DeleteLeaveRequest", PermissionKeys.CanDeleteLeaveRequest)]
    [InlineData(typeof(OvertimeRequestController), "DeleteOvertimeRequest", PermissionKeys.CanDeleteOvertimeManagement)]
    [InlineData(typeof(StaffRequisitionController), "UpdateStaffRequisition", PermissionKeys.CanEditStaffRequisition)]
    [InlineData(typeof(AttendanceRecordController), "UploadAttendance", PermissionKeys.CanSubmitAttendanceReportUpload)]
    [InlineData(typeof(AttendanceRecordController), "UploadAttendanceExport", PermissionKeys.CanSubmitAttendanceReportUpload)]
    [InlineData(typeof(EmployeeController), "ChangeEmployeeType", PermissionKeys.CanUpdateEmployeeInfo)]
    [InlineData(typeof(EmployeeController), "AssignEmployee", PermissionKeys.CanUpdateEmployeeInfo)]
    [InlineData(typeof(EmployeeController), "UpdateEmployee", PermissionKeys.CanUpdateEmployeeInfo)]
    [InlineData(typeof(EmployeeController), "UpdateEmployeeEmail", PermissionKeys.CanUpdateEmployeeEmail)]
    [InlineData(typeof(EmployeeController), "UpdateEmployeeBankDetails", PermissionKeys.CanEditEmployeeBankDetails)]
    [InlineData(typeof(EmployeeController), "UpdateEmployeeIdentityNumbers", PermissionKeys.CanEditEmployeeIdentityNumbers)]
    [InlineData(typeof(AttendanceRecordController), "GetAttendanceCorrections", PermissionKeys.CanViewAttendanceCorrections)]
    [InlineData(typeof(AttendanceRecordController), "CreateAttendanceCorrection", PermissionKeys.CanCreateAttendanceCorrection)]
    [InlineData(typeof(AttendanceRecordController), "GetAttendanceCorrectionPeople", PermissionKeys.CanCreateAttendanceCorrection)]
    [InlineData(typeof(AttendanceRecordController), "WithdrawAttendanceCorrection", PermissionKeys.CanWithdrawAttendanceCorrection)]
    [InlineData(typeof(AttendanceRecordController), "GetAttendanceSettings", PermissionKeys.CanViewAttendanceSettings)]
    [InlineData(typeof(AttendanceRecordController), "UpdateAttendanceSettings", PermissionKeys.CanManageAttendanceSettings)]
    [InlineData(typeof(PayrollController), "GetMyPayslips", PermissionKeys.CanViewOwnPayslip)]
    [InlineData(typeof(PayrollController), "GetMyPayslip", PermissionKeys.CanViewOwnPayslip)]
    [InlineData(typeof(MyDetailsController), "GetMyDetails", PermissionKeys.CanViewOwnDetails)]
    [InlineData(typeof(MyDetailsController), "RequestMyDetailChange", PermissionKeys.CanRequestOwnDetailChange)]
    [InlineData(typeof(MyDetailsController), "WithdrawMyDetailChange", PermissionKeys.CanRequestOwnDetailChange)]
    [InlineData(typeof(EmployeeDetailChangeController), "GetEmployeeDetailChanges", PermissionKeys.CanViewEmployeeDetailChanges)]
    [InlineData(typeof(EmployeeDetailChangeController), "ApproveEmployeeDetailChange", PermissionKeys.CanApproveEmployeeDetailChange)]
    [InlineData(typeof(EmployeeDetailChangeController), "RejectEmployeeDetailChange", PermissionKeys.CanRejectEmployeeDetailChange)]
    [InlineData(typeof(MyLoansController), "GetMyLoans", PermissionKeys.CanViewOwnLoans)]
    [InlineData(typeof(MyLoansController), "AskForMyLoan", PermissionKeys.CanRequestOwnLoan)]
    [InlineData(typeof(MyLoansController), "WithdrawMyLoan", PermissionKeys.CanRequestOwnLoan)]
    [InlineData(typeof(StaffLoanController), "GetStaffLoans", PermissionKeys.CanViewStaffLoans)]
    [InlineData(typeof(StaffLoanController), "GetStaffLoan", PermissionKeys.CanViewStaffLoans)]
    [InlineData(typeof(StaffLoanController), "GetStaffLoanOptions", PermissionKeys.CanCreateStaffLoan)]
    [InlineData(typeof(StaffLoanController), "CreateStaffLoan", PermissionKeys.CanCreateStaffLoan)]
    [InlineData(typeof(StaffLoanController), "ApproveStaffLoan", PermissionKeys.CanApproveStaffLoan)]
    [InlineData(typeof(StaffLoanController), "RejectStaffLoan", PermissionKeys.CanRejectStaffLoan)]
    [InlineData(typeof(StaffLoanController), "CancelStaffLoan", PermissionKeys.CanCancelStaffLoan)]
    [InlineData(typeof(StaffLoanController), "PayOutStaffLoan", PermissionKeys.CanPayOutStaffLoan)]
    [InlineData(typeof(StaffLoanController), "ChangeStaffLoanPlan", PermissionKeys.CanChangeStaffLoanPlan)]
    [InlineData(typeof(StaffLoanController), "RecordStaffLoanRepayment", PermissionKeys.CanRecordStaffLoanRepayment)]
    [InlineData(typeof(StaffLoanController), "DeleteStaffLoanRepayment", PermissionKeys.CanDeleteStaffLoanRepayment)]
    [InlineData(typeof(StaffLoanController), "WriteOffStaffLoan", PermissionKeys.CanWriteOffStaffLoan)]
    [InlineData(typeof(StaffLoanController), "GetStaffLoanRules", PermissionKeys.CanViewStaffLoanRules)]
    [InlineData(typeof(StaffLoanController), "UpdateStaffLoanRules", PermissionKeys.CanManageStaffLoanRules)]
    [InlineData(typeof(MedicalCheckController), "GetMedicalChecksDue", PermissionKeys.CanViewMedicalChecks)]
    [InlineData(typeof(MedicalCheckController), "GetMedicalChecks", PermissionKeys.CanViewMedicalChecks)]
    [InlineData(typeof(MedicalCheckController), "GetMedicalCheckOptions", PermissionKeys.CanRecordMedicalCheck)]
    [InlineData(typeof(MedicalCheckController), "RecordMedicalCheck", PermissionKeys.CanRecordMedicalCheck)]
    [InlineData(typeof(MedicalCheckController), "UpdateMedicalCheck", PermissionKeys.CanEditMedicalCheck)]
    [InlineData(typeof(MedicalCheckController), "DeleteMedicalCheck", PermissionKeys.CanDeleteMedicalCheck)]
    [InlineData(typeof(MedicalCheckTypeController), "GetMedicalCheckTypes", PermissionKeys.CanViewMedicalCheckTypes)]
    [InlineData(typeof(MedicalCheckTypeController), "CreateMedicalCheckType", PermissionKeys.CanCreateMedicalCheckType)]
    [InlineData(typeof(MedicalCheckTypeController), "UpdateMedicalCheckType", PermissionKeys.CanEditMedicalCheckType)]
    [InlineData(typeof(MedicalCheckTypeController), "DeleteMedicalCheckType", PermissionKeys.CanDeleteMedicalCheckType)]
    [InlineData(typeof(EmployeeController), "UploadEmployees", PermissionKeys.CanRegisterEmployee)]
    [InlineData(typeof(EmployeeController), "DeleteEmployee", PermissionKeys.CanDeleteEmployee)]
    [InlineData(typeof(ShiftScheduleController), "AssignShiftToEmployee", PermissionKeys.CanCreateShiftSchedule)]
    [InlineData(typeof(ShiftScheduleController), "SwapShift", PermissionKeys.CanEditShiftSchedule)]
    [InlineData(typeof(ShiftScheduleController), "RosterCrews", PermissionKeys.CanCreateShiftSchedule)]
    [InlineData(typeof(ShiftScheduleController), "SubmitRoster", PermissionKeys.CanSubmitShiftRoster)]
    [InlineData(typeof(ShiftScheduleController), "WithdrawRoster", PermissionKeys.CanSubmitShiftRoster)]
    [InlineData(typeof(ShiftScheduleController), "ApproveRoster", PermissionKeys.CanApproveShiftRoster)]
    [InlineData(typeof(ShiftScheduleController), "ReturnRoster", PermissionKeys.CanApproveShiftRoster)]
    [InlineData(typeof(ShiftRosterRulesController), "GetShiftRosterRules", PermissionKeys.CanViewShiftRosterRules)]
    [InlineData(typeof(ShiftRosterRulesController), "UpdateShiftRosterRules", PermissionKeys.CanManageShiftRosterRules)]
    [InlineData(typeof(ShiftSwapController), "GetShiftSwaps", PermissionKeys.CanViewShiftSwapRequests)]
    [InlineData(typeof(ShiftSwapController), "ApproveShiftSwap", PermissionKeys.CanApproveShiftSwap)]
    [InlineData(typeof(ShiftSwapController), "RejectShiftSwap", PermissionKeys.CanApproveShiftSwap)]
    [InlineData(typeof(MyShiftsController), "GetMyShifts", PermissionKeys.CanViewOwnShifts)]
    [InlineData(typeof(MyShiftsController), "GetMySwaps", PermissionKeys.CanViewOwnShifts)]
    [InlineData(typeof(MyShiftsController), "RequestSwap", PermissionKeys.CanRequestShiftSwap)]
    [InlineData(typeof(MyShiftsController), "AcceptSwap", PermissionKeys.CanRequestShiftSwap)]
    [InlineData(typeof(MyShiftsController), "DeclineSwap", PermissionKeys.CanRequestShiftSwap)]
    [InlineData(typeof(MyShiftsController), "CancelSwap", PermissionKeys.CanRequestShiftSwap)]
    [InlineData(typeof(ShiftCrewController), "CreateShiftCrew", PermissionKeys.CanCreateShiftCrew)]
    [InlineData(typeof(ShiftCrewController), "UpdateShiftCrew", PermissionKeys.CanEditShiftCrew)]
    [InlineData(typeof(ShiftCrewController), "DeleteShiftCrew", PermissionKeys.CanDeleteShiftCrew)]
    [InlineData(typeof(ShiftCrewController), "GetShiftCrews", PermissionKeys.CanViewShiftCrews)]
    [InlineData(typeof(ShiftPatternController), "CreateShiftPattern", PermissionKeys.CanCreateShiftPattern)]
    [InlineData(typeof(ShiftPatternController), "UpdateShiftPattern", PermissionKeys.CanEditShiftPattern)]
    [InlineData(typeof(ShiftPatternController), "DeleteShiftPattern", PermissionKeys.CanDeleteShiftPattern)]
    [InlineData(typeof(ShiftPatternController), "GetShiftPatterns", PermissionKeys.CanViewShiftPatterns)]
    [InlineData(typeof(ShiftScheduleController), "UpdateAssignments", PermissionKeys.CanEditShiftSchedule)]
    [InlineData(typeof(ShiftScheduleController), "ImportShiftAssignmentsFromExcel", PermissionKeys.CanSubmitShiftScheduleReportUpload)]
    [InlineData(typeof(ConfigurationController), "UpdateConfiguration", PermissionKeys.CanEditCodeSettings)]
    [InlineData(typeof(ConfigurationController), "CreateThreshold", PermissionKeys.CanCreateThreshold)]
    [InlineData(typeof(LeaveBalanceController), "GetLeaveBalances", PermissionKeys.CanViewLeaveBalances)]
    [InlineData(typeof(LeaveBalanceController), "GetLeaveStatement", PermissionKeys.CanViewLeaveBalances)]
    [InlineData(typeof(LeaveBalanceController), "AdjustLeaveBalance", PermissionKeys.CanAdjustLeaveBalance)]
    [InlineData(typeof(LeaveBalanceController), "SetOpeningLeaveBalances", PermissionKeys.CanSetOpeningLeaveBalances)]
    [InlineData(typeof(LeaveRulesController), "GetLeaveRules", PermissionKeys.CanViewLeaveRules)]
    [InlineData(typeof(LeaveRulesController), "UpdateLeaveRules", PermissionKeys.CanManageLeaveRules)]
    [InlineData(typeof(MyLeaveController), "GetMyLeave", PermissionKeys.CanViewOwnLeave)]
    [InlineData(typeof(PayrollController), "CreateTaxSchedule", PermissionKeys.CanManagePayrollConfiguration)]
    [InlineData(typeof(PayrollController), "DeleteTaxSchedule", PermissionKeys.CanManagePayrollConfiguration)]
    [InlineData(typeof(PayrollController), "GetTaxSchedules", PermissionKeys.CanViewPayrollConfiguration)]
    [InlineData(typeof(PayrollController), "GetPayrollRules", PermissionKeys.CanViewPayrollConfiguration)]
    [InlineData(typeof(PayrollController), "UpdatePayrollRules", PermissionKeys.CanManagePayrollConfiguration)]
    [InlineData(typeof(PayrollController), "GetPayrollRunChecks", PermissionKeys.CanViewPayslip)]
    [InlineData(typeof(PayrollController), "ExportPayeReturn", PermissionKeys.CanExportPayeReturn)]
    [InlineData(typeof(PayrollController), "ExportAnnualPayeReturn", PermissionKeys.CanExportAnnualPayeReturn)]
    [InlineData(typeof(PayrollController), "ExportSsnitReturn", PermissionKeys.CanExportSsnitReturn)]
    [InlineData(typeof(PayrollController), "ExportTier2Return", PermissionKeys.CanExportTier2Return)]
    [InlineData(typeof(TrainingController), "GetSkills", PermissionKeys.CanViewSkills)]
    [InlineData(typeof(TrainingController), "CreateSkill", PermissionKeys.CanCreateSkill)]
    [InlineData(typeof(TrainingController), "UpdateSkill", PermissionKeys.CanEditSkill)]
    [InlineData(typeof(TrainingController), "DeleteSkill", PermissionKeys.CanDeleteSkill)]
    [InlineData(typeof(TrainingController), "GetTrainingRecords", PermissionKeys.CanViewTrainingRecords)]
    [InlineData(typeof(TrainingController), "GetTrainees", PermissionKeys.CanCreateTrainingRecord)]
    [InlineData(typeof(TrainingController), "CreateTrainingRecords", PermissionKeys.CanCreateTrainingRecord)]
    [InlineData(typeof(TrainingController), "WithdrawTrainingRecord", PermissionKeys.CanWithdrawTrainingRecord)]
    [InlineData(typeof(StaffingNeedController), "GetStaffingNeeds", PermissionKeys.CanViewStaffingNeeds)]
    [InlineData(typeof(StaffingNeedController), "CreateStaffingNeed", PermissionKeys.CanCreateStaffingNeed)]
    [InlineData(typeof(StaffingNeedController), "UpdateStaffingNeed", PermissionKeys.CanEditStaffingNeed)]
    [InlineData(typeof(StaffingNeedController), "DeleteStaffingNeed", PermissionKeys.CanDeleteStaffingNeed)]
    [InlineData(typeof(StepSigningController), "GetStepSigningRules", PermissionKeys.CanViewStepSigningRules)]
    [InlineData(typeof(StepSigningController), "UpdateStepSigningRules", PermissionKeys.CanManageStepSigningRules)]
    [InlineData(typeof(StepSigningController), "GetStepExceptions", PermissionKeys.CanViewStepExceptions)]
    [InlineData(typeof(StepSigningController), "ApproveStepException", PermissionKeys.CanApproveStepException)]
    [InlineData(typeof(StepSigningController), "RejectStepException", PermissionKeys.CanApproveStepException)]
    [InlineData(typeof(ShiftHandoverController), "GetShiftHandovers", PermissionKeys.CanViewShiftHandovers)]
    [InlineData(typeof(ShiftHandoverController), "GetShiftHandover", PermissionKeys.CanViewShiftHandovers)]
    [InlineData(typeof(ShiftHandoverController), "GetShiftHandoverOptions", PermissionKeys.CanWriteShiftHandover)]
    [InlineData(typeof(ShiftHandoverController), "CreateShiftHandover", PermissionKeys.CanWriteShiftHandover)]
    [InlineData(typeof(ShiftHandoverController), "UpdateShiftHandover", PermissionKeys.CanWriteShiftHandover)]
    [InlineData(typeof(ShiftHandoverController), "DeleteShiftHandover", PermissionKeys.CanWriteShiftHandover)]
    [InlineData(typeof(ShiftHandoverController), "HandOverShift", PermissionKeys.CanWriteShiftHandover)]
    [InlineData(typeof(ShiftHandoverController), "ReceiveShiftHandover", PermissionKeys.CanReceiveShiftHandover)]
    [InlineData(typeof(EmploymentContractController), "GetEmploymentContracts", PermissionKeys.CanViewEmploymentContracts)]
    [InlineData(typeof(EmploymentContractController), "GetEmploymentFile", PermissionKeys.CanViewEmploymentContracts)]
    [InlineData(typeof(EmploymentContractController), "CreateEmploymentContract", PermissionKeys.CanCreateEmploymentContract)]
    [InlineData(typeof(EmploymentContractController), "UpdateEmploymentContract", PermissionKeys.CanEditEmploymentContract)]
    [InlineData(typeof(EmploymentContractController), "ConfirmProbation", PermissionKeys.CanConfirmProbation)]
    [InlineData(typeof(EmploymentContractController), "ExtendProbation", PermissionKeys.CanConfirmProbation)]
    [InlineData(typeof(EmploymentContractController), "GetEmploymentRules", PermissionKeys.CanViewEmploymentRules)]
    [InlineData(typeof(EmploymentContractController), "UpdateEmploymentRules", PermissionKeys.CanManageEmploymentRules)]
    [InlineData(typeof(LeaverController), "GetLeavers", PermissionKeys.CanViewLeavers)]
    [InlineData(typeof(LeaverController), "GetLeaver", PermissionKeys.CanViewLeavers)]
    [InlineData(typeof(LeaverController), "StartLeaver", PermissionKeys.CanCreateLeaver)]
    [InlineData(typeof(LeaverController), "UpdateLeaver", PermissionKeys.CanEditLeaver)]
    [InlineData(typeof(LeaverController), "ClearLeaverItem", PermissionKeys.CanClearLeaverItem)]
    [InlineData(typeof(LeaverController), "CompleteLeaver", PermissionKeys.CanCompleteLeaver)]
    [InlineData(typeof(LeaverController), "CancelLeaver", PermissionKeys.CanEditLeaver)]
    [InlineData(typeof(LeaverController), "GetLeaverChecklist", PermissionKeys.CanViewLeaverChecklist)]
    [InlineData(typeof(LeaverController), "SaveLeaverChecklist", PermissionKeys.CanManageLeaverChecklist)]
    [InlineData(typeof(RecruitmentController), "GetVacancies", PermissionKeys.CanViewVacancies)]
    [InlineData(typeof(RecruitmentController), "GetVacancy", PermissionKeys.CanViewVacancies)]
    [InlineData(typeof(RecruitmentController), "GetVacancyChoices", PermissionKeys.CanCreateVacancy)]
    [InlineData(typeof(RecruitmentController), "CreateVacancy", PermissionKeys.CanCreateVacancy)]
    [InlineData(typeof(RecruitmentController), "UpdateVacancy", PermissionKeys.CanEditVacancy)]
    [InlineData(typeof(RecruitmentController), "CloseVacancy", PermissionKeys.CanEditVacancy)]
    [InlineData(typeof(RecruitmentController), "GetCandidates", PermissionKeys.CanViewCandidates)]
    [InlineData(typeof(RecruitmentController), "CreateCandidate", PermissionKeys.CanCreateCandidate)]
    [InlineData(typeof(RecruitmentController), "GetCandidate", PermissionKeys.CanViewCandidates)]
    [InlineData(typeof(RecruitmentController), "UpdateCandidate", PermissionKeys.CanEditCandidate)]
    [InlineData(typeof(RecruitmentController), "ShortlistCandidate", PermissionKeys.CanEditCandidate)]
    [InlineData(typeof(RecruitmentController), "PlanInterview", PermissionKeys.CanEditCandidate)]
    [InlineData(typeof(RecruitmentController), "AddInterviewNote", PermissionKeys.CanRecordInterview)]
    [InlineData(typeof(RecruitmentController), "CloseCandidate", PermissionKeys.CanEditCandidate)]
    [InlineData(typeof(RecruitmentController), "MakeJobOffer", PermissionKeys.CanMakeJobOffer)]
    [InlineData(typeof(RecruitmentController), "AcceptJobOffer", PermissionKeys.CanMakeJobOffer)]
    [InlineData(typeof(RecruitmentController), "HireCandidate", PermissionKeys.CanHireCandidate)]
    [InlineData(typeof(RecruitmentController), "EraseCandidate", PermissionKeys.CanDeleteCandidate)]
    [InlineData(typeof(StaffCaseController), "GetStaffCases", PermissionKeys.CanViewStaffCases)]
    [InlineData(typeof(StaffCaseController), "GetStaffCase", PermissionKeys.CanViewStaffCases)]
    [InlineData(typeof(StaffCaseController), "CreateStaffCase", PermissionKeys.CanCreateStaffCase)]
    [InlineData(typeof(StaffCaseController), "UpdateStaffCase", PermissionKeys.CanEditStaffCase)]
    [InlineData(typeof(StaffCaseController), "AddStaffCaseNote", PermissionKeys.CanEditStaffCase)]
    [InlineData(typeof(StaffCaseController), "PlanStaffCaseHearing", PermissionKeys.CanEditStaffCase)]
    [InlineData(typeof(StaffCaseController), "DecideStaffCase", PermissionKeys.CanDecideStaffCase)]
    [InlineData(typeof(StaffCaseController), "AppealStaffCase", PermissionKeys.CanEditStaffCase)]
    [InlineData(typeof(StaffCaseController), "DecideStaffCaseAppeal", PermissionKeys.CanDecideStaffCase)]
    [InlineData(typeof(StaffCaseController), "CloseStaffCase", PermissionKeys.CanEditStaffCase)]
    [InlineData(typeof(MyLeaveController), "GetMyLeaveTypes", PermissionKeys.CanRequestOwnLeave)]
    [InlineData(typeof(MyLeaveController), "RequestMyLeave", PermissionKeys.CanRequestOwnLeave)]
    [InlineData(typeof(MyLeaveController), "CancelMyLeave", PermissionKeys.CanRequestOwnLeave)]
    [InlineData(typeof(LeaverController), "GetLeaverOptions", PermissionKeys.CanCreateLeaver)]
    [InlineData(typeof(StaffCaseController), "GetStaffCasePeople", PermissionKeys.CanCreateStaffCase)]
    public void A_write_needs_its_task_key(Type controller, string action, string key) =>
        Assert.All(Policies(controller, action), policy => Assert.Equal(key, policy));

    [Fact]
    public void Entitlement_keys_come_from_leave_type_keys_and_deletes_go_to_nobody()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToHashSet();
        foreach (var key in new[] { PermissionKeys.CanCreateLeaveEntitlement, PermissionKeys.CanEditLeaveEntitlement, PermissionKeys.CanDeleteLeaveEntitlement,
                     PermissionKeys.CanDeleteLeaveRequest, PermissionKeys.CanDeleteEmployee })
            Assert.Contains(key, registered);
        Assert.Contains(GrantLeaveEntitlementKeys.Grants, grant => grant == (PermissionKeys.CanEditLeaveEntitlement, PermissionKeys.CanEditLeaveType));
        Assert.DoesNotContain(GrantLeaveEntitlementKeys.Grants, grant => grant.Key is PermissionKeys.CanDeleteEmployee or PermissionKeys.CanDeleteLeaveRequest);
    }

    [Fact]
    public void Every_roster_key_is_registered_and_reaches_an_existing_role()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToList();
        Assert.All(AddRosterApprovalAndSwaps.Grants, grant =>
        {
            Assert.Contains(grant.Existing, registered);
            Assert.Single(registered, key => key == grant.Granted);
        });
        Assert.Equal(10, AddRosterApprovalAndSwaps.Grants.Select(grant => grant.Granted).Distinct().Count());
    }

    [Fact]
    public void Every_training_handover_and_signing_key_is_registered_and_reaches_an_existing_role()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToList();
        Assert.All(AddProductionStaffingLink.Grants, grant =>
        {
            Assert.Contains(grant.Existing, registered);
            Assert.Single(registered, key => key == grant.Granted);
        });
        Assert.Equal(18, AddProductionStaffingLink.Grants.Select(grant => grant.Granted).Distinct().Count());
    }

    [Fact]
    public void Every_contract_leaver_recruitment_and_case_key_is_registered_and_reaches_an_existing_role()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToList();
        Assert.All(AddContractsLeaversRecruitmentAndCases.Grants, grant =>
        {
            Assert.Contains(grant.Existing, registered);
            Assert.Single(registered, key => key == grant.Granted);
        });
        Assert.Equal(28, AddContractsLeaversRecruitmentAndCases.Grants.Select(grant => grant.Granted).Distinct().Count());
        // Cases stay with the people who already see private details.
        Assert.All(AddContractsLeaversRecruitmentAndCases.Grants.Where(grant => grant.Granted.Contains("StaffCase")),
            grant => Assert.Equal(PermissionKeys.CanViewEmployeePrivateDetails, grant.Existing));
    }

    [Fact]
    public void The_key_to_record_a_self_assessment_is_registered_and_reaches_whoever_runs_the_cycles()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToList();
        var grant = Assert.Single(RecordSelfAssessmentForOthers.Grants);
        Assert.Equal((PermissionKeys.CanManagePerformanceCycles, PermissionKeys.CanRecordSelfAssessment), grant);
        Assert.Single(registered, key => key == grant.Granted);
    }

    [Fact]
    public void Every_payroll_return_key_is_registered_and_reaches_whoever_exports_the_register()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToList();
        Assert.All(AddPayrollRulesAndReturns.Grants, grant =>
        {
            Assert.Contains(grant.Existing, registered);
            Assert.Single(registered, key => key == grant.Granted);
        });
    }

    [Fact]
    public void Bank_and_identity_keys_reach_whoever_used_the_general_key_and_attendance_keys_reach_nobody()
    {
        var registered = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToList();
        Assert.Equal([PermissionKeys.CanViewEmployeeBankDetails, PermissionKeys.CanViewEmployeeIdentityNumbers], AddAttendanceCorrections.Views.Select(grant => grant.Granted));
        Assert.All(AddAttendanceCorrections.Views, grant => Assert.Equal(PermissionKeys.CanViewEmployeePrivateDetails, grant.Existing));
        Assert.Equal([PermissionKeys.CanEditEmployeeBankDetails, PermissionKeys.CanEditEmployeeIdentityNumbers], AddAttendanceCorrections.Edits.Select(grant => grant.Granted));
        Assert.All(AddAttendanceCorrections.Edits, grant =>
            Assert.Equal((PermissionKeys.CanUpdateEmployeeInfo, PermissionKeys.CanViewEmployeePrivateDetails), (grant.Existing, grant.AlsoHeld)));

        string[] attendance = [PermissionKeys.CanViewAttendanceCorrections, PermissionKeys.CanCreateAttendanceCorrection, PermissionKeys.CanWithdrawAttendanceCorrection,
            PermissionKeys.CanViewAttendanceSettings, PermissionKeys.CanManageAttendanceSettings];
        var granted = AddAttendanceCorrections.Views.Select(grant => grant.Granted).Concat(AddAttendanceCorrections.Edits.Select(grant => grant.Granted)).ToList();
        Assert.Empty(attendance.Intersect(granted));
        Assert.All(granted.Concat(attendance), key => Assert.Single(registered, other => other == key));
    }
}
