using System.Globalization;
using System.Text.Json;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Family;

namespace HomeCoffer.App.Setup;

/// <summary>
/// Settings that belong to this device only and never sync: the UI language. Kept in a small JSON file next to the
/// database file.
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

    /// <summary>Shows the UI in <paramref name="language"/> from now on (formats stay on the OS region).</summary>
    public static void Apply(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Strings.Culture = culture;
    }
}
