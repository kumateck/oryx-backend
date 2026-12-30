using System.Text.Json;
using APP.Services;
using APP.Services.Authorization;
using APP.Services.Transactions;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class PayrollRepository
{
    public async Task<List<DesignationPayRow>> DesignationDefaults()
    {
        var saved = await context.DesignationPayDefaults.AsNoTracking().ToDictionaryAsync(row => row.DesignationId);
        var titles = await context.Designations.AsNoTracking().OrderBy(row => row.Name).Select(row => new { row.Id, row.Name }).ToListAsync();
        return titles.Select(title => new DesignationPayRow(title.Id, title.Name,
            saved.TryGetValue(title.Id, out var row) ? ReadDefaults(row) : null)).ToList();
    }

    private static PayDefaults ReadDefaults(DesignationPay row) => JsonSerializer.Deserialize<PayDefaults>(row.DefaultsJson);

    public Task<Result<int>> SetDesignationPay(Guid id, PayDefaults request, Guid actor) =>
        ReferenceMaintenanceTransaction.Run<int>(context, async () =>
        {
            if (request.BasicSalary < 0 || request.EffectiveFrom == default || request.Allowances is null or { Count: > 100 } ||
                request.Allowances.Any(line => line == null || !Enum.IsDefined(line.Type) || line.Amount < 0 || line.Description?.Length > 200))
                return Error.Validation("Pay.Invalid", "Check the effective date, salary and allowances.");
            if (!await context.Designations.AnyAsync(title => title.Id == id))
                return Error.NotFound("Pay.Designation", "Designation not found.");
            var row = await context.DesignationPayDefaults.FindAsync(id);
            if (row?.Revision != request.Revision)
                return Error.Conflict("Pay.Changed", "These defaults have changed. Reload before saving.");
            var people = await context.Employees.IgnoreAutoIncludes().AsNoTracking()
                .Where(person => person.Status == EmployeeStatus.Active && person.DesignationId == id &&
                    !context.EmployeeCompensations.Any(pay => pay.EmployeeId == person.Id))
                .ToListAsync();
            if (people.Any(person => person.UserId == actor))
                return Error.Forbidden("Pay.Own", "These defaults would set your own pay. Ask another person to apply them.");
            if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanSetDesignationPay))
                return Error.Forbidden("Pay.Denied", "You cannot set designation pay.");
            if (row == null)
            {
                row = new DesignationPay { DesignationId = id };
                context.DesignationPayDefaults.Add(row);
            }
            row.SetBy = actor;
            row.Revision = Guid.NewGuid();
            var defaults = request with { Revision = row.Revision, EffectiveFrom = PayrollPeriod.Day(request.EffectiveFrom) };
            row.DefaultsJson = JsonSerializer.Serialize(defaults);
            foreach (var person in people) AddPay(context, person, defaults, person.DateEmployed);
            await context.SaveChangesAsync();
            return people.Count;
        });

    // Materialize an initial salary so individual edits, payroll and history use the same effective-dated record.
    internal static async Task InheritPay(ApplicationDbContext db, Employee person, DateTime start)
    {
        if (person.DesignationId is not Guid id) return;
        var row = await db.DesignationPayDefaults.AsNoTracking().SingleOrDefaultAsync(item => item.DesignationId == id);
        if (row == null || person.UserId == row.SetBy || (person.UserId != null && person.UserId == db.CurrentActorId) ||
            await db.EmployeeCompensations.AnyAsync(pay => pay.EmployeeId == person.Id)) return;
        if (!(await CurrentPermissionSet.Load(db, row.SetBy)).Contains(PermissionKeys.CanSetDesignationPay)) return;
        AddPay(db, person, ReadDefaults(row), start > person.DateEmployed ? start : person.DateEmployed, row.SetBy);
    }

    private static void AddPay(ApplicationDbContext db, Employee person, PayDefaults defaults, DateTime start, Guid? setter = null)
    {
        db.EmployeeCompensations.Add(new EmployeeCompensation
        {
            DefaultsSetBy = setter, EmployeeId = person.Id, BasicSalary = defaults.BasicSalary,
            EffectiveFrom = start > defaults.EffectiveFrom ? PayrollPeriod.Day(start) : defaults.EffectiveFrom,
            Allowances = defaults.Allowances.Select(line => new CompensationAllowance
            {
                Amount = line.Amount, Type = line.Type, Description = line.Description, IsTaxable = line.IsTaxable
            }).ToList()
        });
    }
}
