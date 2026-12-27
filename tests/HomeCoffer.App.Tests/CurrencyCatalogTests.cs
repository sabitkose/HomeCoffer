using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

public sealed class CurrencyCatalogTests
{
    private static readonly Currency Try = Currency.Parse("TRY");
    private static readonly Currency Usd = Currency.Parse("USD");
    private static readonly Currency Eur = Currency.Parse("EUR");

    [Fact]
    public void The_catalog_lists_common_currencies_once_with_names()
    {
        var codes = CurrencyCatalog.All.Select(o => o.Currency).ToArray();

        Assert.Contains(Try, codes);
        Assert.Contains(Usd, codes);
        Assert.Contains(Eur, codes);
        Assert.Equal(codes.Length, codes.Distinct().Count());
        Assert.All(CurrencyCatalog.All, o => Assert.False(string.IsNullOrWhiteSpace(o.Name)));
    }

    [Fact]
    public void Used_currencies_come_first_most_used_first()
    {
        var options = CurrencyCatalog.Options([Usd, Try, Try, Eur, Try, Usd]);

        Assert.Equal([Try, Usd, Eur], options.Take(3).Select(o => o.Currency));
        Assert.Equal(CurrencyCatalog.All.Count, options.Count);
    }

    [Fact]
    public void A_used_currency_missing_from_the_catalog_is_still_offered()
    {
        var old = Currency.Parse("XTS");

        Assert.Equal(old, CurrencyCatalog.Options([old])[0].Currency);
    }

    [Fact]
    public void The_default_is_the_most_used_currency() =>
        Assert.Equal(Try, CurrencyCatalog.DefaultFor([Usd, Try, Try]));

    [Fact]
    public void Find_accepts_the_display_text_or_a_bare_code()
    {
        var options = CurrencyCatalog.Options([]);
        var lira = options.Single(o => o.Currency == Try);

        Assert.Equal(lira, CurrencyCatalog.Find(options, lira.Display));
        Assert.Equal(lira, CurrencyCatalog.Find(options, " try "));
        Assert.Null(CurrencyCatalog.Find(options, "Turkish"));
        Assert.Null(CurrencyCatalog.Find(options, ""));
        Assert.Null(CurrencyCatalog.Find(options, null));
    }

    [Theory]
    [InlineData("tr-TR", "ABD doları")]
    [InlineData("en-US", "US Dollar")]
    public void Names_follow_the_interface_language(string culture, string name)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(name, CurrencyCatalog.Find(CurrencyCatalog.All, "USD")!.Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
