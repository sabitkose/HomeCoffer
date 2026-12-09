using HomeCoffer.Sync.Folder;

namespace HomeCoffer.Sync.Tests;

/// <summary>A folder held in memory; tests can tamper with it directly.</summary>
internal sealed class MemorySyncFolder : ISyncFolder
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Locked { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<string> ListFiles(string directory)
    {
        var prefix = directory.Length == 0 ? "" : directory + "/";
        return [.. Files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal) && !k[prefix.Length..].Contains('/', StringComparison.Ordinal))
            .Select(k => k[prefix.Length..]).Order(StringComparer.Ordinal)];
    }

    public IReadOnlyList<string> ListDirectories(string directory)
    {
        var prefix = directory.Length == 0 ? "" : directory + "/";
        return [.. Files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
            .Select(k => k[prefix.Length..]).Where(r => r.Contains('/', StringComparison.Ordinal))
            .Select(r => r[..r.IndexOf('/', StringComparison.Ordinal)]).Distinct().Order(StringComparer.Ordinal)];
    }

    public byte[]? Read(string path) =>
        Locked.Contains(path) ? throw new IOException("still syncing") : Files.TryGetValue(path, out var bytes) ? bytes : null;

    public void Write(string path, ReadOnlySpan<byte> content)
    {
        if (!Files.TryAdd(path, content.ToArray()))
        {
            throw new IOException(path + " exists");
        }
    }
}
