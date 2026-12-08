using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class AssetDraftTests
{
    private static AssetDraftError Error(AssetField field, AssetProblem problem) => new(field, problem);

    [Fact]
    public void A_name_is_required()
    {
        Assert.Equal([Error(AssetField.Name, AssetProblem.Required)], AssetDraft.New(Try).Validate(Today));
    }

    [Fact]
    public void A_currency_asset_needs_its_held_currency()
    {
        var draft = AssetDraft.New(Try) with { Name = "Dollar account", Kind = AssetKind.Currency };

        Assert.Equal([Error(AssetField.HeldCurrency, AssetProblem.Required)], draft.Validate(Today));
        Assert.Empty((draft with { HeldCurrency = Usd }).Validate(Today));
    }

    [Fact]
    public void A_start_position_is_all_or_nothing()
    {
        var draft = AssetDraft.New(Try) with { Name = "Gold", Kind = AssetKind.Metal };

        Assert.False(draft.HasStart);
        Assert.Empty(draft.Validate(Today));
        Assert.Equal([Error(AssetField.StartQuantity, AssetProblem.Required), Error(AssetField.StartDate, AssetProblem.Required)],
            (draft with { StartValue = 60000 }).Validate(Today));
    }

    [Fact]
    public void Start_values_are_checked()
    {
        var draft = AssetDraft.New(Try) with { Name = "Gold", StartQuantity = 0, StartValue = -1, StartDate = D(2026, 6, 11) };

        Assert.Equal(
            [
                Error(AssetField.StartQuantity, AssetProblem.MustBePositive),
                Error(AssetField.StartValue, AssetProblem.Negative),
                Error(AssetField.StartDate, AssetProblem.InFuture),
            ],
            draft.Validate(Today));
    }

    [Fact]
    public void A_home_start_needs_no_quantity()
    {
        var draft = AssetDraft.New(Try) with { Name = "Flat", Kind = AssetKind.Home, StartQuantity = 3, StartValue = 6500000, StartDate = D(2025, 1, 1) };

        Assert.Empty(draft.Validate(Today));
        Assert.Equal(new StartPosition(1, 6500000, D(2025, 1, 1)), draft.ToAsset(AssetId.New()).Start);
    }

    [Fact]
    public void The_held_currency_is_kept_only_for_currency_assets()
    {
        var id = AssetId.New();
        var draft = AssetDraft.New(Try) with { Name = " Gold ", Kind = AssetKind.Metal, HeldCurrency = Usd, StartQuantity = 20, StartValue = 60000,
            StartDate = D(2025, 6, 1) };

        Assert.Equal(new Asset(id, "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1))), draft.ToAsset(id));
        Assert.Throws<InvalidOperationException>(() => (draft with { Name = "" }).ToAsset(id));
    }

    [Fact]
    public void A_draft_from_an_asset_gives_the_asset_back()
    {
        var dollars = DollarAccount(new StartPosition(1200, 41400, D(2025, 3, 1)));

        Assert.Equal(dollars, AssetDraft.FromAsset(dollars).ToAsset(dollars.Id));
    }

    [Fact]
    public void Trades_need_a_quantity_an_amount_and_a_date_that_is_not_in_the_future()
    {
        Assert.Equal(
            [
                Error(AssetField.Quantity, AssetProblem.Required),
                Error(AssetField.Amount, AssetProblem.Required),
                Error(AssetField.Date, AssetProblem.Required),
            ],
            new TradeDraft { Kind = TradeKind.Buy }.Validate(Today));
        Assert.Equal(
            [
                Error(AssetField.Quantity, AssetProblem.MustBePositive),
                Error(AssetField.Amount, AssetProblem.MustBePositive),
                Error(AssetField.Date, AssetProblem.InFuture),
            ],
            new TradeDraft { Kind = TradeKind.Buy, Quantity = 0, Amount = -5, Date = D(2026, 6, 11) }.Validate(Today));
    }

    [Fact]
    public void A_car_trade_has_a_quantity_of_one_in_the_cost_currency()
    {
        var car = Car();
        var id = Guid.NewGuid();
        var draft = new TradeDraft { Kind = TradeKind.Sell, HasQuantity = false, Amount = 400000, Date = D(2026, 4, 1) };

        Assert.Empty(draft.Validate(Today));
        Assert.Equal(new AssetTrade(id, car.Id, TradeKind.Sell, D(2026, 4, 1), 1, TL(400000)), draft.ToTrade(id, car));
    }

    [Fact]
    public void A_value_can_be_zero_in_any_currency_but_not_negative()
    {
        var gold = Gold();
        var id = Guid.NewGuid();
        var draft = new ValueDraft { Amount = 0, Currency = Usd, Date = D(2026, 5, 1) };

        Assert.Empty(draft.Validate(Today));
        Assert.Equal(new AssetValue(id, gold.Id, D(2026, 5, 1), Dollars(0)), draft.ToValue(id, gold.Id));
        Assert.Equal([Error(AssetField.Amount, AssetProblem.Negative), Error(AssetField.Date, AssetProblem.Required)],
            new ValueDraft { Amount = -1, Currency = Try }.Validate(Today));
    }

    [Fact]
    public void The_refusal_carries_its_reason()
    {
        var refusal = new AssetRefusedException(AssetProblem.Oversold, "Too much.");

        Assert.Equal(AssetProblem.Oversold, refusal.Problem);
        Assert.Equal("Too much.", refusal.Message);
        Assert.IsAssignableFrom<InvalidOperationException>(refusal);
    }

    [Fact]
    public void Liquid_defaults_by_kind_and_the_draft_keeps_owner_and_choice()
    {
        var owner = new HomeCoffer.Domain.Family.FamilyMemberId(Guid.NewGuid());
        var home = AssetDraft.New(Try) with { Name = "Home", Kind = AssetKind.Home };
        var fund = AssetDraft.New(Try) with { Name = "Pension", Kind = AssetKind.Investment };

        Assert.False(home.ToAsset(AssetId.New()).IsLiquid);
        Assert.True(fund.ToAsset(AssetId.New()).IsLiquid);
        var locked = (fund with { IsLiquid = false, Owner = owner }).ToAsset(AssetId.New());
        Assert.False(locked.IsLiquid);
        Assert.Equal(owner, locked.Owner);
        Assert.Equal(locked, AssetDraft.FromAsset(locked).ToAsset(locked.Id));
    }
}
