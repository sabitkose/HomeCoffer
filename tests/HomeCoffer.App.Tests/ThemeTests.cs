using System.Globalization;
using System.Text.RegularExpressions;
using HomeCoffer.App.Setup;
using HomeCoffer.App.Theming;

namespace HomeCoffer.App.Tests;

public sealed partial class ThemeTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"homecoffer-theme-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Theme_follows_the_system_until_one_is_saved()
    {
        Assert.Equal(ThemeChoice.System, DeviceSettings.LoadTheme(_path));
        Assert.False(DeviceSettings.LoadColorBlind(_path));

        DeviceSettings.SaveTheme(_path, ThemeChoice.HighContrast);
        DeviceSettings.SaveColorBlind(_path, true);

        Assert.Equal(ThemeChoice.HighContrast, DeviceSettings.LoadTheme(_path));
        Assert.True(DeviceSettings.LoadColorBlind(_path));

        DeviceSettings.SaveColorBlind(_path, false);
        Assert.False(DeviceSettings.LoadColorBlind(_path));
    }

    private static readonly string[] OnPage = ["Text", "TextBody", "TextLabel", "TextMuted", "Accent", "Danger", "Success", "Warning"];

    /// <summary>Text on its background stays readable in every look, with either palette (WCAG contrast).</summary>
    [Theory]
    [MemberData(nameof(Looks))]
    public void Text_is_readable_on_its_background(ThemeLook look, bool colorBlind)
    {
        (string Text, string Background)[] pairs =
        [
            .. OnPage.SelectMany(text => new[] { (text, "Surface"), (text, "AppBackground") }),
            ("TextHint", "Surface"), ("OnFill", "AccentFill"), ("OnFill", "DangerFill"), ("OnFill", "SuccessFill"), ("OnFill", "PotentialFill"),
            ("InfoText", "InfoBackground"), ("OkText", "OkBackground"), ("ErrorText", "ErrorBackground"), ("WarnText", "WarnBackground"),
            ("NoticeText", "NoticeBackground"), ("PlannedText", "PlannedBackground"), ("RealizedText", "RealizedBackground"),
            ("OverdueText", "OverdueBackground"),
        ];
        var minimum = look == ThemeLook.HighContrast ? 7 : 4.5;

        var failures = pairs
            .Select(p => (p.Text, p.Background, Ratio: Contrast(ThemePalette.Hex(p.Text, look, colorBlind), ThemePalette.Hex(p.Background, look, colorBlind))))
            .Where(p => p.Ratio < minimum)
            .Select(p => $"{p.Text} on {p.Background}: {p.Ratio:0.00}");

        Assert.Empty(failures);
    }

    public static TheoryData<ThemeLook, bool> Looks()
    {
        var data = new TheoryData<ThemeLook, bool>();
        foreach (var look in Enum.GetValues<ThemeLook>())
        {
            data.Add(look, false);
            data.Add(look, true);
        }

        return data;
    }

    [Fact]
    public void Views_use_only_palette_colours()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "src")))
        {
            folder = folder.Parent;
        }

        var views = Directory.GetFiles(Path.Combine(folder!.FullName, "src", "HomeCoffer.App", "Views"), "*.axaml");
        Assert.NotEmpty(views);
        foreach (var view in views)
        {
            var text = File.ReadAllText(view);
            Assert.DoesNotMatch(FixedColor(), text);
            Assert.All(BrushName().Matches(text), m => Assert.Contains(m.Groups[1].Value, ThemePalette.Colors.Keys));
        }
    }

    // dialog shadows are black in every theme, so BoxShadow is left out
    [GeneratedRegex("""\b(Foreground|Background|BorderBrush|Stroke|Fill)("\s+Value)?="(?!Transparent|\{)""")]
    private static partial Regex FixedColor();

    [GeneratedRegex(@"\{DynamicResource (\w+)Brush\}")]
    private static partial Regex BrushName();

    private static double Contrast(string first, string second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int start)
        {
            var value = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}
