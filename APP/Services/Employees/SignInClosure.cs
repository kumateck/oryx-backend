using DOMAIN.Entities.Employees;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Employees;

public static class SignInClosure
{
    /// <summary>
    /// Blocks the sign-in account of someone who no longer works here and ends their sessions. The caller saves, so the
    /// account closes together with the employee change. Reactivating the employee does not unblock the account: that stays
    /// a separate task for someone with <c>CanUnblockUser</c>.
    /// </summary>
    public static async Task Close(ApplicationDbContext context, Employee employee)
    {
        if (employee.UserId is not { } accountId) return;
        var account = await context.Users.FirstOrDefaultAsync(user => user.Id == accountId);
        if (account is null) return;

        if (!account.IsDisabled)
        {
            account.IsDisabled = true;
            account.SecurityStamp = Guid.NewGuid().ToString();
        }
        context.RefreshTokens.RemoveRange(await context.RefreshTokens
            .Where(token => token.UserId == accountId && !token.DeletedAt.HasValue).ToListAsync());
    }
}
