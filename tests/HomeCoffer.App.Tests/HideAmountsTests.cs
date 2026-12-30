using HomeCoffer.App.Formatting;
using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

/// <summary>The switch is process-wide, so these tests run alone.</summary>
[CollectionDefinition(nameof(HideAmountsTests), DisableParallelization = true)]
public sealed class HideAmountsAlone;

[Collection(nameof(HideAmountsTests))]
public sealed class HideAmountsTests : EditorFixture
{
    protected override void Dispose(bool disposing)
    {
        DisplayText.HideAmounts = false;
        base.Dispose(disposing);
    }

    [Fact]
    public void Money_and_coin_amounts_are_masked_and_keep_their_unit_and_minus_sign()
    {
        DisplayText.HideAmounts = true;

        Assert.Equal("•••• TRY", DisplayText.AmountWithCurrency(new Money(17000, Lira)));
        Assert.Equal("-•••• TRY", DisplayText.AmountWithCurrency(new Money(-5, Lira)));
        Assert.Equal("•••• TRY", SnapshotText.Amount(40000, ValuationUnit.Of(Lira)));
    }

    [Fact]
    public void Exports_see_the_figures_and_the_screen_stays_hidden_afterwards()
    {
        DisplayText.HideAmounts = true;

        using (DisplayText.ShowAmounts())
        {
            Assert.DoesNotContain(DisplayText.Mask, DisplayText.AmountWithCurrency(new Money(17000, Lira)), StringComparison.Ordinal);
        }

        Assert.True(DisplayText.HideAmounts);
    }

    [Fact]
    public void The_switch_is_saved_and_read_back()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "device.json");
        var shell = new ShellViewModel(Store, Time, saveHideAmounts: hide => DeviceSettings.SaveHideAmounts(path, hide));

        shell.ToggleHideAmountsCommand.Execute(null);
        Assert.True(shell.AmountsHidden);
        Assert.True(DeviceSettings.LoadHideAmounts(path));

        shell.ToggleHideAmountsCommand.Execute(null);
        Assert.False(DeviceSettings.LoadHideAmounts(path));
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }
}
