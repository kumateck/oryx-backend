using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace API.Database.Seeds.TableSeeders;

/// <summary>
/// Seeds the Ghana Revenue Authority's annual PAYE bands: those in force at the start of 2026 and those of Act 1178 from
/// 1 September 2026. Payroll uses the latest set that has started, so when GRA revises them add a set instead of editing these.
/// </summary>
public class PayeTaxBandSeeder : ISeeder
{
    public void Handle(IServiceScope scope)
    {
        var dbContext = scope.ServiceProvider.GetService<ApplicationDbContext>();
        if (dbContext.PayeTaxBands.IgnoreQueryFilters().Any()) return;

        var effectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        dbContext.PayeTaxBands.AddRange(
            new PayeTaxBand { LowerBound = 0, UpperBound = 5_880, Rate = 0, EffectiveFrom = effectiveFrom },
            new PayeTaxBand { LowerBound = 5_880, UpperBound = 7_200, Rate = 5, EffectiveFrom = effectiveFrom },
            new PayeTaxBand { LowerBound = 7_200, UpperBound = 8_760, Rate = 10, EffectiveFrom = effectiveFrom },
            new PayeTaxBand { LowerBound = 8_760, UpperBound = 46_760, Rate = 17.5m, EffectiveFrom = effectiveFrom },
            new PayeTaxBand { LowerBound = 46_760, UpperBound = 238_760, Rate = 25, EffectiveFrom = effectiveFrom },
            new PayeTaxBand { LowerBound = 238_760, UpperBound = 605_000, Rate = 30, EffectiveFrom = effectiveFrom },
            new PayeTaxBand { LowerBound = 605_000, UpperBound = null, Rate = 35, EffectiveFrom = effectiveFrom }
        );

        var act1178 = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        dbContext.PayeTaxBands.AddRange(
            new PayeTaxBand { LowerBound = 0, UpperBound = 7_056, Rate = 0, EffectiveFrom = act1178 },
            new PayeTaxBand { LowerBound = 7_056, UpperBound = 8_016, Rate = 5, EffectiveFrom = act1178 },
            new PayeTaxBand { LowerBound = 8_016, UpperBound = 9_216, Rate = 10, EffectiveFrom = act1178 },
            new PayeTaxBand { LowerBound = 9_216, UpperBound = 44_016, Rate = 17.5m, EffectiveFrom = act1178 },
            new PayeTaxBand { LowerBound = 44_016, UpperBound = 236_016, Rate = 25, EffectiveFrom = act1178 },
            new PayeTaxBand { LowerBound = 236_016, UpperBound = 600_000, Rate = 30, EffectiveFrom = act1178 },
            new PayeTaxBand { LowerBound = 600_000, UpperBound = null, Rate = 35, EffectiveFrom = act1178 }
        );

        dbContext.SaveChanges();
    }
}
