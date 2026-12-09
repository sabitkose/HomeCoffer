using System.Security.Cryptography;

namespace HomeCoffer.Sync.Crypto;

/// <summary>
/// The random 256-bit key every device of one household shares. It is shown to the user once as a recovery key:
/// 52 Base32 symbols + 2 check symbols, written as nine groups of six (<c>ABCDEF-GHJKMN-...</c>).
/// </summary>
public sealed class FamilyKey
{
    public const int ByteLength = 32;
    private const int DataSymbols = 52;
    private const int GroupSize = 6;

    // Crockford Base32: no I, L, O, U, so printed keys are hard to misread.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private readonly byte[] _bytes;

    private FamilyKey(byte[] bytes) => _bytes = bytes;

    /// <summary>A copy of the raw key bytes.</summary>
    public byte[] ToBytes() => (byte[])_bytes.Clone();

    internal ReadOnlySpan<byte> Span => _bytes;

    public static FamilyKey Generate() => new(RandomNumberGenerator.GetBytes(ByteLength));

    public static FamilyKey FromBytes(ReadOnlySpan<byte> bytes) =>
        bytes.Length == ByteLength ? new FamilyKey(bytes.ToArray()) : throw new ArgumentException("A family key is 32 bytes.", nameof(bytes));

    /// <summary>The recovery key text, e.g. <c>7KQ2M9-...</c> (9 groups of 6, dash separated).</summary>
    public string ToRecoveryKey()
    {
        var symbols = new int[DataSymbols];
        var buffer = 0;
        var bits = 0;
        var at = 0;
        foreach (var b in _bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                symbols[at++] = (buffer >> (bits - 5)) & 31;
                bits -= 5;
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0)
        {
            symbols[at] = (buffer << (5 - bits)) & 31; // 256 bits = 51 symbols + 1 bit, the rest is zero padding.
        }

        var all = new int[DataSymbols + 2];
        symbols.CopyTo(all, 0);
        (all[DataSymbols], all[DataSymbols + 1]) = CheckSymbols(symbols);

        var text = new System.Text.StringBuilder();
        for (var i = 0; i < all.Length; i++)
        {
            if (i > 0 && i % GroupSize == 0)
            {
                text.Append('-');
            }
            text.Append(Alphabet[all[i]]);
        }
        return text.ToString();
    }

    /// <summary>The last group of the recovery key; the user re-types it to prove it was written down.</summary>
    public string LastRecoveryGroup()
    {
        var text = ToRecoveryKey();
        return text[(text.LastIndexOf('-') + 1)..];
    }

    /// <summary>Reads a typed recovery key; spaces, dashes and letter case are ignored, O/I/L are read as 0/1/1.</summary>
    public static RecoveryKeyResult TryParse(string? text, out FamilyKey? key)
    {
        key = null;
        var symbols = new List<int>(DataSymbols + 2);
        foreach (var c in text ?? string.Empty)
        {
            if (c is '-' or ' ' or '\t' or '\r' or '\n')
            {
                continue;
            }
            var value = Alphabet.IndexOf(char.ToUpperInvariant(c) switch { 'O' => '0', 'I' or 'L' => '1', var u => u }, StringComparison.Ordinal);
            if (value < 0)
            {
                return RecoveryKeyResult.BadCharacter;
            }
            symbols.Add(value);
        }
        if (symbols.Count != DataSymbols + 2)
        {
            return RecoveryKeyResult.WrongLength;
        }
        var data = symbols.GetRange(0, DataSymbols).ToArray();
        var (c1, c2) = CheckSymbols(data);
        if (symbols[DataSymbols] != c1 || symbols[DataSymbols + 1] != c2)
        {
            return RecoveryKeyResult.CheckFailed;
        }

        var bytes = new byte[ByteLength];
        var buffer = 0;
        var bits = 0;
        var at = 0;
        foreach (var s in data)
        {
            buffer = (buffer << 5) | s;
            bits += 5;
            if (bits >= 8)
            {
                if (at < ByteLength)
                {
                    bytes[at++] = (byte)(buffer >> (bits - 8));
                }
                bits -= 8;
                buffer &= (1 << bits) - 1;
            }
        }
        if (buffer != 0)
        {
            return RecoveryKeyResult.CheckFailed; // padding bits must be zero
        }
        key = new FamilyKey(bytes);
        return RecoveryKeyResult.Ok;
    }

    private static (int, int) CheckSymbols(int[] data)
    {
        var a = 0;
        var b = 0;
        for (var i = 0; i < data.Length; i++)
        {
            a += (2 * i + 1) * data[i];
            b += (i + 1) * data[i];
        }
        return (a % 32, b % 31);
    }
}

public enum RecoveryKeyResult
{
    Ok,
    BadCharacter,
    WrongLength,
    CheckFailed,
}
