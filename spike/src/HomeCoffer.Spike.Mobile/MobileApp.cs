using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

namespace HomeCoffer.Spike.Mobile;

/// <summary>Mobile app shell. Built in code so the heads need no XAML of their own.</summary>
public sealed class MobileApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://HomeCoffer.Spike.Mobile/"))
        {
            Source = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml"),
        });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        switch (ApplicationLifetime)
        {
            case IActivityApplicationLifetime activity: // Android
                activity.MainViewFactory = () => new MobileView();
                break;
            case ISingleViewApplicationLifetime single: // iOS
                single.MainView = new MobileView();
                break;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
