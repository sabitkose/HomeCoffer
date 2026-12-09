namespace HomeCoffer.Platform.Secrets;

/// <summary>Keeps small secrets (the family key) on this device only. Nothing stored here is synced.</summary>
public interface ISecretStore
{
    /// <summary>True when the secret lives in the OS secret store; false for the permission-protected file fallback.</summary>
    bool IsOsProtected { get; }

    void Save(string name, byte[] secret);

    /// <summary>The secret, or <c>null</c> when none was saved under that name.</summary>
    byte[]? Load(string name);

    void Delete(string name);
}
