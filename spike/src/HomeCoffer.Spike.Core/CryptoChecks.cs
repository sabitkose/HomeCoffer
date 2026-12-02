using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;

namespace HomeCoffer.Spike.Core;

/// <summary>
/// Verifies the primitives the end-to-end encrypted sync needs on the current OS:
/// symmetric AEAD for change files and attachments, key agreement for device pairing,
/// signatures for change authorship, and a KDF.
/// Two stacks are compared: the .NET base class library (OS crypto) and NSec (bundled libsodium).
/// </summary>
public static class CryptoChecks
{
    private static readonly byte[] Sample = Encoding.UTF8.GetBytes("Rent, June: paid, 17000");

    public static IEnumerable<CheckResult> RunAll()
    {
        const string bcl = "Crypto (BCL)";
        const string nsec = "Crypto (NSec/libsodium)";

        yield return Check.Run(bcl, "AES-256-GCM round trip", () =>
        {
            Check.Assert(AesGcm.IsSupported, "AesGcm.IsSupported is false");
            var key = RandomNumberGenerator.GetBytes(32);
            var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
            var cipher = new byte[Sample.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(key, tag.Length))
                aes.Encrypt(nonce, Sample, cipher, tag);
            var plain = new byte[cipher.Length];
            using (var aes = new AesGcm(key, tag.Length))
                aes.Decrypt(nonce, cipher, tag, plain);
            Check.Assert(plain.AsSpan().SequenceEqual(Sample), "decrypted text differs");
            return "ok";
        });

        yield return Check.Run(bcl, "ChaCha20-Poly1305 available", () =>
            System.Security.Cryptography.ChaCha20Poly1305.IsSupported ? "supported" : throw new PlatformNotSupportedException("not supported by OS crypto"));

        yield return Check.Run(bcl, "ECDH P-256 key agreement", () =>
        {
            using var a = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            using var b = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var s1 = a.DeriveKeyFromHash(b.PublicKey, HashAlgorithmName.SHA256);
            var s2 = b.DeriveKeyFromHash(a.PublicKey, HashAlgorithmName.SHA256);
            Check.Assert(s1.AsSpan().SequenceEqual(s2), "shared secrets differ");
            return "ok";
        });

        yield return Check.Run(bcl, "HKDF-SHA256", () =>
        {
            var ikm = RandomNumberGenerator.GetBytes(32);
            var okm = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 32, info: Encoding.UTF8.GetBytes("homecoffer-sync"));
            return $"{okm.Length} bytes";
        });

        yield return Check.Run(nsec, "libsodium loads", () =>
        {
            // Touching any algorithm forces the native library to load.
            _ = AeadAlgorithm.XChaCha20Poly1305;
            return "loaded";
        });

        yield return Check.Run(nsec, "XChaCha20-Poly1305 round trip", () =>
        {
            var alg = AeadAlgorithm.XChaCha20Poly1305;
            using var key = Key.Create(alg);
            var nonce = RandomNumberGenerator.GetBytes(alg.NonceSize);
            var cipher = alg.Encrypt(key, nonce, null, Sample);
            var plain = alg.Decrypt(key, nonce, null, cipher);
            Check.Assert(plain is not null && plain.AsSpan().SequenceEqual(Sample), "decrypted text differs");
            return "ok";
        });

        yield return Check.Run(nsec, "X25519 key agreement + HKDF", () =>
        {
            var agree = KeyAgreementAlgorithm.X25519;
            var kdf = KeyDerivationAlgorithm.HkdfSha256;
            var creation = new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport };
            using var a = Key.Create(agree, creation);
            using var b = Key.Create(agree, creation);
            using var sa = agree.Agree(a, b.PublicKey) ?? throw new InvalidOperationException("agreement failed");
            using var sb = agree.Agree(b, a.PublicKey) ?? throw new InvalidOperationException("agreement failed");
            var ka = kdf.DeriveBytes(sa, null, Encoding.UTF8.GetBytes("pairing"), 32);
            var kb = kdf.DeriveBytes(sb, null, Encoding.UTF8.GetBytes("pairing"), 32);
            Check.Assert(ka.AsSpan().SequenceEqual(kb), "derived keys differ");
            return "ok";
        });

        yield return Check.Run(nsec, "Ed25519 sign/verify", () =>
        {
            var sig = SignatureAlgorithm.Ed25519;
            using var key = Key.Create(sig);
            var signature = sig.Sign(key, Sample);
            Check.Assert(sig.Verify(key.PublicKey, Sample, signature), "signature did not verify");
            return "ok";
        });

        yield return Check.Run(nsec, "Argon2id (recovery key stretching)", () =>
        {
            var alg = PasswordBasedKeyDerivationAlgorithm.Argon2id(
                new Argon2Parameters { DegreeOfParallelism = 1, MemorySize = 64 * 1024, NumberOfPasses = 3 });
            var salt = RandomNumberGenerator.GetBytes(alg.MinSaltSize);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = alg.DeriveBytes("correct horse battery staple", salt, 32);
            return $"{bytes.Length} bytes in {sw.ElapsedMilliseconds} ms (64 MiB, 3 passes)";
        });
    }
}
