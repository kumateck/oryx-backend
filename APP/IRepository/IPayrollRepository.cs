using APP.Utils;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Payroll;
using SHARED;

namespace APP.IRepository;

public interface IPayrollRepository
{
    // Compensation
    Task<List<DesignationPayRow>> DesignationDefaults();
    Task<Result<int>> SetDesignationPay(Guid id, PayDefaults request, Guid actor);
    Task<Result<Guid>> CreateOrUpdateCompensation(CreateEmployeeCompensationRequest request, Guid userId);
    Task<Result<EmployeeCompensationDto>> GetCurrentCompensation(Guid employeeId);
    Task<Result<Paginateable<IEnumerable<EmployeeCompensationDto>>>> GetCompensationHistory(Guid employeeId, int page, int pageSize);

    Task<Result<Guid>> CreatePayrollDeduction(CreatePayrollDeductionRequest request, Guid userId);
    Task<Result<Paginateable<IEnumerable<PayrollDeductionDto>>>> GetPayrollDeductions(Guid? employeeId, int page, int pageSize);
    Task<Result> DeletePayrollDeduction(Guid id, Guid userId);

    Task<Result<Guid>> CreatePayrollAddition(CreatePayrollAdditionRequest request, Guid userId);
    Task<Result<Paginateable<IEnumerable<PayrollAdditionDto>>>> GetPayrollAdditions(Guid? employeeId, int page, int pageSize);
    Task<Result> DeletePayrollAddition(Guid id, Guid userId);

    Task<Result<Guid>> CreateTaxRelief(CreateEmployeeTaxReliefRequest request, Guid userId);
    Task<Result<List<EmployeeTaxReliefDto>>> GetTaxReliefs(Guid employeeId);
    Task<Result> DeleteTaxRelief(Guid id, Guid userId);

    // Configuration
    Task<Result<Guid>> CreatePayGrade(CreatePayGradeRequest request);
    Task<Result<List<PayGradeDto>>> GetPayGrades();
    Task<Result> UpdatePayGrade(Guid id, CreatePayGradeRequest request);
    Task<Result> DeletePayGrade(Guid id, Guid userId);

    Task<Result> CreateTaxSchedule(CreatePayeTaxScheduleRequest request);
    Task<Result<List<PayeTaxScheduleDto>>> GetTaxSchedules();
    Task<Result> DeleteTaxSchedule(DateTime effectiveFrom, Guid userId);

    Task<Result<PayrollRulesDto>> GetPayrollRules();
    Task<Result> UpdatePayrollRules(PayrollRulesDto request);

    Task<Result<Guid>> CreateSsnitRate(CreateSsnitRateRequest request);
    Task<Result<List<SsnitRateDto>>> GetSsnitRates();
    Task<Result> DeleteSsnitRate(Guid id, Guid userId);

    Task<Result<Guid>> CreateOvertimeRate(CreateOvertimeRateRequest request);
    Task<Result<List<OvertimeRateDto>>> GetOvertimeRates();
    Task<Result> DeleteOvertimeRate(Guid id, Guid userId);

    // Runs
    Task<Result<Guid>> CreatePayrollRun(CreatePayrollRunRequest request, Guid userId);
    Task<Result<Paginateable<IEnumerable<PayrollRunDto>>>> GetPayrollRuns(int page, int pageSize, PayrollRunStatus? status);
    Task<Result<PayrollRunDto>> GetPayrollRun(Guid id);
    Task<Result> SubmitPayrollRunForApproval(Guid id, Guid userId);
    Task<Result<List<PayrollPayChangeDto>>> GetPayrollRunPayChanges(Guid id);
    Task<Result<List<PayrollCheckDto>>> GetPayrollRunChecks(Guid id);
    Task<Result> MarkPayrollRunProcessed(Guid id);
    Task<Result> CancelPayrollRun(Guid id, Guid userId);

    // Payslips
    Task<Result<Paginateable<IEnumerable<PayslipDto>>>> GetPayslipsForRun(Guid payrollRunId, int page, int pageSize);
    Task<Result<PayslipDto>> GetPayslip(Guid id);
    Task<Result<Paginateable<IEnumerable<PayslipDto>>>> GetEmployeePayslips(Guid employeeId, Guid actorId, int page, int pageSize);
    Task<Result<Paginateable<IEnumerable<PayslipDto>>>> GetOwnPayslips(Guid actorId, int page, int pageSize);
    Task<Result<PayslipDto>> GetOwnPayslip(Guid id, Guid actorId);

    // Reports / Exports
    Task<Result<FileExportResult>> ExportBankAdvice(Guid payrollRunId, FileFormat format);
    Task<Result<FileExportResult>> ExportPayrollRegister(Guid payrollRunId, FileFormat format);
    Task<Result<FileExportResult>> ExportPayeReturn(Guid payrollRunId, FileFormat format);
    Task<Result<FileExportResult>> ExportAnnualPayeReturn(int year, FileFormat format);
    Task<Result<FileExportResult>> ExportSsnitReturn(Guid payrollRunId, FileFormat format);
    Task<Result<FileExportResult>> ExportTier2Return(Guid payrollRunId, FileFormat format);
}
