using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using System.Globalization;
using HomeCoffer.App.Setup;
using HomeCoffer.App.Views;

namespace HomeCoffer.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            DeviceSettings.Apply(DeviceSettings.LoadLanguage(DeviceSettings.DefaultPath)
                ?? DeviceSettings.DefaultLanguage(CultureInfo.CurrentUICulture));
            desktop.MainWindow = new MainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
