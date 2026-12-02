using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace HomeCoffer.Spike.Mobile.Android;

[Activity(
    Label = "HomeCoffer spike",
    Theme = "@style/SpikeTheme",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
}
