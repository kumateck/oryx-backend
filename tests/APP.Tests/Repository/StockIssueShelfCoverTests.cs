using APP.Repository;
using Xunit;

namespace APP.Tests.Repository;

public class StockIssueShelfCoverTests
{
    [Theory]
    // RM/N/26/090 (Vanilla Liquid): whole-shelf reservations left a hair above the shelf by unit conversion.
    [InlineData("6066.00000000000009999999995", "6066.0000000000000999999999685")]
    [InlineData("743933.99999999999989999999998", "743933.99999999999990000000003")]
    [InlineData("100", "100")]
    [InlineData("100", "40")]
    public void A_shelf_covers_its_reservation_within_conversion_rounding(string onShelf, string reserved) =>
        Assert.True(StockIssueQuantityValidator.ShelfCovers(decimal.Parse(onShelf, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(reserved, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("99.99", "100")]
    [InlineData("6065", "6066")]
    [InlineData("0", "0.001")]
    public void A_genuinely_short_shelf_is_refused(string onShelf, string reserved) =>
        Assert.False(StockIssueQuantityValidator.ShelfCovers(decimal.Parse(onShelf, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(reserved, System.Globalization.CultureInfo.InvariantCulture)));
}
