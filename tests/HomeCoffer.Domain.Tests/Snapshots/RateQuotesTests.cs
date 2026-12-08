using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class RateQuotesTests
{
    private static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    private static readonly ValuationUnit Gold = ValuationUnit.GoldGram;
    private static readonly DateOnly Friday = new(2025, 5, 30);
    private static readonly DateOnly Sunday = new(2025, 6, 1);

    [Fact]
    public void A_rate_is_shown_in_the_main_currency_with_the_day_it_was_quoted_for()
    {
        var quotes = new Dictionary<ValuationUnit, RateQuote>
        {
            [Lira] = new(1m / 39.25102697m, Sunday), [Gold] = new(106.5m, Friday),
        };

        Assert.Equal((39.251m, Sunday), RateQuotes.Shown(quotes, ValuationUnit.Usd, Lira));
        Assert.Equal((4180.23m, Friday), RateQuotes.Shown(quotes, Gold, Lira));
        Assert.Equal((106.5m, Friday), RateQuotes.Shown(quotes, Gold, ValuationUnit.Usd));
    }

    [Fact]
    public void A_missing_quote_gives_no_rate()
    {
        var quotes = new Dictionary<ValuationUnit, RateQuote> { [Gold] = new(106.5m, Friday) };

        Assert.Null(RateQuotes.Shown(quotes, Gold, Lira));
        Assert.Null(RateQuotes.Shown(quotes, ValuationUnit.Parse("EUR"), ValuationUnit.Usd));
    }

    [Theory]
    [InlineData("39.25102697", "39.251")]
    [InlineData("4180.2345", "4180.23")]
    [InlineData("0.025477", "0.025477")]
    [InlineData("0.0000094652123", "0.00000946521")]
    [InlineData("143.80472716", "143.805")]
    [InlineData("1234567.89", "1234568")]
    [InlineData("1.5000", "1.5")]
    public void Rates_keep_six_significant_digits(string value, string rounded)
    {
        var result = RateQuotes.Round(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(rounded, result.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
