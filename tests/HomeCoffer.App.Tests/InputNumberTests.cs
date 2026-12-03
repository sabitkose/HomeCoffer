using System.Globalization;
using HomeCoffer.App.Formatting;

namespace HomeCoffer.App.Tests;

/// <summary>Typed numbers under Turkish and English settings: a group separator only counts in groups of three.</summary>
public sealed class InputNumberTests
{
    [Theory]
    [InlineData("tr-TR", "4,25", "4.25")]
    [InlineData("tr-TR", "12.000", "12000")]
    [InlineData("tr-TR", "1.234,50", "1234.50")]
    [InlineData("tr-TR", "1.234.567", "1234567")]
    [InlineData("tr-TR", "-1.500", "-1500")]
    [InlineData("tr-TR", " 250 ", "250")]
    [InlineData("en-US", "4.25", "4.25")]
    [InlineData("en-US", "12,000.5", "12000.5")]
    public void Valid_numbers_are_read(string culture, string text, string expected)
    {
        WithCulture(culture, () =>
        {
            Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), InputNumber.ParseDecimal(text, out var invalid));
            Assert.False(invalid);
        });
    }

    [Theory]
    [InlineData("tr-TR", "4.25")]
    [InlineData("tr-TR", "12.00")]
    [InlineData("tr-TR", "1.2345")]
    [InlineData("tr-TR", "1234.567")]
    [InlineData("tr-TR", ".500")]
    [InlineData("tr-TR", "1,5.000")]
    [InlineData("en-US", "4,25")]
    public void A_misplaced_group_separator_is_refused_with_a_decimal_hint(string culture, string text)
    {
        WithCulture(culture, () =>
        {
            Assert.Null(InputNumber.ParseDecimal(text, out var invalid));
            Assert.True(invalid);
            Assert.Contains(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, InputNumber.ErrorFor(text, "fallback"), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Other_invalid_text_keeps_the_fallback_message()
    {
        WithCulture("tr-TR", () =>
        {
            Assert.Null(InputNumber.ParseDecimal("abc", out var invalid));
            Assert.True(invalid);
            Assert.Equal("fallback", InputNumber.ErrorFor("abc", "fallback"));
        });
    }

    [Fact]
    public void Blank_is_empty_not_invalid()
    {
        Assert.Null(InputNumber.ParseDecimal("  ", out var invalid));
        Assert.False(invalid);
    }

    internal static void WithCulture(string name, Action action)
    {
        var (culture, ui) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
            action();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, ui);
        }
    }
}
