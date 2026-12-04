using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class BalanceAccountTests
{
    [Fact]
    public void A_cash_account_holds_its_currency_and_costs_in_it()
    {
        var wallet = Wallet();

        Assert.Equal(Try, wallet.HeldCurrency);
        Assert.Equal(Try, wallet.CostCurrency);
        Assert.True(wallet.Kind.IsBalance());
        Assert.True(wallet.Kind.HoldsCurrency());
        Assert.False(wallet.Kind.HasQuantity());
        Assert.False(wallet.Kind.IsValued());
        Assert.True(AssetKind.Home.IsValued());
        Assert.True(AssetKind.Investment.IsValued());
        Assert.False(AssetKind.Metal.IsValued());
    }

    [Fact]
    public void A_cash_or_bank_account_needs_a_currency_and_has_no_start()
    {
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Wallet", AssetKind.Cash, null, Try));
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Bank", AssetKind.BankAccount, Try, Usd));
        Assert.Throws<ArgumentException>(() =>
            new Asset(AssetId.New(), "Bank", AssetKind.BankAccount, Try, Try, new StartPosition(1, 100, D(2026, 1, 1))));
    }

    [Fact]
    public void Only_cash_and_bank_accounts_close_by_date()
    {
        var closed = Wallet() with { CloseDate = D(2026, 5, 31) };

        Assert.Equal(D(2026, 5, 31), closed.CloseDate);
        Assert.Throws<ArgumentException>(() => Gold() with { CloseDate = D(2026, 5, 31) });
    }

    [Fact]
    public void A_closed_cash_account_is_closed_on_its_close_date()
    {
        var position = AssetLedger.Position(State(Wallet() with { CloseDate = D(2026, 5, 31) }));

        Assert.True(position.IsClosed);
        Assert.Equal(D(2026, 5, 31), position.ClosedOn);
        Assert.Null(position.Start);
        Assert.False(AssetLedger.Position(State(Wallet())).IsClosed);
    }

    [Fact]
    public void A_cash_account_takes_no_trades_or_values_and_no_future_close()
    {
        var wallet = Wallet();

        Assert.Equal(AssetProblem.NotTraded, AssetLedger.Problem(State(wallet, Buy(wallet, D(2026, 1, 5), 1, 100)), Today));
        Assert.Equal(AssetProblem.NotTraded, AssetLedger.Problem(State(wallet, [], [Value(wallet, D(2026, 1, 5), 100)]), Today));
        Assert.Equal(AssetProblem.InFuture, AssetLedger.Problem(State(wallet with { CloseDate = Today.AddDays(1) }), Today));
        Assert.Null(AssetLedger.Problem(State(wallet), Today));
    }

    [Fact]
    public void Totals_add_the_balances_of_cash_and_bank_accounts()
    {
        var gold = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));

        var totals = AssetLedger.Totals([AssetLedger.Position(State(gold))], [TL(2500), Dollars(100)]);

        Assert.Equal([TL(62500), Dollars(100)], totals);
    }

    [Fact]
    public void A_cash_draft_needs_a_currency_and_ignores_the_start()
    {
        var draft = AssetDraft.New(Try) with { Name = "Wallet", Kind = AssetKind.Cash, StartValue = 5 };

        Assert.Contains(new AssetDraftError(AssetField.HeldCurrency, AssetProblem.Required), draft.Validate(Today));
        var ok = draft with { HeldCurrency = Usd };
        Assert.Empty(ok.Validate(Today));
        Assert.False(ok.HasStart);
        var asset = ok.ToAsset(AssetId.New());
        Assert.Equal(Usd, asset.HeldCurrency);
        Assert.Equal(Usd, asset.CostCurrency);
        Assert.Null(asset.Start);
    }
}
