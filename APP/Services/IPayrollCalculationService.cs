using DOMAIN.Entities.Payroll;

namespace APP.Services;

public interface IPayrollCalculationService
{
    Task<Payslip> CalculatePayslip(PayrollPerson person, PayrollRun run, PayCalendar calendar, IReadOnlyCollection<OvertimeToPay> overtime = null);
}
