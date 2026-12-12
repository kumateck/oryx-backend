using System.Security.Claims;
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
        if (!await IsActive(database, context.Principal, context.HttpContext.RequestAborted))
            context.Fail("The account is blocked or no longer exists.");
    }

    public static async Task<bool> IsActive(ApplicationDbContext database, ClaimsPrincipal principal, CancellationToken cancellation = default) =>
        Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        && await database.Users.AnyAsync(user => user.Id == id && !user.DeletedAt.HasValue && !user.IsDisabled, cancellation);
}
