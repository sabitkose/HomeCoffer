using HomeCoffer.App.Formatting;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>An income, expense or difference total line of one currency.</summary>
public sealed record TotalRowViewModel(string Label, IReadOnlyList<TotalCellViewModel> Cells, Money Annual, bool IsDifference)
{
    public string AnnualText => DisplayText.Amount(Annual);

    public static TotalRowViewModel Create(string labelFormat, Currency currency, IReadOnlyList<CurrencyTotals> months, CurrencyTotals year,
        Func<CurrencyTotals, Money> main, Func<CurrencyTotals, Money> now, Func<CurrencyTotals, bool> hasPotential, bool isDifference = false)
    {
        var cells = months.Select(t => new TotalCellViewModel(
            main(t),
            DisplayText.Amount(main(t)),
            DisplayText.Format(Resources.Strings.Total_Now, DisplayText.Amount(now(t))),
            hasPotential(t),
            isDifference && main(t).Amount < 0)).ToArray();
        return new TotalRowViewModel(DisplayText.Format(labelFormat, currency.Code), cells, main(year), isDifference);
    }
}

/// <summary>A total cell. With potential amounts the main figure includes them and <see cref="NowText"/> shows today's figure.</summary>
public sealed record TotalCellViewModel(Money Value, string Text, string NowText, bool HasPotential, bool IsNegative);
