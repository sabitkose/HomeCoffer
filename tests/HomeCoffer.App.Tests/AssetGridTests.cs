using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class AssetGridTests : EditorFixture
{
    private readonly Asset _gold = new(AssetId.New(), "Gold", AssetKind.Metal, null, Currency.Parse("TRY"),
        new StartPosition(20, 60000, new DateOnly(2025, 6, 1)));

    private readonly AssetTrade _purchase;
    private readonly AssetTrade _sale;

    public AssetGridTests()
    {
        Store.AddAsset(_gold);
        _purchase = new AssetTrade(Guid.NewGuid(), _gold.Id, TradeKind.Buy, new DateOnly(2026, 3, 5), 10, new Money(20000, Try));
        _sale = new AssetTrade(Guid.NewGuid(), _gold.Id, TradeKind.Sell, new DateOnly(2026, 3, 20), 2, new Money(5000, Try));
        Store.AddTrade(_purchase);
        Store.AddTrade(_sale);
    }

    [Fact]
    public void Quantities_keep_every_significant_decimal()
    {
        var separator = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        var group = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator;

        Assert.Equal($"0{separator}00012345", AssetText.Number(0.00012345m));
        Assert.Equal($"1{group}234{separator}5", AssetText.Number(1234.5m));
        Assert.Equal($"1{group}200", AssetText.Number(1200m));
    }

    [Fact]
    public void A_tip_only_cell_is_not_interactive()
    {
        Screen.Rebuild();

        var march = GoldRow(Screen).Cells.Single(c => c.Tip is not null);

        Assert.True(march.IsTipOnly);
        Assert.False(march.IsInteractive);
    }

    private static LineRowViewModel GoldRow(PaymentTrackingViewModel screen) =>
        screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Gold");

    [Fact]
    public void An_asset_with_trades_gets_a_row_after_the_loan_movements()
    {
        Screen.Rebuild();

        var rows = Screen.Rows.ToList();
        var subheading = rows.IndexOf(new SubheadingRowViewModel(Strings.Section_AssetMovements));
        Assert.True(subheading > rows.FindIndex(r => r is NoteSectionRowViewModel n && n.Title == Strings.Section_Movements));
        var row = GoldRow(Screen);
        Assert.Equal(subheading + 1, rows.IndexOf(row));
        Assert.Equal($"{Strings.AssetKind_Metal} · TRY", row.Subtitle);
        Assert.Equal(DisplayText.Amount(new Money(-15000, Try)), row.AnnualText);
    }

    [Fact]
    public void A_month_cell_shows_the_net_with_its_trades_in_the_tooltip()
    {
        Screen.Rebuild();

        var march = GoldRow(Screen).Cells[2];
        Assert.Equal(DisplayText.Amount(new Money(-15000, Try)), march.Text);
        Assert.True(march.IsRealized);
        Assert.False(march.IsInteractive);
        Assert.Null(march.OpenCommand);
        Assert.Null(march.QuickRealizeCommand);
        Assert.True(march.IsHoverable);
        Assert.Equal($"{AssetText.Trade(_gold, _purchase)}\n{AssetText.Trade(_gold, _sale)}", march.Tip);
        Assert.Contains(AssetText.Trade(_gold, _sale), march.AutomationName, StringComparison.Ordinal);

        var january = GoldRow(Screen).Cells[0];
        Assert.Equal("", january.Text);
        Assert.Null(january.Tip);
        Assert.False(january.IsHoverable);
    }

    [Fact]
    public void The_row_header_switches_to_the_assets_screen()
    {
        var shown = false;
        var screen = new PaymentTrackingViewModel(Store, Time, showAssets: () => shown = true);

        GoldRow(screen).EditCommand!.Execute(null);

        Assert.True(shown);
        Assert.Equal(DisplayText.Format(Strings.Row_OpenAsset, "Gold"), GoldRow(screen).EditLabel);
    }

    [Fact]
    public void An_asset_without_trades_in_the_year_has_no_row()
    {
        Screen.SelectedYear = new BudgetYear(2027, 1);

        Assert.DoesNotContain(new SubheadingRowViewModel(Strings.Section_AssetMovements), Screen.Rows);
        Assert.DoesNotContain(Screen.Rows, r => r is NoteSectionRowViewModel n && n.Title == Strings.Section_Movements);
    }

    [Fact]
    public void Asset_text_names_quantities_by_kind()
    {
        var dollars = new Asset(AssetId.New(), "Dollars", AssetKind.Currency, Usd, Try);
        var fund = new Asset(AssetId.New(), "Fund", AssetKind.Investment, null, Try);
        var car = new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try);
        var carSale = new AssetTrade(Guid.NewGuid(), car.Id, TradeKind.Sell, new DateOnly(2026, 4, 1), 1, new Money(400000, Try));

        Assert.Equal(DisplayText.Format(Strings.Asset_Weight, AssetText.Number(30.5m), Strings.Weight_Gram), AssetText.Quantity(_gold, 30.5m));
        Assert.Equal($"{AssetText.Number(1200)} USD", AssetText.Quantity(dollars, 1200));
        Assert.Equal(DisplayText.Format(Strings.Asset_Units, AssetText.Number(150)), AssetText.Quantity(fund, 150));
        Assert.Equal(
            $"{DisplayText.Date(new DateOnly(2026, 4, 1))} · {Strings.Trade_Sell} · {DisplayText.AmountWithCurrency(new Money(400000, Try))}",
            AssetText.Trade(car, carSale));
        Assert.Equal("+" + DisplayText.AmountWithCurrency(new Money(3000, Try)), AssetText.WithSign(new Money(3000, Try)));
        Assert.Equal(DisplayText.AmountWithCurrency(new Money(-3000, Try)), AssetText.WithSign(new Money(-3000, Try)));
        Assert.Equal(Strings.AssetGroup_HomeAndCar, AssetText.Group(AssetKind.Home));
        Assert.Equal(Strings.AssetGroup_HomeAndCar, AssetText.Group(AssetKind.Car));
    }
}
