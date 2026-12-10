using HomeCoffer.Platform.Startup;

namespace HomeCoffer.Platform.Linux;

/// <summary>An entry in the XDG autostart folder.</summary>
public sealed class XdgAutostart(string executable, string? configDirectory = null) : IAutostart
{
    private string EntryPath => Path.Combine(configDirectory ?? DefaultConfigDirectory, "autostart", "homecoffer.desktop");

    private static string DefaultConfigDirectory =>
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } directory
            ? directory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

    public void Apply(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(EntryPath))
            {
                File.Delete(EntryPath);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
        File.WriteAllText(EntryPath,
            $"[Desktop Entry]\nType=Application\nName=HomeCoffer\nExec={Quote(executable)} {IAutostart.MinimizedArgument}\nX-GNOME-Autostart-enabled=true\n");
    }

    /// <summary>A quoted argument of an Exec line, escaped as the desktop entry specification asks.</summary>
    private static string Quote(string value)
    {
        var quoted = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal).Replace("$", "\\$", StringComparison.Ordinal);
        // The string value itself is unescaped once more, and '%' starts a field code.
        return $"\"{quoted.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal)}\"";
    }
}
