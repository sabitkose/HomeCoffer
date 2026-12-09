namespace HomeCoffer.Sync.Folder;

/// <summary>A folder on disk, usually one a cloud client keeps in sync.</summary>
public sealed class DirectorySyncFolder : ISyncFolder
{
    private const string TempSuffix = ".tmp";
    private readonly string _root;

    public DirectorySyncFolder(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = Path.GetFullPath(root);
    }

    public IReadOnlyList<string> ListFiles(string directory)
    {
        var path = Resolve(directory);
        return !Directory.Exists(path)
            ? []
            : [.. Directory.EnumerateFiles(path).Select(Path.GetFileName).OfType<string>()
                .Where(n => !n.EndsWith(TempSuffix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    public IReadOnlyList<string> ListDirectories(string directory)
    {
        var path = Resolve(directory);
        return !Directory.Exists(path)
            ? []
            : [.. Directory.EnumerateDirectories(path).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
    }

    public byte[]? Read(string path)
    {
        var full = Resolve(path);
        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    public void Write(string path, ReadOnlySpan<byte> content)
    {
        var full = Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        if (File.Exists(full))
        {
            throw new IOException($"'{path}' already exists.");
        }

        var temp = full + TempSuffix;
        File.WriteAllBytes(temp, content.ToArray());
        File.Move(temp, full, overwrite: false);
    }

    private string Resolve(string relative)
    {
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p is "." or ".."))
        {
            throw new ArgumentException("A sync path stays inside the folder.", nameof(relative));
        }

        return Path.Combine([_root, .. parts]);
    }
}
