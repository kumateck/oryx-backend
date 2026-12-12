using System.Reflection;
using APP.IRepository;
using APP.Mapper;
using APP.Repository;
using APP.Services.Background;
using AutoMapper;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveBalances;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SHARED.Services.Identity;

namespace APP.Tests.Repository;

/// <summary>One department, an in-memory database and a signed-in person who can be changed, for the HR and payroll tests.</summary>
public sealed class HrTestWorld : IAsyncDisposable
{
    public static readonly IMapper Mapper = new MapperConfiguration(c => c.AddProfile<OryxMapper>())
        // The picture resolvers ask for the current request; there is none in a test.
        .CreateMapper(type => Activator.CreateInstance(type, new Microsoft.AspNetCore.Http.HttpContextAccessor())!);
    public static readonly DateTime Today = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);

    private readonly Actor actor = new();

    public HrTestWorld()
    {
        Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(item => item.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, actor);
        Db.Add(Department);
    }

    public ApplicationDbContext Db { get; }
    public Department Department { get; } = new() { Id = Guid.NewGuid(), Name = "Production" };

    /// <summary>Who new records are stamped with.</summary>
    public Guid? SignedIn { get => actor.UserId; set => actor.UserId = value; }

    public OvertimeRequestRepository Overtime => new(Db, Mapper, Stub<IBackgroundWorkerService>(), Stub<IApprovalRepository>());
    public LeaveRequestRepository Leave => new(Db, Mapper, Stub<IApprovalRepository>(), Stub<IBackgroundWorkerService>());

    public Employee Person(string name, DateTime? employed = null)
    {
        var person = new Employee
        {
            Id = Guid.NewGuid(), FirstName = name, LastName = "Test", StaffNumber = name, Status = EmployeeStatus.Active, Type = EmployeeType.Permanent,
            DepartmentId = Department.Id, AnnualLeaveDays = 20, DateEmployed = employed ?? new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        Db.Add(person);
        Db.Add(new LeaveEntry
        {
            Id = Guid.NewGuid(), EmployeeId = person.Id, Year = Today.Year, Date = Today, Kind = LeaveEntryKind.Opening, Days = person.AnnualLeaveDays, Note = "Opening",
        });
        return person;
    }

    public static T Stub<T>() where T : class => DispatchProxy.Create<T, Silent>();

    public ValueTask DisposeAsync() => Db.DisposeAsync();

    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; set; }
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    public class Silent : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? arguments) => method?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
    }
}
