using Avalonia;
using Avalonia.iOS;
using Foundation;

namespace HomeCoffer.Spike.Mobile.iOS;

[Register("AppDelegate")]
#pragma warning disable CA1711 // UIKit requires the "Delegate" suffix by convention.
public sealed partial class AppDelegate : AvaloniaAppDelegate<MobileApp>
#pragma warning restore CA1711
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
