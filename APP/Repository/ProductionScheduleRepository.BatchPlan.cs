using APP.Utils;
using DOMAIN.Entities.ProductionSchedules;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ProductionScheduleRepository
{
    /// <summary>
    /// Works out the batches that give at least the packs wanted: packs × base units per pack, divided by the
    /// packing style's expected yield per batch. What is left after the full batches is made by a half batch when
    /// half a batch is enough, otherwise by one more full batch. Nothing is saved; the planner still chooses the
    /// batches. A line whose product or style lacks the figures says why instead of guessing.
    /// </summary>
    public async Task<Result<List<ScheduleBatchPlanLineDto>>> PlanScheduleBatches(ScheduleBatchPlanRequest request)
    {
        if (request?.Lines is not { Count: > 0 } lines)
            return Error.Validation("ScheduleBatchPlan.Lines", "Add at least one product.");
        if (lines.Count > 200)
            return Error.Validation("ScheduleBatchPlan.Lines", "Plan at most 200 products at a time.");
        // Schedules are planned from customer orders, which cover every product.
        using var allProducts = context.SeeProductsOfAllDepartments();
        var packingIds = lines.Select(line => line.ProductPackingId).Distinct().ToList();
        var packings = await context.ProductPackings.AsNoTracking().AsSplitQuery()
            .Include(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .Where(packing => packingIds.Contains(packing.Id))
            .ToDictionaryAsync(packing => packing.Id);
        return lines.Select(line =>
        {
            var plan = new ScheduleBatchPlanLineDto { ProductId = line.ProductId, ProductPackingId = line.ProductPackingId, Packs = line.Packs };
            if (line.Packs <= 0) return Refuse(plan, "Enter the packs wanted.");
            if (!packings.TryGetValue(line.ProductPackingId, out var packing) || packing.ProductId != line.ProductId)
                return Refuse(plan, "The packing style was not found for this product.");
            plan.UnitsPerPack = PackConversion.UnitsPerPack(packing);
            plan.ExpectedYieldPerBatch = packing.ExpectedYield > 0 ? packing.ExpectedYield : null;
            if (plan.UnitsPerPack is not > 0) return Refuse(plan, PackConversion.CannotConvert(packing));
            if (plan.ExpectedYieldPerBatch is null)
                return Refuse(plan, $"Set the expected yield per batch on the packing style {packing.Name}.");
            var needed = line.Packs * plan.UnitsPerPack.Value / plan.ExpectedYieldPerBatch.Value;
            if (needed > 1000) return Refuse(plan, "That needs more than 1,000 batches; check the packs and the expected yield.");
            var full = decimal.Floor(needed);
            var rest = needed - full;
            plan.HalfBatch = rest > 0 && rest <= 0.5m;
            if (rest > 0.5m) full += 1;
            plan.FullBatches = (int)full;
            var made = full + (plan.HalfBatch ? 0.5m : 0m);
            plan.ExpectedPacks = decimal.Floor(made * plan.ExpectedYieldPerBatch.Value / plan.UnitsPerPack.Value);
            return plan;
        }).ToList();
    }

    private static ScheduleBatchPlanLineDto Refuse(ScheduleBatchPlanLineDto plan, string problem)
    {
        plan.Problem = problem;
        return plan;
    }
}
