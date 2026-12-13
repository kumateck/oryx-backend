using DOMAIN.Entities.Products;
using APP.Services.QcWorksheets;
using APP.Services.Rnd;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Rnd;

/// <summary>
/// A throwaway PostgreSQL database built by the real migrations, with one project, one formula, R&amp;D and QC people.
/// Requires ORYX_ISSUE_REPAIR_TEST_CONNECTION and never connects to another machine.
/// </summary>
public sealed partial class RndTrialDatabase : IAsyncLifetime
{
    private readonly string database = "oryx_rnd_trial_test_" + Guid.NewGuid().ToString("N");
    private string admin = "";
    private string connection = "";

    public static bool Available => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORYX_ISSUE_REPAIR_TEST_CONNECTION"));

    public Guid Scientist { get; } = Guid.NewGuid();
    public Guid Analyst { get; } = Guid.NewGuid();
    public Guid QcHead { get; } = Guid.NewGuid();
    public Guid Reviewer { get; } = Guid.NewGuid();
    public Guid Quality { get; } = Guid.NewGuid();
    public Guid Store { get; } = Guid.NewGuid();
    public Guid PackagingStore { get; } = Guid.NewGuid();
    public Guid Outsider { get; } = Guid.NewGuid();
    public Guid Unit { get; } = Guid.NewGuid();
    public Guid Project { get; } = Guid.NewGuid();
    public Guid Material { get; } = Guid.NewGuid();
    /// <summary>R&amp;D has no department here. Tablets supplies the trials; Capsules has the same materials in its own store.</summary>
    public Guid Department { get; } = Guid.NewGuid();
    public Guid OtherDepartment { get; } = Guid.NewGuid();

    private static readonly string[] AnalystKeys =
        [PermissionKeys.CanReceiveRndTestSample, PermissionKeys.CanRecordRndTestResult, PermissionKeys.CanDecideRndTestRequest];
    /// <summary>Every R&amp;D key except the laboratory's own, so that the rules about doing your own second step are what refuses.</summary>
    private static readonly string[] RndKeys = PermissionUtils.GeneratePermissions().Select(item => item.Key)
        .Where(key => key.Contains("Rnd") && !AnalystKeys.Contains(key)).Distinct().ToArray();

    public ApplicationDbContext Open() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new Nobody());

    public RndTrialService Trials(ApplicationDbContext context) => new(context, new RndTestSignatures());
    public RndTestRequestService Tests(ApplicationDbContext context) => new(context, new RndTestSignatures());

    public async Task InitializeAsync()
    {
        if (!Available) return;
        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ORYX_ISSUE_REPAIR_TEST_CONNECTION"));
        Assert.Contains(builder.Host, new[] { "localhost", "127.0.0.1", "::1", "/tmp" });
        admin = builder.ConnectionString;
        await Sql(admin, $"CREATE DATABASE \"{database}\"");
        builder.Database = database;
        connection = builder.ConnectionString;

        await using var db = Open();
        db.Database.SetCommandTimeout(600);
        await db.Database.MigrateAsync();
        var department = new Department { Id = Department, Code = "TAB-T", Name = "Tablets", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
        var other = new Department { Id = OtherDepartment, Code = "CAP-T", Name = "Capsules", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
        db.AddRange(department, other);
        await db.SaveChangesAsync();
        foreach (var (id, first, keys) in new[] { (Scientist, "Ama", RndKeys), (Analyst, "Kojo", AnalystKeys), (QcHead, "Esi", AnalystKeys), (Reviewer, "Yaw", RndKeys), (Quality, "Abena", RndKeys), (Store, "Kwame", [PermissionKeys.CanIssueRawMaterialRequisitions, PermissionKeys.CanRejectRawMaterialStockRequisition]), (PackagingStore, "Adwoa", [PermissionKeys.CanIssuePackagingMaterialRequisitions]), (Outsider, "Kofi", []) })
        {
            var name = $"{first}-{id:N}";
            db.Users.Add(new User { Id = id, FirstName = first, LastName = "Test", DepartmentId = id == Store || id == PackagingStore ? Department : null, UserName = name, Email = $"{name}@example.test" });
            var role = new Role { Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant() };
            db.Roles.Add(role);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role.Id });
            await db.SaveChangesAsync();
            foreach (var key in keys)
            {
                var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
                db.RoleClaims.Add(claim);
                await db.SaveChangesAsync();
                db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "Access" });
            }
        }
        db.AddRange(new UnitOfMeasure { Id = Unit, Name = "Kilogram", Symbol = "kg" }, new Material { Id = Material, Code = "RM-1", Name = "Lactose", Kind = MaterialKind.Raw });
        Stock(db, department);
        Stock(db, other, Guid.NewGuid());
        db.Add(new RndProject
        {
            Id = Project, Code = "RND-T-1", Title = "Test tablet", RequestedById = Scientist,
            Status = RndProjectStatus.InDevelopment, Approved = true,
        });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (admin.Length == 0) return;
        NpgsqlConnection.ClearAllPools();
        await Sql(admin, $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
    }

    public Task Sql(string sql) => Sql(connection, sql);

    private static async Task Sql(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open) { CommandTimeout = 600 };
        await command.ExecuteNonQueryAsync();
    }

    public async Task<Guid> Formula(RndFormulationStatus status = RndFormulationStatus.Approved)
    {
        await using var db = Open();
        var formula = new RndFormulation
        {
            Id = Guid.NewGuid(), RndProjectId = Project, Version = await db.RndFormulations.CountAsync() + 1, Status = status, Approved = status == RndFormulationStatus.Approved,
            Items = [new RndFormulationItem { Id = Guid.NewGuid(), MaterialId = Material, BaseQuantity = 10, BaseUoMId = Unit, Order = 1 }],
        };
        db.Add(formula);
        await db.SaveChangesAsync();
        return formula.Id;
    }

    /// <summary>
    /// A planned trial whose stages are named here; a name ending in * needs a QC release. Pilot scale and above takes them
    /// from an approved procedure.
    /// </summary>
    public async Task<Guid> Planned(Guid formula, RndTrialBatchScaleType scale, params string[] stages)
    {
        await using var db = Open();
        var trial = new RndTrialBatch
        {
            Id = Guid.NewGuid(), RndProjectId = Project, RndFormulationId = formula, BatchCode = "T-" + Guid.NewGuid().ToString("N")[..12],
            ScaleType = scale, BatchSize = 10, BatchSizeUoMId = Unit, DepartmentId = Department,
        };
        db.Add(trial);
        await db.SaveChangesAsync();
        if (trial.IsStrict)
        {
            var procedure = await Procedure(formula, stages.Select(Stage).ToArray());
            Ok(await Trial(service => service.ChooseProcedure(trial.Id, new ChooseRndTrialProcedureRequest { ProcedureId = procedure }, Scientist)));
            return trial.Id;
        }
        Ok(await Trials(db).Plan(trial.Id, new PlanRndTrialRequest
        {
            Stages = stages.Select(name => new RndTrialStageRequest { Name = name.TrimEnd('*'), NeedsRelease = name.EndsWith('*') }).ToList(),
        }, Scientist));
        return trial.Id;
    }

    public async Task<Guid> Started(RndTrialBatchScaleType scale, params string[] stages)
    {
        var trial = await Planned(await Formula(), scale, stages);
        Ok(await Trial(service => service.Start(trial, Scientist)));
        if (scale != RndTrialBatchScaleType.LabScale) await UseMaterial(trial);
        return trial;
    }

    public async Task<T> Trial<T>(Func<RndTrialService, Task<T>> act)
    {
        await using var db = Open();
        return await act(Trials(db));
    }

    public async Task<T> Test<T>(Func<RndTestRequestService, Task<T>> act)
    {
        await using var db = Open();
        return await act(Tests(db));
    }

    public async Task<RndTrialRecordDto> Record(Guid trial) => (await Trial(service => service.GetRecord(trial))).Value;

    public async Task<Guid> Begin(Guid trial, string stage)
    {
        var id = (await Record(trial)).Stages.Last(item => item.Name == stage).Id;
        Ok(await Trial(service => service.StartStage(trial, id, Scientist)));
        return id;
    }

    /// <summary>Raises a request on the running stage for one assay of 95 to 105.</summary>
    public async Task<Guid> Request(Guid trial, Guid stage, bool holds = true)
    {
        var created = await Test(service => service.Create(trial, new CreateRndTestRequest
        {
            RndTrialStageId = stage, HoldsTrial = holds, Purpose = "Check the blend",
            Tests = [new CreateRndTestRequestTest { Name = "Assay", Method = "USP <621>", LimitType = RndTestLimitType.Range, LowerLimit = 95, UpperLimit = 105, Unit = "%" }],
        }, Scientist));
        Ok(created);
        return created.Value;
    }

    /// <summary>Takes the sample through testing, ready for a decision.</summary>
    public async Task Tested(Guid request, decimal value)
    {
        Ok(await Test(service => service.CollectSample(request, new CollectRndTestSampleRequest { SampleQuantity = 1, SampleUoMId = Unit, ContainersSampled = 1 }, Scientist)));
        Ok(await Test(service => service.ReceiveSample(request, new ReceiveRndTestSampleRequest { ArNumber = "AR-" + Guid.NewGuid().ToString("N")[..8] }, Analyst)));
        Ok(await Enter(request, value));
        Ok(await Test(service => service.SubmitResults(request, Analyst)));
    }

    public async Task<Result<Guid>> Enter(Guid request, decimal value, Guid? corrects = null, string reason = null!)
    {
        var test = (await Test(service => service.GetTestRequest(request))).Value.Tests.Single();
        return await Test(service => service.RecordResult(request, new RecordRndTestResultRequest
            { TestId = test.Id, Value = value, RawDataReference = "NB-1 p.4", AnalysedAt = DateTime.UtcNow, CorrectsResultId = corrects, CorrectionReason = reason }, Analyst));
    }

    public Task<Result> Decide(Guid request, RndTestDecision decision, string note = null!, Guid? by = null, string password = "right") =>
        Test(service => service.Decide(request, new DecideRndTestRequest { Decision = decision, Note = note, Password = password }, by ?? QcHead));

    public Task<Result> Complete(Guid trial, Guid stage) =>
        Trial(service => service.CompleteStage(trial, stage, new CompleteRndTrialStageRequest { Notes = "Blended 10 minutes." }, Scientist));

    public Task<Result> End(Guid trial, Action<EndRndTrialRequest> change = null!, Guid? by = null)
    {
        var request = new EndRndTrialRequest
        {
            Outcome = RndTrialOutcome.PartlyMetObjective, Conclusion = "Flow was acceptable.", ActualYield = 9.5m,
            ProductDisposition = RndProductDisposition.Retained, Password = "right",
        };
        change?.Invoke(request);
        return Trial(service => service.End(trial, request, by ?? Scientist));
    }

    public static void Ok(Result result) => Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(item => $"{item.Code}: {item.Description}")));

    public static void Refused(string code, Result result)
    {
        Assert.True(result.IsFailure, $"Expected {code}, but the call succeeded.");
        Assert.Equal(code, result.Errors.Single().Code);
    }

    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}

internal sealed class RndTestSignatures : IQcSignatureService
{
    public Task<Result> VerifyAsync(Guid userId, string password) => Task.FromResult(
        password == "right" ? Result.Success() : Result.Failure(Error.Forbidden("Test.Password", "Wrong password.")));
    public Task<Result> SignAndApproveAsync(string modelType, Guid entityId, Guid userId, List<Guid> roleIds, string password, string comments) => throw new NotSupportedException();
    public Task<Result> SignAndRejectAsync(string modelType, Guid entityId, Guid userId, List<Guid> roleIds, string password, string comments) => throw new NotSupportedException();
}

public sealed class RndDatabaseFactAttribute : FactAttribute
{
    public RndDatabaseFactAttribute()
    {
        if (!RndTrialDatabase.Available) Skip = "Set ORYX_ISSUE_REPAIR_TEST_CONNECTION to a local PostgreSQL server.";
    }
}
