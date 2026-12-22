using DOMAIN.Entities.Payments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

internal static class PaymentApprovalQueue
{
    internal static async Task<List<Payment>> GetAsync(
        ApplicationDbContext context,
        Guid userId,
        IReadOnlyCollection<Guid> roleIds
    ) => await Include((await PendingApprovalQueries.For(context, userId, [.. roleIds])).Payments).ToListAsync();

    internal static IQueryable<Payment> Include(IQueryable<Payment> query) => query
        .AsNoTracking()
        .Include(payment => payment.Currency)
        .Include(payment => payment.RecordedBy)
            .ThenInclude(user => user.Department);
}
