using System.Security.Claims;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace API.Authorization;

/// <summary>Accepts a valid token only while its account exists and is not blocked.</summary>
public static class ActiveAccount
{
    public static async Task Require(TokenValidatedContext context)
    {
        var database = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        // A token can outlive a role change. Load the IDs used by approval queues and decisions
        // with the account check, including accounts that currently have no role.
        var account = await ActiveUser(database, context.Principal)
            .Select(user => new
            {
                user.Id,
                user.DepartmentId,
                Roles = database.UserRoles.Where(link => link.UserId == user.Id
                        && database.Roles.Any(role => role.Id == link.RoleId))
                    .Select(link => link.RoleId).ToList()
            })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
        if (account is null)
        {
            context.Fail("The account is blocked or no longer exists.");
            return;
        }

        var items = context.HttpContext.Items;
        items["Sub"] = account.Id.ToString();
        items["Department"] = account.DepartmentId.ToString();
        items["Roles"] = account.Roles;
    }

    public static Task<bool> IsActive(ApplicationDbContext database, ClaimsPrincipal principal, CancellationToken cancellation = default) =>
        ActiveUser(database, principal).AnyAsync(cancellation);

    private static IQueryable<User> ActiveUser(ApplicationDbContext database, ClaimsPrincipal principal) =>
        Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? database.Users.Where(user => user.Id == id && !user.DeletedAt.HasValue && !user.IsDisabled)
            : database.Users.Where(_ => false);
}
