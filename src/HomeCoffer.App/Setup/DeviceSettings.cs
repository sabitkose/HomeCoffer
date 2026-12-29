using System.Globalization;
using System.Text.Json;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Reminders;

namespace HomeCoffer.App.Setup;

/// <summary>The screens the app can open on.</summary>
public enum StartScreen
{
    Dashboard,
    PaymentTracking,
    Debts,
    Assets,
}

/// <summary>How the app looks; <see cref="System"/> follows the operating system's light or dark preference.</summary>
public enum ThemeChoice
{
    System,
    Light,
    Dark,
    HighContrast,
}

/// <summary>
/// Settings that belong to this device only and never sync: UI language, format region, opening screen, theme and
/// the device's family member. Kept in a small JSON file next to the database file.
/// </summary>
public static class DeviceSettings
{
    /// <summary>The UI languages with translations, as two-letter codes.</summary>
    public static IReadOnlyList<string> Languages { get; } = ["en", "tr"];

    /// <summary>The file next to the database file in the OS application data folder.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeCoffer", "device.json");

    /// <summary>The language of <paramref name="culture"/> when it has a translation, else English.</summary>
    public static string DefaultLanguage(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var code = culture.TwoLetterISOLanguageName;
        return Languages.Contains(code) ? code : "en";
    }

    /// <summary>The saved language, or null when none is saved, the file is unreadable or the language is unknown.</summary>
    public static string? LoadLanguage(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("language", out var value) && value.GetString() is { } code
                && Languages.Contains(code) ? code : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <exception cref="ArgumentException">The language has no translation.</exception>
    public static void SaveLanguage(string path, string language)
    {
        if (!Languages.Contains(language))
        {
            throw new ArgumentException("Unknown UI language.", nameof(language));
        }

        Update(path, values => values["language"] = language);
    }

    /// <summary>The region whose formats are used (ISO 3166 code); null follows the operating system.</summary>
    public static string? LoadRegion(string path) => Read(path, "region");

    /// <summary>Saves the format region; null goes back to the operating system's.</summary>
    public static void SaveRegion(string path, string? region) => Set(path, "region", region);

    /// <summary>The screen shown when the app opens; the dashboard when none is saved.</summary>
    public static StartScreen LoadStartScreen(string path) =>
        Enum.TryParse<StartScreen>(Read(path, "start"), out var screen) && Enum.IsDefined(screen) ? screen : StartScreen.Dashboard;

    public static void SaveStartScreen(string path, StartScreen screen) => Set(path, "start", screen.ToString());

    /// <summary>The saved theme; the operating system's when none is saved.</summary>
    public static ThemeChoice LoadTheme(string path) =>
        Enum.TryParse<ThemeChoice>(Read(path, "theme"), out var theme) && Enum.IsDefined(theme) ? theme : ThemeChoice.System;

    public static void SaveTheme(string path, ThemeChoice theme) => Set(path, "theme", theme.ToString());

    /// <summary>Whether the colour-blind friendly palette is on.</summary>
    public static bool LoadColorBlind(string path) => Read(path, "colorBlind") == "true";

    public static void SaveColorBlind(string path, bool colorBlind) => Set(path, "colorBlind", colorBlind ? "true" : null);

    /// <summary>Whether money amounts are hidden on this device.</summary>
    public static bool LoadHideAmounts(string path) => Read(path, "hideAmounts") == "true";

    public static void SaveHideAmounts(string path, bool hide) => Set(path, "hideAmounts", hide ? "true" : null);

    /// <summary>The choices for how many days before its due date a payment is announced.</summary>
    public static IReadOnlyList<int> ReminderDayChoices { get; } = [1, 3, 7, 14];

    public const int DefaultReminderDays = 7;

    /// <summary>How many days ahead payments are announced and listed as upcoming.</summary>
    public static int LoadReminderDays(string path) =>
        int.TryParse(Read(path, "reminderDays"), CultureInfo.InvariantCulture, out var days) && ReminderDayChoices.Contains(days)
            ? days : DefaultReminderDays;

    public static void SaveReminderDays(string path, int days) => Set(path, "reminderDays", days.ToString(CultureInfo.InvariantCulture));

    public static SnapshotReminder LoadSnapshotReminder(string path) =>
        Enum.TryParse<SnapshotReminder>(Read(path, "snapshotReminder"), out var value) && Enum.IsDefined(value)
            ? value : SnapshotReminder.Monthly;

    public static void SaveSnapshotReminder(string path, SnapshotReminder value) => Set(path, "snapshotReminder", value.ToString());

    /// <summary>Whether the app starts with the computer; on unless switched off.</summary>
    public static bool LoadStartAtLogin(string path) => Read(path, "startAtLogin") != "false";

    public static void SaveStartAtLogin(string path, bool value) => Set(path, "startAtLogin", value ? null : "false");

    private static string? Read(string path, string key)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty(key, out var value) ? value.GetString() : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void Set(string path, string key, string? value) =>
        Update(path, values =>
        {
            if (value is null)
            {
                values.Remove(key);
            }
            else
            {
                values[key] = value;
            }
        });

    /// <summary>The family member this device belongs to, or null when none is saved or the file is unreadable.</summary>
    public static FamilyMemberId? LoadMember(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("member", out var value) && Guid.TryParse(value.GetString(), out var id)
                ? new FamilyMemberId(id) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Saves which family member this device belongs to (null forgets it); the language is kept.</summary>
    public static void SaveMember(string path, FamilyMemberId? member) =>
        Update(path, values =>
        {
            if (member is { } id)
            {
                values["member"] = id.Value.ToString();
            }
            else
            {
                values.Remove("member");
            }
        });

    private static void Update(string path, Action<Dictionary<string, string>> change)
    {
        var values = new Dictionary<string, string>();
        try
        {
            if (JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) is { } saved)
            {
                values = saved;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // no readable file yet: start from nothing
        }

        change(values);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(values));
    }

    /// <summary>The operating system's formatting culture, read before the app changes it.</summary>
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentCulture;

    /// <summary>Formats dates and numbers for <paramref name="region"/> (null: the operating system) from now on.</summary>
    public static void ApplyFormats(string? region, string language)
    {
        var culture = RegionFormats.Culture(region, language, SystemCulture);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
    }

    /// <summary>Shows the UI in <paramref name="language"/> from now on (formats are set by <see cref="ApplyFormats"/>).</summary>
    public static void Apply(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Strings.Culture = culture;
    }
}
