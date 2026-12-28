using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using APP.Utils;

namespace APP.Tests.Authorization;

internal static class MeasurementGrant
{
    internal static async Task Allow(ApplicationDbContext db, Guid actor, string key)
    {
        if (await db.Users.FindAsync(actor) is null)
            db.Add(new User { Id = actor, UserName = actor.ToString() });
        var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
        var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
        db.AddRange(role, claim, new IdentityUserRole<Guid> { UserId = actor, RoleId = role.Id });
        db.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "Access" });
        await db.SaveChangesAsync();
    }
}
