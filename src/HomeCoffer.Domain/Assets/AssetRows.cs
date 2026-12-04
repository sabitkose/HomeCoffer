using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Assets;

/// <summary>One month of an account's movements row: purchases negative, sales positive. Never planned, never in the totals.</summary>
public sealed record AssetMovementCell(CellStatus Status, Money Net, IReadOnlyList<AssetTrade> Trades);

public sealed record AssetMovementRow(AssetState State, IReadOnlyList<AssetMovementCell> Cells, Money AnnualTotal)
{
    public Asset Asset => State.Asset;
}

public static class AssetRows
{
    /// <summary>The movements rows of a budget year: one per account with a trade in it (closed accounts too), in the given order.</summary>
    public static IReadOnlyList<AssetMovementRow> Build(BudgetYear year, IReadOnlyList<AssetState> states, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(calendar);
        var rows = new List<AssetMovementRow>();
        foreach (var state in states)
        {
            var cells = year.Months.Select(month => Cell(state, month, calendar)).ToArray();
            if (cells.Any(c => c.Status != CellStatus.Empty))
            {
                rows.Add(new AssetMovementRow(state, cells, Money.Sum(cells.Select(c => c.Net), state.Asset.CostCurrency)));
            }
        }

        return rows;
    }

    private static AssetMovementCell Cell(AssetState state, BudgetMonth month, PeriodCalendar calendar)
    {
        var trades = state.Trades.Where(t => calendar.MonthOf(t.Date) == month).ToArray();
        var net = Money.Sum(trades.Select(t => t.Kind == TradeKind.Sell ? t.Amount : -t.Amount), state.Asset.CostCurrency);
        return new AssetMovementCell(trades.Length > 0 ? CellStatus.Realized : CellStatus.Empty, net, trades);
    }
}
