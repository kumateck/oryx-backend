using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Designations;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

public sealed class HrScopeTests
{
    [Fact]
    public async Task Employee_export_includes_all_departments_until_an_exact_id_is_selected()
    {
        await using var w = new HrTestWorld();
        var one = w.Person("A");
        var two = w.Person("B");
        two.DepartmentId = Guid.NewGuid();
        w.Db.Add(new DOMAIN.Entities.Departments.Department { Id = two.DepartmentId.Value, Name = "Production 2" });
        await w.Db.SaveChangesAsync();
        var repo = new EmployeeRepository(w.Db, null!, null!, HrTestWorld.Mapper, null!, null!, null!, null!);
        Assert.Equal(2, (await repo.GetEmployees(1, 10, EmployeeStatus.Active)).Value.Data.Count());
        var filtered = await repo.GetEmployees(1, 10, EmployeeStatus.Active, department: w.Department.Id.ToString());
        Assert.Equal(one.Id, filtered.Value.Data.Single().Id);
    }

    [Fact]
    public async Task Contract_filter_runs_before_paging_and_ignores_closed_contracts()
    {
        await using var w = new HrTestWorld();
        var before = w.Person("A");
        var current = w.Person("B");
        w.Db.AddRange(new EmploymentContract { EmployeeId = before.Id, StartDate = before.DateEmployed, ClosedOn = DateTime.UtcNow },
            new EmploymentContract { EmployeeId = current.Id, StartDate = current.DateEmployed });
        await w.Db.SaveChangesAsync();
        var repo = new EmploymentContractRepository(w.Db, null!);
        Assert.Equal(current.Id, (await repo.GetContracts(1, 1, "", null, false, true)).Value.Data.Single().EmployeeId);
        Assert.Equal(before.Id, (await repo.GetContracts(1, 1, "", null, false, false)).Value.Data.Single().EmployeeId);
    }

    [Fact]
    public async Task Designations_respect_the_saved_leave_floor()
    {
        await using var w = new HrTestWorld();
        w.Db.Add(new LeaveRules { MinimumDays = 18 });
        await w.Db.SaveChangesAsync();
        var result = await new DesignationRepository(w.Db, HrTestWorld.Mapper).CreateDesignation(
            new CreateDesignationRequest { Name = "Test", DepartmentIds = [w.Department.Id], MaximumLeaveDays = 17 });
        Assert.Equal("Designation.LeaveMinimum", result.Error.Code);
    }

    [Fact]
    public async Task Only_authorized_defaults_seed_initial_pay_once_and_preserve_individual_pay()
    {
        await using var w = new HrTestWorld();
        var actor = Guid.NewGuid();
        w.SignedIn = actor;
        var title = new Designation { Id = Guid.NewGuid(), Name = "Test", MaximumLeaveDays = 20 };
        w.Db.AddRange(title, new User { Id = actor, UserName = "pay" });
        var person = w.Person("A");
        person.DesignationId = title.Id;
        await w.Db.SaveChangesAsync();
        var repo = new PayrollRepository(w.Db, HrTestWorld.Mapper, null!, null!);
        var defaults = new PayDefaults(1000, DateTime.UtcNow.Date, [new() { Amount = 30 }], null);
        Assert.True((await repo.SetDesignationPay(title.Id, defaults, actor)).IsFailure);
        await SharedDensityTransferTests.Grant(w.Db, actor, PermissionKeys.CanSetDesignationPay);
        person.UserId = actor;
        await w.Db.SaveChangesAsync();
        Assert.True((await repo.SetDesignationPay(title.Id, defaults, actor)).IsFailure);
        person.UserId = null;
        await w.Db.SaveChangesAsync();
        Assert.Equal(1, (await repo.SetDesignationPay(title.Id, defaults, actor)).Value);
        Assert.True((await repo.SetDesignationPay(title.Id, defaults, actor)).IsFailure);
        var saved = (await repo.DesignationDefaults()).Single().Defaults;
        Assert.Equal(0, (await repo.SetDesignationPay(title.Id, saved with { BasicSalary = 1200 }, actor)).Value);
        w.SignedIn = Guid.NewGuid();
        var next = w.Person("B");
        next.DesignationId = title.Id;
        await PayrollRepository.InheritPay(w.Db, next, DateTime.UtcNow.Date.AddDays(3));
        await w.Db.SaveChangesAsync();
        var pay = await w.Db.EmployeeCompensations.Include(c => c.Allowances).ToListAsync();
        Assert.Equal(1000, pay.Single(row => row.EmployeeId == person.Id).BasicSalary);
        Assert.Equal(1200, pay.Single(row => row.EmployeeId == next.Id).BasicSalary);
        Assert.All(pay, row => Assert.Equal(actor, row.CreatedById));
        Assert.All(pay, row => Assert.Equal(30, row.Allowances.Single().Amount));
    }
}
