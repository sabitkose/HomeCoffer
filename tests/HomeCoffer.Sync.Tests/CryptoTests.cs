using System.Text;
using HomeCoffer.Sync.Crypto;

namespace HomeCoffer.Sync.Tests;

public sealed class CryptoTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void Recovery_key_round_trips_and_is_nine_groups_of_six()
    {
        var key = FamilyKey.Generate();
        var text = key.ToRecoveryKey();

        Assert.Equal(9, text.Split('-').Length);
        Assert.All(text.Split('-'), g => Assert.Equal(6, g.Length));
        Assert.Equal(RecoveryKeyResult.Ok, FamilyKey.TryParse(text, out var back));
        Assert.Equal(key.ToBytes(), back!.ToBytes());
    }

    [Fact]
    public void Recovery_key_reads_sloppy_typing()
    {
        var key = FamilyKey.Generate();
        var sloppy = key.ToRecoveryKey().ToLowerInvariant().Replace('-', ' ').Replace("0", "o", StringComparison.Ordinal).Replace("1", "l", StringComparison.Ordinal);

        Assert.Equal(RecoveryKeyResult.Ok, FamilyKey.TryParse(sloppy, out var back));
        Assert.Equal(key.ToBytes(), back!.ToBytes());
    }

    [Fact]
    public void Any_single_mistyped_symbol_is_caught()
    {
        const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        var text = FamilyKey.FromBytes(new byte[32]).ToRecoveryKey().Replace("-", "", StringComparison.Ordinal);
        for (var i = 0; i < text.Length; i++)
        {
            foreach (var c in alphabet.Where(c => c != text[i]))
            {
                var typo = text[..i] + c + text[(i + 1)..];
                Assert.NotEqual(RecoveryKeyResult.Ok, FamilyKey.TryParse(typo, out _));
            }
        }
    }

    [Fact]
    public void Swapped_neighbours_are_caught()
    {
        var text = FamilyKey.Generate().ToRecoveryKey().Replace("-", "", StringComparison.Ordinal).ToCharArray();
        var caught = 0;
        var tried = 0;
        for (var i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] == text[i + 1])
            {
                continue;
            }
            tried++;
            (text[i], text[i + 1]) = (text[i + 1], text[i]);
            if (FamilyKey.TryParse(new string(text), out _) != RecoveryKeyResult.Ok)
            {
                caught++;
            }
            (text[i], text[i + 1]) = (text[i + 1], text[i]);
        }
        Assert.Equal(tried, caught);
    }

    [Fact]
    public void Wrong_length_and_bad_characters_are_reported()
    {
        Assert.Equal(RecoveryKeyResult.WrongLength, FamilyKey.TryParse("ABC", out _));
        Assert.Equal(RecoveryKeyResult.WrongLength, FamilyKey.TryParse(null, out _));
        Assert.Equal(RecoveryKeyResult.BadCharacter, FamilyKey.TryParse("U!", out _));
    }

    [Fact]
    public void Last_group_is_the_end_of_the_recovery_key()
    {
        var key = FamilyKey.Generate();
        Assert.EndsWith(key.LastRecoveryGroup(), key.ToRecoveryKey(), StringComparison.Ordinal);
        Assert.Equal(6, key.LastRecoveryGroup().Length);
    }

    [Fact]
    public void Sealed_file_opens_with_the_same_key_and_path()
    {
        var key = FamilyKey.Generate();
        var file = SealedFile.Seal(key, "devices/a/00000001-00000003.log", Bytes("hello"));

        Assert.Equal(OpenResult.Ok, SealedFile.TryOpen(key, "devices/a/00000001-00000003.log", file, out var plain));
        Assert.Equal("hello", Encoding.UTF8.GetString(plain));
        Assert.Equal(OpenResult.Ok, SealedFile.TryOpen(key, @"devices\a\00000001-00000003.log", file, out _));
    }

    [Fact]
    public void Sealing_twice_gives_different_files()
    {
        var key = FamilyKey.Generate();
        Assert.NotEqual(SealedFile.Seal(key, "p", Bytes("x")), SealedFile.Seal(key, "p", Bytes("x")));
    }

    [Fact]
    public void Empty_content_works()
    {
        var key = FamilyKey.Generate();
        Assert.Equal(OpenResult.Ok, SealedFile.TryOpen(key, "p", SealedFile.Seal(key, "p", []), out var plain));
        Assert.Empty(plain);
    }

    [Fact]
    public void A_file_moved_to_another_path_is_refused()
    {
        var key = FamilyKey.Generate();
        var file = SealedFile.Seal(key, "devices/a/1.log", Bytes("hello"));

        Assert.Equal(OpenResult.Corrupt, SealedFile.TryOpen(key, "devices/b/1.log", file, out _));
    }

    [Fact]
    public void Another_family_key_is_refused()
    {
        var file = SealedFile.Seal(FamilyKey.Generate(), "p", Bytes("hello"));
        Assert.Equal(OpenResult.Corrupt, SealedFile.TryOpen(FamilyKey.Generate(), "p", file, out _));
    }

    [Fact]
    public void Any_flipped_byte_or_truncation_is_refused()
    {
        var key = FamilyKey.Generate();
        var file = SealedFile.Seal(key, "p", Bytes("hello"));

        for (var i = 1; i < file.Length; i++)
        {
            var damaged = (byte[])file.Clone();
            damaged[i] ^= 1;
            Assert.Equal(OpenResult.Corrupt, SealedFile.TryOpen(key, "p", damaged, out _));
        }
        Assert.Equal(OpenResult.Corrupt, SealedFile.TryOpen(key, "p", file.AsSpan(0, file.Length - 1), out _));
        Assert.Equal(OpenResult.Corrupt, SealedFile.TryOpen(key, "p", [], out _));
    }

    [Fact]
    public void A_newer_format_is_reported_not_called_corrupt()
    {
        var key = FamilyKey.Generate();
        var file = SealedFile.Seal(key, "p", Bytes("hello"));
        file[0] = 2;

        Assert.Equal(OpenResult.NewerFormat, SealedFile.TryOpen(key, "p", file, out _));
    }
}
