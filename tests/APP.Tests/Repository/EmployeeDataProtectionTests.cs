using System.Reflection;
using System.Security.Claims;
using API.Authorization;
using API.Controllers;
using APP.Mapper;
using APP.Repository;
using APP.Services.Employees;
using APP.Services.ErrorLogging;
using APP.Utils;
using APP.Services.Token;
using AutoMapper;
using DOMAIN.Entities.Auth;
using DOMAIN.Entities.Children;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Persons;
using DOMAIN.Entities.Reports.HumanResource;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.Migrations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Pay and personal details reach only the person concerned and the people given that permission.</summary>
public sealed class EmployeeDataProtectionTests
{
    private static readonly IMapper Mapper = new MapperConfiguration(c =>
    {
        c.ConstructServicesUsing(type => Activator.CreateInstance(type, type.GetConstructors().Single().GetParameters()
            .Select(parameter => parameter.ParameterType == typeof(IHttpContextAccessor) ? new HttpContextAccessor() : null).ToArray<object?>()));
        c.AddProfile<OryxMapper>();
    }).CreateMapper();

    [Fact]
    public async Task Own_payslips_open_and_anyone_elses_are_refused()
    {
        await using var db = Database();
        var (mine, me) = await Person(db);
        var (other, _) = await Person(db);
        var run = new PayrollRun { Id = Guid.NewGuid(), Status = PayrollRunStatus.Processed };
        db.AddRange(run, new Payslip { Id = Guid.NewGuid(), EmployeeId = mine.Id, PayrollRunId = run.Id },
            new Payslip { Id = Guid.NewGuid(), EmployeeId = other.Id, PayrollRunId = run.Id });
        await db.SaveChangesAsync();
        var payroll = new PayrollRepository(db, Mapper, null!, null!);

        var own = await payroll.GetEmployeePayslips(mine.Id, me.Id, 1, 10);
        Assert.True(own.IsSuccess);
        Assert.Single(own.Value.Data);

        Assert.Equal("Payslip.NotOwn", (await payroll.GetEmployeePayslips(other.Id, me.Id, 1, 10)).Error.Code);
        // An account with no employee record owns no payslip, even for an employee without an account.
        other.UserId = null;
        await db.SaveChangesAsync();
        Assert.Equal("Payslip.NotOwn", (await payroll.GetEmployeePayslips(other.Id, Guid.NewGuid(), 1, 10)).Error.Code);
    }

    [Fact]
    public async Task Private_details_need_their_permission_or_the_persons_own_account()
    {
        await using var db = Database();
        var (employee, owner) = await Person(db);
        var viewer = await Actor(db, PermissionKeys.CanViewEmployeeDetails);
        var hr = await Actor(db, PermissionKeys.CanViewEmployeeDetails, PermissionKeys.CanViewEmployeePrivateDetails,
            PermissionKeys.CanViewEmployeeBankDetails, PermissionKeys.CanViewEmployeeIdentityNumbers);
        var employees = Employees(db);

        var hidden = (await employees.GetEmployee(employee.Id, viewer)).Value;
        Assert.Equal("Ama", hidden.FirstName);
        AssertHidden(hidden);
        AssertShown((await employees.GetEmployee(employee.Id, hr)).Value);
        AssertShown((await employees.GetEmployee(employee.Id, owner.Id)).Value);
    }

    [Fact]
    public async Task Only_deducting_leave_counts_toward_the_designation_limit()
    {
        await using var db = Database();
        var role = new DOMAIN.Entities.Designations.Designation { Id = Guid.NewGuid(), Name = "Analyst", MaximumLeaveDays = 20 };
        db.Designations.Add(role);
        await db.SaveChangesAsync();
        var types = new LeaveTypeRepository(db, Mapper);
        CreateLeaveTypeRequest Request(string name, int days, bool deduct) => new()
        {
            Name = name, NumberOfDays = days, DeductFromBalance = deduct,
            IsActive = true, IsPaid = true, DesignationList = [role.Id]
        };
        var maternity = await types.CreateLeaveType(Request("Maternity", 90, false));
        Assert.True(maternity.IsSuccess);
        Assert.True((await types.CreateLeaveType(Request("Annual", 20, true))).IsSuccess);
        Assert.True((await types.UpdateLeaveType(maternity.Value, Request("Maternity", 91, false))).IsSuccess);
        Assert.Equal("LeaveType.CumulativeDaysExceeded",
            (await types.UpdateLeaveType(maternity.Value, Request("Maternity", 1, true))).Error.Code);
    }

    [Fact]
    public async Task Department_lookup_includes_child_department_people_without_private_details()
    {
        await using var db = Database();
        var (employee, _) = await Person(db);
        var parent = Guid.NewGuid();
        var child = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "Packing", ParentDepartmentId = parent };
        db.Departments.AddRange(new DOMAIN.Entities.Departments.Department { Id = parent, Name = "Production" }, child);
        employee.DepartmentId = child.Id;
        await db.SaveChangesAsync();
        var result = await Employees(db).GetEmployeesByDepartment(parent);
        var row = Assert.Single(result.Value);
        Assert.Equal(employee.Id, row.Id);
        AssertHidden(row);
    }

    [Fact]
    public async Task Employee_type_filters_before_pagination()
    {
        await using var db = Database();
        var (employee, _) = await Person(db);
        employee.Type = EmployeeType.Casual;
        await db.SaveChangesAsync();
        var employees = Employees(db);
        AssertHidden(Assert.Single((await employees.GetEmployees(1, 1, null, employeeType: EmployeeType.Casual)).Value.Data));
        Assert.Empty((await employees.GetEmployees(1, 1, null, employeeType: EmployeeType.Permanent)).Value.Data);
    }

    [Fact]
    public async Task Lists_and_nested_employees_never_carry_private_details()
    {
        await using var db = Database();
        var (employee, _) = await Person(db);
        var employees = Employees(db);

        AssertHidden(Assert.Single((await employees.GetEmployees(1, 10, null)).Value.Data));
        AssertHidden(Mapper.Map<LeaveRequestDto>(new LeaveRequest { Employee = employee },
            options => options.Items[AppConstants.ModelType] = nameof(LeaveRequest)).Employee);
        // A search must not confirm an identity number either.
        Assert.Empty((await employees.GetEmployees(1, 10, null, employee.GhanaCardNumber)).Value.Data);

        var row = new EmployeeMasterListReportDto { FirstName = "Ama", BankAccountNumber = "1", SsnitNumber = "2", GhanaCardNumber = "3", DateOfBirth = DateTime.UtcNow, Religion = "Islam", MaritalStatus = "Single" };
        EmployeePrivacy.Hide(row, PrivateDetails.None);
        Assert.Equal("Ama", row.FirstName);
        Assert.Null(row.BankAccountNumber ?? row.SsnitNumber ?? row.GhanaCardNumber ?? row.Religion ?? row.MaritalStatus);
        Assert.Null(row.DateOfBirth);
    }

    [Fact]
    public async Task Each_group_of_private_details_is_seen_with_its_own_key()
    {
        await using var db = Database();
        var (employee, _) = await Person(db);
        async Task<(bool Personal, bool Bank, bool Identity)> Seen(string key)
        {
            var dto = (await Employees(db).GetEmployee(employee.Id, await Actor(db, key))).Value;
            return (dto.Religion is not null, dto.BankAccountNumber is not null, dto.GhanaCardNumber is not null);
        }
        Assert.Equal((true, false, false), await Seen(PermissionKeys.CanViewEmployeePrivateDetails));
        Assert.Equal((false, true, false), await Seen(PermissionKeys.CanViewEmployeeBankDetails));
        Assert.Equal((false, false, true), await Seen(PermissionKeys.CanViewEmployeeIdentityNumbers));
    }

    [Fact]
    public async Task Bank_and_identity_numbers_change_only_with_their_own_key()
    {
        await using var db = Database();
        var (employee, _) = await Person(db);
        var finance = await Actor(db, PermissionKeys.CanEditEmployeeBankDetails);
        var records = await Actor(db, PermissionKeys.CanEditEmployeeIdentityNumbers);
        var (bank, identity) = (new UpdateEmployeeBankDetailsRequest { BankAccountNumber = " 777 " },
            new UpdateEmployeeIdentityNumbersRequest { SsnitNumber = "C1", GhanaCardNumber = "GHA-9" });

        Assert.Equal("Employee.Permission", (await Employees(db).UpdateEmployeeBankDetails(employee.Id, bank, records)).Error.Code);
        Assert.Equal("Employee.Permission", (await Employees(db).UpdateEmployeeIdentityNumbers(employee.Id, identity, finance)).Error.Code);
        Assert.True((await Employees(db).UpdateEmployeeBankDetails(employee.Id, bank, finance)).IsSuccess);
        Assert.True((await Employees(db).UpdateEmployeeIdentityNumbers(employee.Id, identity, records)).IsSuccess);
        db.ChangeTracker.Clear();
        var saved = await db.Employees.SingleAsync(row => row.Id == employee.Id);
        Assert.Equal(("777", "C1", "GHA-9", "Ama"), (saved.BankAccountNumber, saved.SsnitNumber, saved.GhanaCardNumber, saved.FirstName));

        // The employee form cannot change a group its user may see but not edit.
        var viewer = await Actor(db, PermissionKeys.CanUpdateEmployeeInfo, PermissionKeys.CanViewEmployeeBankDetails);
        var form = new UpdateEmployeeRequest { FirstName = "Ama", LastName = "Mensah", Email = employee.Email, BankAccountNumber = "1" };
        Assert.True((await Employees(db).UpdateEmployee(employee.Id, form, viewer)).IsSuccess);
        db.ChangeTracker.Clear();
        Assert.Equal("777", (await db.Employees.SingleAsync(row => row.Id == employee.Id)).BankAccountNumber);
    }

    [Fact]
    public async Task An_editor_who_cannot_see_private_details_cannot_erase_them()
    {
        await using var db = Database();
        var (employee, _) = await Person(db);
        var editor = await Actor(db, PermissionKeys.CanUpdateEmployeeInfo);
        var hr = await Actor(db, PermissionKeys.CanUpdateEmployeeInfo, PermissionKeys.CanViewEmployeePrivateDetails,
            PermissionKeys.CanViewEmployeeBankDetails, PermissionKeys.CanEditEmployeeBankDetails);

        var blind = new UpdateEmployeeRequest { FirstName = "Akua", LastName = "Mensah", Email = employee.Email, BankAccountNumber = "999" };
        Assert.True((await Employees(db).UpdateEmployee(employee.Id, blind, editor)).IsSuccess);
        db.ChangeTracker.Clear();
        var saved = await db.Employees.SingleAsync(row => row.Id == employee.Id);
        Assert.Equal("Akua", saved.FirstName);
        Assert.Equal("0012345", saved.BankAccountNumber);
        Assert.Equal(Religion.Islam, saved.Religion);
        Assert.Equal("Efua", saved.Mother.FullName);
        Assert.Equal("Kofi", Assert.Single(saved.Children).FullName);

        var informed = new UpdateEmployeeRequest { FirstName = "Akua", LastName = "Mensah", Email = employee.Email, BankAccountNumber = "999" };
        Assert.True((await Employees(db).UpdateEmployee(employee.Id, informed, hr)).IsSuccess);
        db.ChangeTracker.Clear();
        Assert.Equal("999", (await db.Employees.SingleAsync(row => row.Id == employee.Id)).BankAccountNumber);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("profile")]
    [InlineData("delete")]
    public async Task Leaving_blocks_the_account_and_ends_its_sessions(string route)
    {
        await using var db = Database();
        var (employee, account) = await Person(db);
        var (_, colleague) = await Person(db);
        db.AddRange(Session(account.Id), Session(account.Id), Session(colleague.Id));
        await db.SaveChangesAsync();
        var hr = await Actor(db, PermissionKeys.CanUpdateEmployeeInfo, PermissionKeys.CanDeleteEmployee);

        var result = route switch
        {
            "status" => await Employees(db).UpdateEmployeeStatus(employee.Id, Left(), hr),
            "profile" => await Employees(db).UpdateEmployee(employee.Id, new() { FirstName = "Ama", LastName = "Mensah", Email = employee.Email, Status = EmployeeStatus.Inactive, InactiveStatus = EmployeeInactiveStatus.Resignation }, hr),
            _ => await Employees(db).DeleteEmployee(employee.Id, hr),
        };

        Assert.True(result.IsSuccess, result.Error.Description);
        db.ChangeTracker.Clear();
        Assert.True((await db.Users.SingleAsync(user => user.Id == account.Id)).IsDisabled);
        if (route != "delete")
        {
            var left = await db.Employees.IgnoreQueryFilters().SingleAsync(row => row.Id == employee.Id);
            Assert.Equal((EmployeeInactiveStatus.Resignation, DateTime.UtcNow.Date), (left.InactiveStatus!.Value, left.ExitDate!.Value.Date));
        }
        Assert.False((await db.Users.SingleAsync(user => user.Id == colleague.Id)).IsDisabled);
        var open = await db.RefreshTokens.IgnoreQueryFilters().Where(token => !token.DeletedAt.HasValue).ToListAsync();
        Assert.Equal(colleague.Id, Assert.Single(open).UserId);
        Assert.False(await ActiveAccount.IsActive(db, Principal(account.Id)));
        Assert.True(await ActiveAccount.IsActive(db, Principal(colleague.Id)));
        Assert.False(await ActiveAccount.IsActive(db, Principal(Guid.NewGuid())));
    }

    [Fact]
    public async Task Status_changes_need_the_permission_never_target_the_caller_and_leave_active_staff_alone()
    {
        await using var db = Database();
        var (employee, account) = await Person(db);
        var nobody = await Actor(db, PermissionKeys.CanViewEmployeeDetails);
        Assert.Equal("Access.Permission", (await Employees(db).UpdateEmployeeStatus(employee.Id, Left(), nobody)).Error.Code);
        Assert.Equal("Access.Permission", (await Employees(db).DeleteEmployee(employee.Id, nobody)).Error.Code);

        var (self, hr) = await Person(db);
        await Grant(db, hr.Id, PermissionKeys.CanUpdateEmployeeInfo);
        Assert.Equal("Access.Self", (await Employees(db).UpdateEmployeeStatus(self.Id, Left(), hr.Id)).Error.Code);

        Assert.True((await Employees(db).UpdateEmployeeStatus(employee.Id, new() { Status = EmployeeStatus.Active, ActiveStatus = EmployeeActiveStatus.Warning }, hr.Id)).IsSuccess);
        Assert.False((await db.Users.AsNoTracking().SingleAsync(user => user.Id == account.Id)).IsDisabled);
    }

    [Fact]
    public async Task A_blocked_or_expired_session_cannot_be_renewed()
    {
        await using var db = Database();
        var (_, blocked) = await Person(db);
        var (_, active) = await Person(db);
        blocked.IsDisabled = true;
        db.AddRange(Session(blocked.Id, "blocked"), Session(active.Id, "expired", DateTime.UtcNow.AddDays(-1)));
        await db.SaveChangesAsync();
        var auth = new AuthRepository(null!, db, null!, null!, null!);

        Assert.Equal("Login.Disabled", (await auth.LoginWithRefreshToken(new() { RefreshToken = "blocked" })).Error.Code);
        Assert.Equal("Token.Expired", (await auth.LoginWithRefreshToken(new() { RefreshToken = "expired" })).Error.Code);
        var unknown = (await auth.LoginWithRefreshToken(new() { RefreshToken = "unknown-token" })).Error;
        Assert.Equal("Token.NotFound", unknown.Code);
        Assert.DoesNotContain("unknown-token", unknown.Description);
    }

    /// <summary>Runs a token the sign-in service issued through the bearer handler, with the account check the API installs.</summary>
    [Fact]
    public async Task A_token_stops_working_on_the_next_request_after_its_account_is_blocked()
    {
        await using var db = Database();
        var (_, account) = await Person(db);
        const string key = "test-only-signing-key-at-least-thirty-two-bytes-long";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["JwtSettings:Key"] = key }).Build();
        var issued = await new JwtService(db, configuration, Manager(db)).AuthenticateById(account.Id, "web");
        Assert.True(issued.IsSuccess);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.ASCII.GetBytes(key)), ValidateAudience = false, ValidateIssuer = false,
                NameClaimType = ClaimTypes.NameIdentifier, RoleClaimType = ClaimTypes.Role,
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = ActiveAccount.Require };
        });
        await using var provider = services.BuildServiceProvider();

        async Task<bool> Accepted()
        {
            await using var scope = provider.CreateAsyncScope();
            var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            http.Request.Headers.Authorization = $"Bearer {issued.Value.AccessToken}";
            return (await http.AuthenticateAsync()).Succeeded;
        }

        Assert.True(await Accepted());
        account.IsDisabled = true;
        await db.SaveChangesAsync();
        Assert.False(await Accepted());
    }

    [Fact]
    public void The_activity_log_keeps_no_secrets_pay_or_personnel_records()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer secret-token";
        context.Request.Headers.Cookie = "session=secret-cookie";
        context.Request.Headers["Module"] = "HR";
        var headers = ErrorLogRequestSnapshot.Headers(context.Request);
        Assert.Contains("HR", headers);
        Assert.DoesNotContain("secret", headers);

        const string json = "application/json; charset=utf-8";
        foreach (var path in new[] { "/api/v1/payroll/compensation", "/api/v1/employee/1/status", "/api/v1/Employee", "/api/v1/onboarding/complete" })
            Assert.Equal(ActivityLogContent.PrivateBody, ActivityLogContent.Body(path, json, """{"basicSalary":5000}"""));
        var supplier = ActivityLogContent.Body("/api/v1/supplier", json, """{"name":"Acme","accountNumber":"0012345","token":"abc","quantity":4}""");
        Assert.Equal("""{"name":"Acme","accountNumber":"***","token":"***","quantity":4}""", supplier);
        Assert.Equal(ActivityLogContent.NonTextBody, ActivityLogContent.Body("/api/v1/file", "multipart/form-data; boundary=x", "bytes"));
        Assert.Equal("?page=1&token=***", ActivityLogContent.Query(new QueryString("?page=1&token=abc")));
        Assert.Equal("", ActivityLogContent.Query(QueryString.Empty));
        Assert.Null(ActivityLogContent.Body("/api/v1/supplier", null!, null!));
    }

    [Fact]
    public void The_private_details_key_is_registered_once_and_follows_employee_editing()
    {
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == PermissionKeys.CanViewEmployeePrivateDetails);
        Assert.Equal(PermissionKeys.CanViewEmployeePrivateDetails, GrantViewEmployeePrivateDetails.Key);
        Assert.Equal(PermissionKeys.CanUpdateEmployeeInfo, GrantViewEmployeePrivateDetails.From);
        var payslips = typeof(PayrollController).GetMethod(nameof(PayrollController.GetEmployeePayslips))!;
        Assert.Equal(PermissionKeys.CanViewOwnPayslip, payslips.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Null(payslips.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    private static void AssertHidden(EmployeeDto employee)
    {
        Assert.Null(employee.BankAccountNumber ?? employee.SsnitNumber ?? employee.GhanaCardNumber ?? employee.ResidentialAddress);
        Assert.Null(employee.DateOfBirth);
        Assert.Null(employee.Religion);
        Assert.Null(employee.MaritalStatus);
        Assert.Null(employee.Mother);
        Assert.Empty(employee.Children);
        var json = System.Text.Json.JsonSerializer.Serialize(employee);
        Assert.DoesNotContain("\"Religion\"", json);
        Assert.DoesNotContain("0012345", json);
    }

    private static void AssertShown(EmployeeDto employee)
    {
        Assert.Equal("0012345", employee.BankAccountNumber);
        Assert.Equal(Religion.Islam, employee.Religion);
        Assert.Equal("Efua", employee.Mother.FullName);
        Assert.Equal("Kofi", Assert.Single(employee.Children).FullName);
    }

    private static UpdateEmployeeStatus Left() => new() { Status = EmployeeStatus.Inactive, InactiveStatus = EmployeeInactiveStatus.Resignation };

    private static RefreshToken Session(Guid userId, string? token = null, DateTime? expiry = null) =>
        new() { Id = Guid.NewGuid(), UserId = userId, Token = token ?? Guid.NewGuid().ToString(), Expiry = expiry ?? DateTime.UtcNow.AddMonths(1) };

    private static ClaimsPrincipal Principal(Guid id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())]));

    private static async Task<(Employee Employee, User Account)> Person(ApplicationDbContext db)
    {
        var account = new User { Id = Guid.NewGuid(), SecurityStamp = Guid.NewGuid().ToString(), Email = $"{Guid.NewGuid():N}@example.test" };
        account.UserName = account.Email;
        var employee = new Employee
        {
            Id = Guid.NewGuid(), FirstName = "Ama", LastName = "Mensah", Email = account.Email, UserId = account.Id, Status = EmployeeStatus.Active,
            BankAccountNumber = "0012345", SsnitNumber = "C012345678901", GhanaCardNumber = "GHA-123456789-0", ResidentialAddress = "Accra",
            DateOfBirth = new DateTime(1990, 1, 2, 0, 0, 0, DateTimeKind.Utc), Religion = Religion.Islam,
            Mother = new Person { FullName = "Efua" }, Children = [new Child { FullName = "Kofi" }],
        };
        db.AddRange(account, employee);
        await db.SaveChangesAsync();
        return (employee, account);
    }

    private static async Task<Guid> Actor(ApplicationDbContext db, params string[] keys)
    {
        var actor = new User { Id = Guid.NewGuid(), UserName = Guid.NewGuid().ToString() };
        db.Add(actor);
        await Grant(db, actor.Id, keys);
        return actor.Id;
    }

    private static async Task Grant(ApplicationDbContext db, Guid userId, params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
        db.AddRange(role, new IdentityUserRole<Guid> { UserId = userId, RoleId = role.Id });
        var claimId = (await db.RoleClaims.MaxAsync(claim => (int?)claim.Id) ?? 0) + 1;
        foreach (var key in keys)
        {
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claimId, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { RoleClaimId = claimId++, Key = key, Type = "Access" });
        }
        await db.SaveChangesAsync();
    }

    private static ApplicationDbContext Database() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Anonymous());

    private static EmployeeRepository Employees(ApplicationDbContext db) => new(db, NullLogger<EmployeeRepository>.Instance, null!, Mapper, null!, Manager(db), null!, null!);

    private static UserManager<User> Manager(ApplicationDbContext db) => new(
        new UserStore<User, Role, ApplicationDbContext, Guid>(db), Options.Create(new IdentityOptions()), new PasswordHasher<User>(), [], [],
        new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!, NullLogger<UserManager<User>>.Instance);

    private sealed class Anonymous : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
