using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using System.Globalization;
using HomeCoffer.App.Setup;
using HomeCoffer.App.Theming;
using HomeCoffer.App.Views;

namespace HomeCoffer.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        AppTheme.Apply(DeviceSettings.LoadTheme(DeviceSettings.DefaultPath), DeviceSettings.LoadColorBlind(DeviceSettings.DefaultPath));
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var language = DeviceSettings.LoadLanguage(DeviceSettings.DefaultPath)
                ?? DeviceSettings.DefaultLanguage(CultureInfo.CurrentUICulture);
            DeviceSettings.ApplyFormats(DeviceSettings.LoadRegion(DeviceSettings.DefaultPath), language);
            DeviceSettings.Apply(language);
            desktop.MainWindow = new MainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
