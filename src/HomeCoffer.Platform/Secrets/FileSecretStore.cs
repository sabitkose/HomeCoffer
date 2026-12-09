namespace HomeCoffer.Platform.Secrets;

/// <summary>
/// Fallback when no OS secret store is available: one file per secret, readable by this user only (mode 0600 on Unix;
/// on Windows the user profile's own permissions apply). Callers tell the user that this fallback is in use.
/// </summary>
public sealed class FileSecretStore : ISecretStore
{
    private readonly string _directory;

    public FileSecretStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = Path.GetFullPath(directory);
    }

    public bool IsOsProtected => false;

    public void Save(string name, byte[] secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var path = PathOf(name);
        Directory.CreateDirectory(_directory);
        var temp = path + ".tmp";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temp, options))
        {
            stream.Write(secret);
        }

        File.Move(temp, path, overwrite: true);
    }

    public byte[]? Load(string name)
    {
        var path = PathOf(name);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    public void Delete(string name) => File.Delete(PathOf(name));

    private string PathOf(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) || name.StartsWith('.'))
        {
            throw new ArgumentException("Secret names are letters, digits, '-', '_' and '.' only.", nameof(name));
        }

        return Path.Combine(_directory, name + ".secret");
    }
}
