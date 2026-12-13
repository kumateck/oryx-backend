using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using APP.Utils;

namespace APP.Tests.Rnd;

/// <summary>A person holding exactly the given keys, for tests on the in-memory provider.</summary>
internal static class RndTestPeople
{
    private static int claim = 700_000;

    internal static async Task<Guid> Add(ApplicationDbContext context, params string[] keys)
    {
        var user = new User { Id = Guid.NewGuid(), FirstName = "Ama", LastName = "Test" };
        var role = new Role { Id = Guid.NewGuid(), Name = user.Id.ToString() };
        context.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        foreach (var key in keys)
        {
            var id = Interlocked.Increment(ref claim);
            context.Add(new IdentityRoleClaim<Guid> { Id = id, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            context.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = id, Key = key, Type = "Access" });
        }
        await context.SaveChangesAsync();
        return user.Id;
    }
}
