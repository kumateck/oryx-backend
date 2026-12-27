using APP.Services.Authorization;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Forms.Request;
using DOMAIN.Entities.MaterialSampling;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Authorization;

/// <summary>Lists of people to assign hold only users the server would let do the task, searched or not.</summary>
public sealed class PermissionHoldersTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => Guid.Empty;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }

    private const string Key = "CanStartRawMaterialTest";
    private static int _claimId = 9800;

    private sealed class World
    {
        public readonly ApplicationDbContext Db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());

        public Role Role(string name, bool deleted = false)
        {
            var role = new Role { Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant(), DisplayName = name, DeletedAt = deleted ? DateTime.UtcNow : null };
            Db.Roles.Add(role);
            return role;
        }

        public void Grant(Role role, string key, string? type = "Access")
        {
            var claim = new IdentityRoleClaim<Guid> { Id = Interlocked.Increment(ref _claimId), RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
            Db.RoleClaims.Add(claim);
            Db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), Key = key, RoleClaimId = claim.Id, Type = type });
        }

        public User User(string first, Role role, bool disabled = false, bool deleted = false)
        {
            var user = new User { Id = Guid.NewGuid(), UserName = first, Email = $"{first.ToLowerInvariant()}@example.com", FirstName = first, LastName = "Test",
                IsDisabled = disabled, DeletedAt = deleted ? DateTime.UtcNow : null };
            Db.Users.Add(user);
            Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            return user;
        }
    }

    [Fact]
    public async Task Only_active_users_whose_role_still_grants_the_key_are_listed()
    {
        var world = new World();
        var analysts = world.Role("analysts");
        world.Grant(analysts, Key);
        var unticked = world.Role("unticked");
        world.Grant(unticked, Key, type: "");
        var removed = world.Role("removed", deleted: true);
        world.Grant(removed, Key);
        var others = world.Role("others");
        world.Grant(others, "CanViewOrder");

        var ama = world.User("Ama", analysts);
        var users = new[]
        {
            ama, world.User("Kofi", analysts, disabled: true), world.User("Esi", analysts, deleted: true),
            world.User("Yaw", unticked), world.User("Akua", removed), world.User("Kwame", others),
        };
        await world.Db.SaveChangesAsync();

        var listed = await PermissionHolders.Query(world.Db, [Key]).Select(user => user.Id).ToListAsync();
        Assert.Equal([ama.Id], listed);
        // The list and the server's own check agree for every user.
        foreach (var user in users)
            Assert.Equal((await CurrentPermissionSet.Load(world.Db, user.Id)).Contains(Key), listed.Contains(user.Id));
    }

    [Fact]
    public async Task Searching_narrows_the_list_and_never_adds_anyone()
    {
        var world = new World();
        var analysts = world.Role("analysts");
        world.Grant(analysts, Key);
        var others = world.Role("others");
        world.Grant(others, "CanViewOrder");
        var ama = world.User("Ama", analysts);
        world.User("Abena", analysts);
        world.User("Amanda", others);
        await world.Db.SaveChangesAsync();

        var found = await PermissionHolders.Query(world.Db, [Key]).Where(user => user.FirstName.StartsWith("Ama")).Select(user => user.Id).ToListAsync();
        Assert.Equal([ama.Id], found);
        Assert.Empty(await PermissionHolders.Query(world.Db, []).ToListAsync());
    }

    [Theory]
    [InlineData(null, PermissionKeys.CanAssignProductTest, PermissionKeys.CanStartProductTest)]
    [InlineData(MaterialKind.Raw, PermissionKeys.CanAssignRawMaterialTest, PermissionKeys.CanStartRawMaterialTest)]
    [InlineData(MaterialKind.Package, PermissionKeys.CanAssignPackagingMaterialTest, PermissionKeys.CanStartPackagingMaterialTest)]
    public async Task Worksheet_assignment_requires_current_analysts_for_the_specific_test(
        MaterialKind? kind, string assignKey, string analystKey)
    {
        var world = new World();
        await using var db = world.Db;
        var supervisors = world.Role("supervisors");
        world.Grant(supervisors, assignKey);
        var supervisor = world.User("Supervisor", supervisors);
        var analysts = world.Role("analysts");
        world.Grant(analysts, analystKey);
        var analyst = world.User("Analyst", analysts);
        var disabled = world.User("Disabled", analysts, disabled: true);
        var revoked = world.User("Revoked", analysts);
        var other = world.Role("other");
        world.Grant(other, kind == null ? PermissionKeys.CanStartRawMaterialTest : PermissionKeys.CanStartProductTest);
        var wrongKind = world.User("Other", other);
        var section = new FormSection { Id = Guid.NewGuid(), Name = "Appearance", FormId = Guid.NewGuid() };
        var fields = new[] { "Colour", "State" }.Select(label => new FormField
        {
            Id = Guid.NewGuid(), FormSection = section, Question = new Question { Id = Guid.NewGuid(), Label = label }
        }).ToArray();
        db.FormFields.AddRange(fields);
        var request = new CreateFormAssigneeRequest
        {
            FormId = section.FormId,
            FormFieldAssignees = fields.Select(field => new CreateFormFieldAssigneeRequest
                { FormFieldId = field.Id, AssigneeId = analyst.Id }).ToList()
        };
        if (kind.HasValue)
        {
            var batch = new MaterialBatch { Id = Guid.NewGuid(), Status = BatchStatus.Sampled,
                UoM = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Gram", Symbol = "g" },
                Material = new Material { Id = Guid.NewGuid(), Kind = kind.Value, Name = "Material" } };
            db.MaterialSamplings.Add(new MaterialSampling { Id = Guid.NewGuid(), MaterialBatch = batch, ChemicalArdId = Guid.NewGuid() });
            request.MaterialBatchId = batch.Id;
        }
        else
        {
            var atr = new AnalyticalTestRequest { Id = Guid.NewGuid(), BatchManufacturingRecordId = Guid.NewGuid(),
                ProductionActivityStepId = Guid.NewGuid(), Stage = TestStage.Bulk, Status = AnalyticalTestStatus.Acknowledged };
            db.AnalyticalTestRequests.Add(atr);
            request.BatchManufacturingRecordId = atr.BatchManufacturingRecordId;
            request.ProductionActivityStepId = atr.ProductionActivityStepId;
            request.Stage = atr.Stage;
        }
        await db.SaveChangesAsync();
        Assert.True(await PermissionHolders.Query(db, [analystKey]).AnyAsync(user => user.Id == revoked.Id));
        db.UserRoles.Remove(await db.UserRoles.SingleAsync(link => link.UserId == revoked.Id));
        await db.SaveChangesAsync();
        var repo = new FormRepository(db, null!, null!, null!, null!);
        foreach (var invalid in new Guid?[] { wrongKind.Id, disabled.Id, revoked.Id, supervisor.Id, null })
        {
            request.FormFieldAssignees[1].AssigneeId = invalid;
            var denied = await repo.SubmitFormAssignee(request, supervisor.Id);
            Assert.True(denied.IsFailure);
            Assert.Equal("FormAssignee.Analyst", denied.Errors.First().Code);
            Assert.Empty(await db.FormAssignees.ToListAsync());
            Assert.False(await db.AnalyticalTestRequests.AnyAsync(row => row.Status == AnalyticalTestStatus.Assigned));
            Assert.False(await db.MaterialBatches.AnyAsync(row => row.Status == BatchStatus.TestAssigned));
        }
        request.FormFieldAssignees[1].AssigneeId = analyst.Id;
        Assert.True((await repo.SubmitFormAssignee(request, wrongKind.Id)).IsFailure);
        Assert.True((await repo.SubmitFormAssignee(request, supervisor.Id)).IsSuccess);
        Assert.Equal(2, await db.FormFieldAssignees.CountAsync(field => field.AssigneeId == analyst.Id));
    }
}
