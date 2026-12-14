using Xunit;
using APP.Utils;

namespace APP.Tests.Rnd;

public class RndBatchQuantityTests
{
    [Theory]
    [InlineData(100_000, "tablet", 1, "tablet", 100_000)]
    [InlineData(500, "L", 5, "mL", 100_000)]
    [InlineData(2, "kg", 500, "g", 4)]
    public void A_batch_measured_like_the_product_gives_its_units(decimal batch, string batchUnit, decimal one, string oneUnit, decimal units) =>
        Assert.Equal(units, RndBatchQuantities.Units(batch, batchUnit, one, oneUnit));

    [Theory]
    [InlineData(20, "kg", 1, "tablet")]
    [InlineData(20, "kg", 5, "ml")]
    [InlineData(20, "kg", 0, "kg")]
    [InlineData(20, null, 1, "kg")]
    public void Units_that_cannot_be_compared_give_nothing(decimal batch, string batchUnit, decimal one, string oneUnit) =>
        Assert.Null(RndBatchQuantities.Units(batch, batchUnit, one, oneUnit));

    [Fact]
    public void A_line_follows_the_number_of_units_then_the_percentage_and_carries_its_overage()
    {
        Assert.Equal((51_000_000m, "mg"), RndBatchQuantities.Needed(500, "mg", 87.7m, 2, 100_000, "tablet", 100_000));
        Assert.Equal((17.54m, "kg"), RndBatchQuantities.Needed(500, "mg", 87.7m, null, 20, "kg", null));
        Assert.Equal((null, null), RndBatchQuantities.Needed(1, "pc", null, null, 20, "kg", null));
        Assert.Equal((null, null), RndBatchQuantities.Needed(500, "mg", 87.7m, null, 20, "L", null));
    }
}
