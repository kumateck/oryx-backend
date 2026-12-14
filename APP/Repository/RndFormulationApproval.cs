using DOMAIN.Entities.RndFormulations;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

/// <summary>
/// Approving a formula version is what retires the version it replaces. Until then the earlier approved version stays in
/// use, so drafting an idea never takes a working formula away.
/// </summary>
internal static class RndFormulationApproval
{
    internal static async Task Apply(ApplicationDbContext context, RndFormulation formulation)
    {
        (formulation.Approved, formulation.Status) = (true, RndFormulationStatus.Approved);
        var next = formulation.SupersedesId;
        while (next is { } id && await context.RndFormulations.SingleOrDefaultAsync(item => item.Id == id) is { } replaced)
        {
            replaced.Status = RndFormulationStatus.Superseded;
            next = replaced.SupersedesId;
        }
    }
}
