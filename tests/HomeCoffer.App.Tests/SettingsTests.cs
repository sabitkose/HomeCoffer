using System.Globalization;
using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class SettingsTests : EditorFixture
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hc-settings-{Guid.NewGuid():N}", "device.json");
    private int _reopened;

    private SettingsViewModel Open() => new(Store, _path, () => _reopened++);

    [Fact]
    public void Opening_the_screen_changes_nothing()
    {
        var settings = Open();

        Assert.Equal(0, _reopened);
        Assert.False(settings.IsPeriodChanged);
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void Periods_are_saved_only_after_confirming()
    {
        var settings = Open();
        settings.MonthStartDay = settings.MonthStartDays[24];

        Assert.True(settings.IsPeriodChanged);
        Assert.Equal(PeriodSettings.Default, Store.LoadPeriodSettings());

        settings.ApplyPeriodCommand.Execute(null);

        Assert.Equal(new PeriodSettings(25, 1), Store.LoadPeriodSettings());
        Assert.False(settings.IsPeriodChanged);
        Assert.Equal(1, _reopened);
    }

    [Fact]
    public void Region_and_opening_screen_are_kept_on_the_device()
    {
        var settings = Open();
        settings.Region = settings.Regions.First(r => r.Value == "GB");
        settings.StartScreen = settings.StartScreens.First(s => s.Value == StartScreen.Debts);

        Assert.Equal("GB", DeviceSettings.LoadRegion(_path));
        Assert.Equal(StartScreen.Debts, DeviceSettings.LoadStartScreen(_path));
        Assert.Equal(1, _reopened); // the opening screen needs no rebuild

        settings.Region = settings.Regions[0];
        Assert.Null(DeviceSettings.LoadRegion(_path));
    }

    [Fact]
    public void The_app_opens_on_the_chosen_screen()
    {
        using var shell = new ShellViewModel(Store, Time, start: StartScreen.PaymentTracking);

        Assert.True(shell.IsPaymentTrackingSelected);
    }

    [Theory]
    [InlineData("GB", "31/12/2026", "1,234.50", DayOfWeek.Monday)]
    [InlineData("DE", "31.12.2026", "1.234,50", DayOfWeek.Monday)]
    [InlineData("US", "12/31/2026", "1,234.50", DayOfWeek.Sunday)]
    public void A_region_sets_date_number_and_week_formats(string region, string date, string number, DayOfWeek first)
    {
        var culture = RegionFormats.Culture(region, "tr", CultureInfo.InvariantCulture);

        Assert.Equal(date, new DateOnly(2026, 12, 31).ToString("d", culture));
        Assert.Equal(number, 1234.5m.ToString("#,0.00", culture));
        Assert.Equal(first, culture.DateTimeFormat.FirstDayOfWeek);
        Assert.Equal("Aralık", culture.DateTimeFormat.GetMonthName(12)); // names follow the UI language
    }

    [Fact]
    public void Without_a_region_the_system_formats_stay()
    {
        Assert.Same(CultureInfo.InvariantCulture, RegionFormats.Culture(null, "en", CultureInfo.InvariantCulture));
    }
}
