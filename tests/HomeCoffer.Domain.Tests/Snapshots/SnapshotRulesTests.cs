using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotRulesTests
{
    private static readonly StartPosition Twenty = new(20, 60000, D(2025, 6, 1));

    [Fact]
    public void Kinds_fall_into_subtotals()
    {
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.Cash));
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.BankAccount));
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.Currency));
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.Metal));
        Assert.Equal(Subtotal.Investments, SnapshotRules.SubtotalOf(AssetKind.Investment));
        Assert.Equal(Subtotal.Valuables, SnapshotRules.SubtotalOf(AssetKind.Home));
        Assert.Equal(Subtotal.Valuables, SnapshotRules.SubtotalOf(AssetKind.Car));
        Assert.Equal(Subtotal.Valuables, SnapshotRules.SubtotalOf(AssetKind.Other));
    }

    [Fact]
    public void A_figure_is_in_grams_of_gold_the_held_currency_or_its_own_currency()
    {
        var gold = Gold(Twenty);
        var dollars = DollarAccount();
        var car = Car();

        Assert.Equal(GoldGram, SnapshotRules.UnitOf(gold, new SnapshotAccountLine(gold.Id, 20)));
        Assert.Equal(ValuationUnit.Usd, SnapshotRules.UnitOf(dollars, new SnapshotAccountLine(dollars.Id, 100)));
        Assert.Equal(Lira, SnapshotRules.UnitOf(Wallet(), new SnapshotAccountLine(AssetId.New(), 100)));
        Assert.Equal(ValuationUnit.Usd, SnapshotRules.UnitOf(car, new SnapshotAccountLine(car.Id, 9000, Usd)));
    }

    [Fact]
    public void A_traded_account_is_counted_from_its_start_until_it_is_sold_off()
    {
        var gold = Gold(Twenty);
        var state = State(gold, Sell(gold, D(2026, 3, 1), 20, 70000));

        Assert.False(SnapshotRules.IsEligible(state, D(2025, 5, 31)));
        Assert.True(SnapshotRules.IsEligible(state, D(2025, 6, 1)));
        Assert.True(SnapshotRules.IsEligible(state, D(2026, 2, 28)));
        Assert.False(SnapshotRules.IsEligible(state, D(2026, 3, 1)));
        Assert.False(SnapshotRules.IsEligible(State(Gold()), D(2026, 3, 1)));
    }

    [Fact]
    public void A_cash_account_is_counted_until_its_close_date()
    {
        var closed = State(Wallet() with { CloseDate = D(2026, 5, 31) });

        Assert.True(SnapshotRules.IsEligible(State(Wallet()), D(2020, 1, 1)));
        Assert.True(SnapshotRules.IsEligible(closed, D(2026, 5, 30)));
        Assert.False(SnapshotRules.IsEligible(closed, D(2026, 5, 31)));
    }

    [Fact]
    public void The_quantity_on_a_date_counts_the_start_and_the_trades_until_then()
    {
        var gold = Gold(Twenty);
        var state = State(gold, Buy(gold, D(2026, 1, 5), 5, 17500));

        Assert.Equal(0m, SnapshotRules.QuantityOn(state, D(2025, 5, 31)));
        Assert.Equal(20m, SnapshotRules.QuantityOn(state, D(2026, 1, 4)));
        Assert.Equal(25m, SnapshotRules.QuantityOn(state, D(2026, 1, 5)));
    }

    [Fact]
    public void Shown_in_dollars_the_dialog_asks_the_main_currency_and_not_USD()
    {
        ValuationUnit[] units = [Lira, ValuationUnit.Usd, ValuationUnit.Btc];

        Assert.Equal([Lira, ValuationUnit.Btc], SnapshotRules.ShownUnits(Lira, units, [], RateDirection.InUsd));
        Assert.Equal(RateDirection.InUsd, RateDirections.DefaultFor(HomeCoffer.Domain.Monetary.Currency.Parse("GBP")));
        Assert.Equal(RateDirection.InMain, RateDirections.DefaultFor(HomeCoffer.Domain.Monetary.Currency.Parse("TRY")));
    }

    [Fact]
    public void The_dialog_asks_rates_for_every_unit_but_the_main_currency()
    {
        ValuationUnit[] units = [Lira, ValuationUnit.Usd, ValuationUnit.Parse("EUR"), GoldGram];
        ValuationUnit[] figures = [Lira, ValuationUnit.Parse("CHF")];

        Assert.Equal([ValuationUnit.Usd, ValuationUnit.Parse("EUR"), GoldGram, ValuationUnit.Parse("CHF")],
            SnapshotRules.ShownUnits(Lira, units, figures));
        Assert.Equal([Lira, ValuationUnit.Parse("EUR"), GoldGram, ValuationUnit.Parse("CHF")],
            SnapshotRules.ShownUnits(ValuationUnit.Usd, units, figures));
    }

    [Fact]
    public void The_figure_units_follow_the_accounts_and_the_lines()
    {
        var gold = Gold(Twenty);
        var car = Car();
        var assets = new Dictionary<AssetId, Asset> { [gold.Id] = gold, [car.Id] = car };

        var units = SnapshotRules.FigureUnits(assets,
            [new SnapshotAccountLine(gold.Id, 20), new SnapshotAccountLine(car.Id, 9000, Usd)], [Debt("Loan", 1000)]);

        Assert.Equal([GoldGram, ValuationUnit.Usd, Lira], units);
    }

    [Fact]
    public void Valued_figures_become_value_records_and_balances_come_from_the_latest_snapshot()
    {
        var car = Car();
        var wallet = Wallet();
        var first = Snap(D(2026, 1, 1), new SnapshotAccountLine(car.Id, 500000, Try), new SnapshotAccountLine(wallet.Id, 2000));
        var second = Snap(D(2026, 2, 1), new SnapshotAccountLine(wallet.Id, 3000));

        var values = SnapshotRules.ValuesOf(car, [first, second]).ToArray();
        var value = Assert.Single(values);
        Assert.Equal(first.Id.Value, value.Id);
        Assert.Equal(D(2026, 1, 1), value.Date);
        Assert.Equal(TL(500000), value.Amount);
        Assert.Empty(SnapshotRules.ValuesOf(wallet, [first, second]));
        Assert.Equal((TL(3000), D(2026, 2, 1)), SnapshotRules.LatestBalance(wallet, [first, second]));
        Assert.Null(SnapshotRules.LatestBalance(Bank(), [first, second]));
        Assert.Null(SnapshotRules.LatestBalance(car, [first, second]));
    }

    [Fact]
    public void A_metal_counted_off_its_trades_gets_a_warning()
    {
        var gold = Gold(Twenty);
        var dollars = DollarAccount(new StartPosition(100, 4000, D(2025, 1, 1)));
        var states = new Dictionary<AssetId, AssetState> { [gold.Id] = State(gold), [dollars.Id] = State(dollars) };

        var warnings = SnapshotRules.Warnings(D(2026, 1, 1), [new SnapshotAccountLine(gold.Id, 30), new SnapshotAccountLine(dollars.Id, 100)], states);

        Assert.Equal([new QuantityWarning(gold.Id, 30, 20)], warnings);
    }

    [Fact]
    public void Overdue_lines_have_no_source_and_receivables_are_personal()
    {
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, Guid.NewGuid(), null, TL(1)));
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, null, "Loan", TL(1)));
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.Card, Guid.NewGuid(), "Card", TL(1)));
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Loan", TL(-1)));
        var overdue = new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, TL(900));
        Assert.Equal((DebtSource.Overdue, (Guid?)null, Try), overdue.Key);
    }
}
