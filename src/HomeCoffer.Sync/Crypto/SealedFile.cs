using System.Text;
using NSec.Cryptography;

namespace HomeCoffer.Sync.Crypto;

/// <summary>
/// Encrypts and opens the files in the sync folder. A file is <c>version byte + 24-byte nonce + ciphertext + tag</c>
/// (XChaCha20-Poly1305). The file's relative path is the authenticated associated data, so a file moved or renamed
/// inside the folder fails to open.
/// </summary>
public static class SealedFile
{
    public const byte CurrentVersion = 1;
    private const int NonceLength = 24;
    private const int TagLength = 16;

    private static readonly AeadAlgorithm Algorithm = AeadAlgorithm.XChaCha20Poly1305;

    public static byte[] Seal(FamilyKey key, string relativePath, ReadOnlySpan<byte> plaintext)
    {
        using var nsecKey = Import(key);
        var nonce = new byte[NonceLength];
        System.Security.Cryptography.RandomNumberGenerator.Fill(nonce);

        var file = new byte[1 + NonceLength + plaintext.Length + TagLength];
        file[0] = CurrentVersion;
        nonce.CopyTo(file, 1);
        Algorithm.Encrypt(nsecKey, nonce, PathData(relativePath), plaintext, file.AsSpan(1 + NonceLength));
        return file;
    }

    public static OpenResult TryOpen(FamilyKey key, string relativePath, ReadOnlySpan<byte> file, out byte[] plaintext)
    {
        plaintext = [];
        if (file.Length < 1 + NonceLength + TagLength)
        {
            return OpenResult.Corrupt;
        }
        if (file[0] > CurrentVersion)
        {
            return OpenResult.NewerFormat;
        }
        if (file[0] != CurrentVersion)
        {
            return OpenResult.Corrupt;
        }

        using var nsecKey = Import(key);
        var output = new byte[file.Length - 1 - NonceLength - TagLength];
        if (!Algorithm.Decrypt(nsecKey, file.Slice(1, NonceLength), PathData(relativePath), file[(1 + NonceLength)..], output))
        {
            return OpenResult.Corrupt;
        }
        plaintext = output;
        return OpenResult.Ok;
    }

    private static Key Import(FamilyKey key) => Key.Import(Algorithm, key.Span, KeyBlobFormat.RawSymmetricKey);

    // Same bytes on every OS: forward slashes only.
    private static byte[] PathData(string relativePath) => Encoding.UTF8.GetBytes(relativePath.Replace('\\', '/'));
}

public enum OpenResult
{
    Ok,
    /// <summary>Wrong key, wrong path, damaged or truncated: the file must not be used.</summary>
    Corrupt,
    /// <summary>Written by a newer version of HomeCoffer.</summary>
    NewerFormat,
}
