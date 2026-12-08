using HomeCoffer.App.Setup;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

public sealed class CountryCatalogTests
{
    [Fact]
    public void Every_country_is_listed_once_with_a_name()
    {
        var all = CountryCatalog.All();

        Assert.Equal(all.Count, all.Select(c => c.Code).Distinct().Count());
        Assert.All(all, c => Assert.False(string.IsNullOrWhiteSpace(c.Name)));
        Assert.Equal(Currency.Parse("TRY"), all.Single(c => c.Code == "TR").Currency);
        Assert.Equal(Currency.Parse("GBP"), all.Single(c => c.Code == "GB").Currency);
    }
}
