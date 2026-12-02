using HomeCoffer.Domain.Monetary;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;

namespace HomeCoffer.Domain.Tests.Monetary;

public class MoneyTests
{
    private static readonly Currency Try = Currency.Parse("TRY");
    private static readonly Currency Usd = Currency.Parse("USD");

    [Fact]
    public void Adding_and_subtracting_in_the_same_currency_works()
    {
        var a = new MoneyValue(900m, Try);
        var b = new MoneyValue(950m, Try);

        Assert.Equal(new MoneyValue(1850m, Try), a + b);
        Assert.Equal(new MoneyValue(50m, Try), b - a);
        Assert.Equal(new MoneyValue(-900m, Try), -a);
    }

    [Fact]
    public void Mixing_currencies_is_not_allowed_because_payment_tracking_never_converts()
    {
        var rent = new MoneyValue(17000m, Try);
        var netflix = new MoneyValue(15m, Usd);

        Assert.Throws<InvalidOperationException>(() => rent + netflix);
        Assert.Throws<InvalidOperationException>(() => rent - netflix);
        Assert.Throws<InvalidOperationException>(() => rent.CompareTo(netflix));
    }

    [Fact]
    public void Zero_is_zero_in_the_given_currency()
    {
        Assert.Equal(new MoneyValue(0m, Usd), MoneyValue.Zero(Usd));
        Assert.True(MoneyValue.Zero(Usd).IsZero);
    }

    [Fact]
    public void Money_compares_by_amount_within_a_currency()
    {
        var planned = new MoneyValue(900m, Try);
        var actual = new MoneyValue(950m, Try);

        Assert.True(actual > planned);
        Assert.True(planned < actual);
        Assert.True(planned <= new MoneyValue(900m, Try));
    }

    [Fact]
    public void Sum_adds_amounts_and_needs_a_currency_for_an_empty_sequence()
    {
        var items = new[] { new MoneyValue(1200m, Try), new MoneyValue(2300m, Try), new MoneyValue(-200m, Try) };

        Assert.Equal(new MoneyValue(3300m, Try), MoneyValue.Sum(items, Try));
        Assert.Equal(MoneyValue.Zero(Try), MoneyValue.Sum([], Try));
        Assert.Throws<InvalidOperationException>(() => MoneyValue.Sum([new MoneyValue(1m, Usd)], Try));
    }
}
