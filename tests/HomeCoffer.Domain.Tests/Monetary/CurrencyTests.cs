using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tests.Monetary;

public class CurrencyTests
{
    [Theory]
    [InlineData("TRY")]
    [InlineData("usd")]
    [InlineData(" eur ")]
    public void Parse_accepts_three_letter_codes_and_normalizes_to_upper_case(string input)
    {
        var currency = Currency.Parse(input);

        Assert.Equal(input.Trim().ToUpperInvariant(), currency.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TL")]
    [InlineData("EURO")]
    [InlineData("U$D")]
    [InlineData("ÜSD")]
    public void Parse_rejects_anything_but_three_ascii_letters(string input)
    {
        Assert.Throws<ArgumentException>(() => Currency.Parse(input));
    }

    [Fact]
    public void Currencies_with_the_same_code_are_equal()
    {
        Assert.Equal(Currency.Parse("try"), Currency.Parse("TRY"));
    }
}
