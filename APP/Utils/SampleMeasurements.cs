using DOMAIN.Entities.Base;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Utils;

public static class SampleMeasurements
{
    public sealed record Measurement(decimal Quantity, string AsTaken);

    public static async Task<Result<Measurement>> ForProduct(ApplicationDbContext context,
        Guid scheduleProductId, MeasuredQuantity input, bool finished = false)
    {
        var units = await context.ProductionScheduleProducts
            .Where(item => item.Id == scheduleProductId)
            .Select(item => new {
                Base = item.Product.BaseUoM.Symbol,
                Category = item.Product.Category.Name,
                Pack = item.ProductPacking.BasePackingUoM.Name ?? item.ProductPacking.BasePackingUoM.Symbol
            }).SingleOrDefaultAsync();
        var category = units?.Category?.Trim().ToLowerInvariant();
        var pack = category is "syrup" or "tube" or "capsules" or "tablet" or "dry powder" or "sachet" ? category : units?.Pack;
        return Normalize(input, units?.Base, finished ? pack : null);
    }

    // Stock is tracked in the smallest unit. Finished ATRs may also record whole packs,
    // which are never converted into mass or volume.
    public static Result<Measurement> Normalize(MeasuredQuantity input, string baseUnit, string pack = null)
    {
        if (input is null || input.Value <= 0 || string.IsNullOrWhiteSpace(input.Unit))
            return Error.Validation("Measurement", "Enter a positive quantity and select a unit.");
        var unit = input.Unit.Trim();
        var packing = pack?.Trim().ToLowerInvariant();
        if (packing is "syrup" or "dry powder") packing = "bottle";
        if (packing is "g" or "mg" or "kg" or "ml" or "l") packing = null;
        if (!string.IsNullOrEmpty(packing) && !packing.EndsWith('s')) packing += "s";
        var target = baseUnit?.Trim().ToLowerInvariant() switch
        {
            "kg" or "g" or "mg" => "mg",
            "l" or "ml" => "ml",
            _ => baseUnit?.Trim()
        };
        if (unit.Equals(packing, StringComparison.OrdinalIgnoreCase)) target = packing;
        if (target is not ("mg" or "ml") && input.Value != decimal.Truncate(input.Value))
            return Error.Validation("Measurement", "Use a whole number for counted items.");
        try
        {
            var quantity = UomConverter.Convert(input.Value, unit, target);
            if (quantity is > 0)
                return new Measurement(quantity.Value, FormattableString.Invariant($"{input.Value:G29} {unit}"));
        }
        catch (OverflowException)
        {
            return Error.Validation("Measurement", "The quantity is too large.");
        }
        return Error.Validation("Measurement", "Choose a unit compatible with this product or material.");
    }
}
