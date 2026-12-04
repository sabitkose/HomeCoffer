using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class AssetRowsTests
{
    private static readonly BudgetYear Year = new(2026, 1);

    [Fact]
    public void Each_month_nets_its_purchases_and_sales()
    {
        var gold = Gold();
        var state = State(gold, Buy(gold, D(2026, 3, 5), 10, 20000), Sell(gold, D(2026, 3, 20), 2, 5000), Buy(gold, D(2026, 5, 5), 1, 2100));

        var row = Assert.Single(AssetRows.Build(Year, [state], Calendar));

        Assert.Equal(gold, row.Asset);
        Assert.Equal(CellStatus.Realized, row.Cells[2].Status);
        Assert.Equal(TL(-15000), row.Cells[2].Net);
        Assert.Equal(2, row.Cells[2].Trades.Count);
        Assert.Equal(TL(-2100), row.Cells[4].Net);
        Assert.Equal(CellStatus.Empty, row.Cells[0].Status);
        Assert.Equal(TL(0), row.Cells[0].Net);
        Assert.Empty(row.Cells[0].Trades);
        Assert.Equal(TL(-17100), row.AnnualTotal);
    }

    [Fact]
    public void Accounts_without_a_trade_in_the_year_have_no_row()
    {
        var started = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));
        var lastYear = Gold();

        var rows = AssetRows.Build(Year, [State(started), State(lastYear, Buy(lastYear, D(2025, 5, 5), 1, 2000))], Calendar);

        Assert.Empty(rows);
    }

    [Fact]
    public void A_closed_account_keeps_its_row_in_the_year_it_was_traded()
    {
        var gold = Gold();
        var state = State(gold, Buy(gold, D(2026, 1, 5), 1, 2000), Sell(gold, D(2026, 2, 5), 1, 2100));

        var row = Assert.Single(AssetRows.Build(Year, [state], Calendar));

        Assert.Equal(TL(-2000), row.Cells[0].Net);
        Assert.Equal(TL(2100), row.Cells[1].Net);
        Assert.Equal(TL(100), row.AnnualTotal);
    }

    [Fact]
    public void Rows_keep_the_given_order()
    {
        var gold = Gold();
        var car = Car();

        var rows = AssetRows.Build(Year,
            [State(car, Buy(car, D(2026, 4, 1), 1, 400000)), State(gold, Buy(gold, D(2026, 1, 5), 1, 2000))], Calendar);

        Assert.Equal(["Car", "Gold"], rows.Select(r => r.Asset.Name));
    }
}
