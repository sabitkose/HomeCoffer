namespace HomeCoffer.Sync.Folder;

/// <summary>
/// The shared folder as sync sees it: relative, forward-slash paths and whole files. Files are written once and never
/// changed; a reader never sees a half-written file.
/// </summary>
public interface ISyncFolder
{
    /// <summary>Names of the files directly inside a folder; empty when it does not exist.</summary>
    IReadOnlyList<string> ListFiles(string directory);

    /// <summary>Names of the folders directly inside a folder; empty when it does not exist.</summary>
    IReadOnlyList<string> ListDirectories(string directory);

    /// <summary>The file's bytes, or <c>null</c> when it does not exist.</summary>
    /// <exception cref="IOException">The file exists but cannot be read now (for example still being synced).</exception>
    byte[]? Read(string path);

    /// <summary>Writes a new file, creating folders as needed.</summary>
    /// <exception cref="IOException">The file already exists.</exception>
    void Write(string path, ReadOnlySpan<byte> content);
}
