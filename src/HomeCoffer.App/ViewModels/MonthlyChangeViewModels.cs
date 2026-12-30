using HomeCoffer.App.Formatting;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>An amount with its arrow; "—" when it cannot be counted.</summary>
public sealed record ChangeCellViewModel(string Text, bool IsUp, bool IsDown)
{
    public static ChangeCellViewModel Of(decimal? amount, ValuationUnit unit, WeightUnit weight) => amount is not { } value
        ? new("—", false, false)
        : new((value > 0 ? "▲ " : value < 0 ? "▼ " : "") + SnapshotText.Amount(Math.Abs(value), unit, weight), value > 0, value < 0);
}

/// <summary>The monthly change card's place in the row of net worth cards.</summary>
public sealed record MonthlyChangeCardViewModel(DashboardViewModel Dashboard);

/// <summary>A row of the monthly change card: a month, or one snapshot inside it.</summary>
public sealed record MonthlyChangeRowViewModel(string Label, bool IsStep, ChangeCellViewModel Gross)
{
    public static IEnumerable<MonthlyChangeRowViewModel> Of(MonthLiquidChange month, ValuationUnit unit, WeightUnit weight)
    {
        yield return new(DisplayText.MonthLong(month.Month), false, ChangeCellViewModel.Of(month.Total, unit, weight));
        foreach (var step in month.Steps)
        {
            yield return new(DisplayText.Date(step.Date), true, ChangeCellViewModel.Of(step.Change, unit, weight));
        }
    }
}
