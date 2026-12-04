using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class AssetLedgerTests
{
    [Fact]
    public void The_average_cost_follows_every_purchase()
    {
        var gold = Gold();

        var position = AssetLedger.Position(State(gold, Buy(gold, D(2026, 1, 5), 10, 20000), Buy(gold, D(2026, 3, 5), 10, 24000)));

        Assert.Equal(20m, position.Quantity);
        Assert.Equal(TL(44000), position.Cost);
        Assert.Equal(TL(2200), position.AverageCost);
        Assert.False(position.HasSale);
        Assert.Equal(D(2026, 1, 5), position.Start);
        Assert.False(position.IsClosed);
    }

    [Fact]
    public void A_partial_sale_keeps_the_average_and_realizes_the_difference()
    {
        var gold = Gold();

        var position = AssetLedger.Position(State(gold,
            Buy(gold, D(2026, 1, 5), 10, 20000), Buy(gold, D(2026, 3, 5), 10, 24000), Sell(gold, D(2026, 4, 1), 5, 13000)));

        Assert.Equal(15m, position.Quantity);
        Assert.Equal(TL(33000), position.Cost);
        Assert.Equal(TL(2200), position.AverageCost);
        Assert.Equal(TL(2000), position.Realized);
        Assert.True(position.HasSale);
        Assert.False(position.IsClosed);
    }

    [Fact]
    public void The_start_position_counts_as_a_purchase()
    {
        var gold = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));

        var position = AssetLedger.Position(State(gold, Buy(gold, D(2026, 1, 5), 5, 17500)));

        Assert.Equal(25m, position.Quantity);
        Assert.Equal(TL(77500), position.Cost);
        Assert.Equal(TL(3100), position.AverageCost);
        Assert.Equal(D(2025, 6, 1), position.Start);
    }

    [Fact]
    public void Selling_everything_closes_the_account()
    {
        var gold = Gold();

        var position = AssetLedger.Position(State(gold, Buy(gold, D(2026, 1, 5), 10, 20000), Sell(gold, D(2026, 3, 1), 10, 25000)));

        Assert.True(position.IsClosed);
        Assert.Equal(D(2026, 3, 1), position.ClosedOn);
        Assert.Equal(0m, position.Quantity);
        Assert.Equal(TL(0), position.Cost);
        Assert.Null(position.AverageCost);
        Assert.Equal(TL(5000), position.Realized);
        Assert.Null(position.Unrealized);
    }

    [Fact]
    public void The_latest_value_is_the_current_value_and_gives_the_unrealized_result()
    {
        var gold = Gold();

        var position = AssetLedger.Position(State(gold, [Buy(gold, D(2026, 1, 5), 10, 20000)],
            [Value(gold, D(2026, 5, 1), 23000), Value(gold, D(2026, 2, 1), 21000)]));

        Assert.Equal(TL(23000), position.CurrentValue!.Amount);
        Assert.Equal(TL(3000), position.Unrealized);
        Assert.Equal(TL(23000), position.Worth);
    }

    [Fact]
    public void A_value_in_another_currency_has_no_unrealized_result()
    {
        var gold = Gold();

        var position = AssetLedger.Position(State(gold, [Buy(gold, D(2026, 1, 5), 10, 20000)], [Value(gold, D(2026, 5, 1), 700, Usd)]));

        Assert.Null(position.Unrealized);
        Assert.Equal(Dollars(700), position.Worth);
    }

    [Fact]
    public void Without_a_value_the_worth_is_the_remaining_cost()
    {
        var gold = Gold();

        var position = AssetLedger.Position(State(gold, Buy(gold, D(2026, 1, 5), 10, 20000)));

        Assert.Null(position.CurrentValue);
        Assert.Equal(TL(20000), position.Worth);
    }

    [Fact]
    public void Totals_add_the_open_accounts_per_currency()
    {
        var gold = Gold();
        var car = Car(new StartPosition(1, 500000, D(2025, 1, 1)));
        var dollars = DollarAccount();
        var sold = Gold();
        var empty = Gold();
        var positions = new[]
        {
            AssetLedger.Position(State(gold, [Buy(gold, D(2026, 1, 5), 10, 20000)], [Value(gold, D(2026, 5, 1), 23000)])),
            AssetLedger.Position(State(car)),
            AssetLedger.Position(State(dollars, [Buy(dollars, D(2026, 2, 1), 1200, 41400)], [Value(dollars, D(2026, 5, 1), 1200, Usd)])),
            AssetLedger.Position(State(sold, Buy(sold, D(2026, 1, 5), 1, 2000), Sell(sold, D(2026, 2, 5), 1, 2100))),
            AssetLedger.Position(State(empty)),
        };

        Assert.Equal([TL(523000), Dollars(1200)], AssetLedger.Totals(positions));
    }

    [Fact]
    public void A_valid_history_has_no_problem()
    {
        var gold = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));

        var state = State(gold, [Buy(gold, D(2026, 1, 5), 5, 17500), Sell(gold, D(2026, 3, 1), 25, 90000)], [Value(gold, D(2026, 3, 1), 90000)]);

        Assert.Null(AssetLedger.Problem(state, Today));
    }

    [Fact]
    public void A_date_after_today_is_refused()
    {
        var gold = Gold();

        Assert.Equal(AssetProblem.InFuture, AssetLedger.Problem(State(gold, Buy(gold, D(2026, 6, 11), 1, 100)), Today));
        Assert.Equal(AssetProblem.InFuture, AssetLedger.Problem(State(Gold(new StartPosition(1, 100, D(2026, 6, 11)))), Today));
    }

    [Fact]
    public void Nothing_comes_before_the_start()
    {
        var started = Gold(new StartPosition(20, 60000, D(2026, 2, 1)));
        var bought = Gold();

        Assert.Equal(AssetProblem.BeforeStart, AssetLedger.Problem(State(started, Buy(started, D(2026, 1, 5), 1, 100)), Today));
        Assert.Equal(AssetProblem.BeforeStart,
            AssetLedger.Problem(State(bought, [Buy(bought, D(2026, 3, 5), 1, 100)], [Value(bought, D(2026, 2, 1), 100)]), Today));
    }

    [Fact]
    public void A_value_needs_a_purchase_or_a_start()
    {
        var gold = Gold();

        Assert.Equal(AssetProblem.NoHoldings, AssetLedger.Problem(State(gold, [], [Value(gold, D(2026, 2, 1), 100)]), Today));
        Assert.Null(AssetLedger.Problem(State(gold), Today));
    }

    [Fact]
    public void A_sale_above_the_quantity_held_is_refused()
    {
        var gold = Gold();

        Assert.Equal(AssetProblem.Oversold,
            AssetLedger.Problem(State(gold, Buy(gold, D(2026, 1, 5), 10, 20000), Sell(gold, D(2026, 2, 5), 11, 25000)), Today));
    }

    [Fact]
    public void On_the_same_date_purchases_come_before_sales()
    {
        var gold = Gold();

        var state = State(gold, Sell(gold, D(2026, 2, 5), 5, 11000), Buy(gold, D(2026, 2, 5), 5, 10000));

        Assert.Equal([TradeKind.Buy, TradeKind.Sell], state.Trades.Select(t => t.Kind));
        Assert.Null(AssetLedger.Problem(state, Today));
        Assert.Equal(D(2026, 2, 5), AssetLedger.Position(state).ClosedOn);
    }

    [Fact]
    public void A_home_car_or_other_asset_is_bought_once()
    {
        var car = Car();
        var started = Car(new StartPosition(1, 500000, D(2025, 1, 1)));

        Assert.Equal(AssetProblem.AlreadyHeld,
            AssetLedger.Problem(State(car, Buy(car, D(2026, 1, 5), 1, 400000), Buy(car, D(2026, 2, 5), 1, 410000)), Today));
        Assert.Equal(AssetProblem.AlreadyHeld, AssetLedger.Problem(State(started, Buy(started, D(2026, 1, 5), 1, 400000)), Today));
    }

    [Fact]
    public void Nothing_follows_a_full_sale()
    {
        var gold = Gold();
        AssetTrade[] sold = [Buy(gold, D(2026, 1, 5), 10, 20000), Sell(gold, D(2026, 3, 1), 10, 25000)];

        Assert.Equal(AssetProblem.AfterClose, AssetLedger.Problem(State(gold, [.. sold, Buy(gold, D(2026, 4, 1), 1, 2000)], []), Today));
        Assert.Equal(AssetProblem.AfterClose, AssetLedger.Problem(State(gold, sold, [Value(gold, D(2026, 4, 1), 0)]), Today));
        Assert.Null(AssetLedger.Problem(State(gold, sold, [Value(gold, D(2026, 3, 1), 0)]), Today));
    }

    [Fact]
    public void Rows_of_other_accounts_are_ignored_and_amounts_must_be_in_the_cost_currency()
    {
        var gold = Gold();
        var other = Gold();
        var car = Car();

        var state = AssetState.Of(gold, [Buy(gold, D(2026, 1, 5), 1, 100), Buy(other, D(2026, 1, 5), 1, 100)], [Value(other, D(2026, 2, 1), 5)]);

        Assert.Single(state.Trades);
        Assert.Empty(state.Values);
        Assert.True(state.HasTrades);
        Assert.Throws<ArgumentException>(() => AssetState.Of(gold,
            [new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2026, 1, 5), 1, Dollars(100))], []));
        Assert.Throws<ArgumentException>(() => AssetState.Of(car, [Buy(car, D(2026, 1, 5), 2, 100)], []));
    }
}
