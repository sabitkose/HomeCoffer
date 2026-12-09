using System.Text.Json;

namespace HomeCoffer.Sync;

/// <summary>This device's sync setup (<c>device.json</c> next to the database). Never synced, never in the change log.</summary>
public sealed record DeviceSettings(bool Enabled, string? FolderPath, DateTime? LastSyncUtc, string? LastStatus)
{
    public static DeviceSettings Off { get; } = new(false, null, null, null);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The saved settings; <see cref="Off"/> when the file is missing or unreadable.</summary>
    public static DeviceSettings Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<DeviceSettings>(File.ReadAllText(path), Json) ?? Off : Off;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return Off;
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }
}
