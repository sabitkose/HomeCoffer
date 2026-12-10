using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Platform.Linux;
using HomeCoffer.Platform.Startup;

namespace HomeCoffer.App.Tests;

public sealed class AutostartTests : EditorFixture
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"hc-autostart-{Guid.NewGuid():N}");

    [Fact]
    public void The_xdg_entry_starts_the_app_minimized_and_is_removed_again()
    {
        var autostart = new XdgAutostart("/opt/Home Coffer/50%/HomeCoffer", _folder);
        var entry = Path.Combine(_folder, "autostart", "homecoffer.desktop");

        autostart.Apply(true);
        Assert.Contains("Exec=\"/opt/Home Coffer/50%%/HomeCoffer\" --minimized\n", File.ReadAllText(entry), StringComparison.Ordinal);

        autostart.Apply(false);
        Assert.False(File.Exists(entry));
    }

    [Fact]
    public void Starting_at_login_is_on_until_switched_off_in_settings()
    {
        var path = Path.Combine(_folder, "device.json");
        var autostart = new FakeAutostart();
        var settings = new SettingsViewModel(Store, path, () => { }, autostart);
        Assert.True(settings.StartAtLogin);

        settings.StartAtLogin = false;

        Assert.False(DeviceSettings.LoadStartAtLogin(path));
        Assert.Equal([false], autostart.Applied);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        base.Dispose(disposing);
    }

    private sealed class FakeAutostart : IAutostart
    {
        public List<bool> Applied { get; } = [];

        public void Apply(bool enabled) => Applied.Add(enabled);
    }
}
