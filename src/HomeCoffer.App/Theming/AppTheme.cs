using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using HomeCoffer.App.Setup;

namespace HomeCoffer.App.Theming;

/// <summary>Puts <see cref="ThemePalette"/> into the application's resources and switches the theme.</summary>
public static class AppTheme
{
    /// <summary>High contrast is a dark theme to the built-in controls, with the app's own colours on top.</summary>
    public static ThemeVariant HighContrast { get; } = new("HighContrast", ThemeVariant.Dark);

    /// <summary>True while the colour-blind palette is on.</summary>
    public static bool ColorBlind { get; private set; }

    /// <summary>Raised after <see cref="Apply"/>, for what draws its own colours.</summary>
    public static event EventHandler? Changed;

    public static ThemeLook Look(ThemeVariant variant) =>
        variant == HighContrast ? ThemeLook.HighContrast : variant == ThemeVariant.Dark ? ThemeLook.Dark : ThemeLook.Light;

    /// <summary>Shows <paramref name="theme"/> from now on; does nothing without a running application (tests).</summary>
    public static void Apply(ThemeChoice theme, bool colorBlind)
    {
        ColorBlind = colorBlind;
        if (Application.Current is not { } app)
        {
            return;
        }

        Fill(app, ThemeVariant.Light);
        Fill(app, ThemeVariant.Dark);
        Fill(app, HighContrast);
        OutlineControls(app);
        app.RequestedThemeVariant = theme switch
        {
            ThemeChoice.Light => ThemeVariant.Light,
            ThemeChoice.Dark => ThemeVariant.Dark,
            ThemeChoice.HighContrast => HighContrast,
            _ => ThemeVariant.Default,
        };
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>The built-in buttons and inputs have faint or no outlines; high contrast draws them in white.</summary>
    private static void OutlineControls(Application app)
    {
        var resources = (ResourceDictionary)app.Resources.ThemeDictionaries[HighContrast];
        foreach (var key in new[] { "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ComboBoxBorderBrush", "TextControlBorderBrush" })
        {
            resources[key] = new SolidColorBrush(Colors.White);
        }
    }

    private static void Fill(Application app, ThemeVariant variant)
    {
        if (!app.Resources.ThemeDictionaries.TryGetValue(variant, out var provider))
        {
            provider = new ResourceDictionary();
            app.Resources.ThemeDictionaries[variant] = provider;
        }

        var resources = (ResourceDictionary)provider;
        foreach (var name in ThemePalette.Colors.Keys)
        {
            var color = Color.Parse(ThemePalette.Hex(name, Look(variant), ColorBlind));
            // Changing a brush in place repaints everything that already uses it.
            if (resources.TryGetValue(name + "Brush", out var existing) && existing is SolidColorBrush brush)
            {
                brush.Color = color;
            }
            else
            {
                resources[name + "Brush"] = new SolidColorBrush(color);
            }
        }
    }
}
