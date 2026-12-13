using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;
using Renci.SshNet;
using Renci.SshNet.Security;
using SshNet.Keygen;
using SshNet.Keygen.Extensions;

namespace GrabSHell.Core.Keys;

public sealed record KeyKind(string Name, SshKeyType Type, int Bits)
{
    /// <summary>Recommended kind first. Short RSA keys and DSA are deliberately missing.</summary>
    public static IReadOnlyList<KeyKind> All { get; } =
    [
        new("Ed25519", SshKeyType.ED25519, 256),
        new("RSA 4096", SshKeyType.RSA, 4096),
        new("RSA 3072", SshKeyType.RSA, 3072),
        new("ECDSA P-256", SshKeyType.ECDSA, 256),
        new("ECDSA P-384", SshKeyType.ECDSA, 384),
        new("ECDSA P-521", SshKeyType.ECDSA, 521),
    ];
}

/// <summary>Creates, reads and converts SSH keys (OpenSSH and PuTTY format).</summary>
public static class KeyTool
{
    /// <param name="extra">Additional random data that is mixed with the random numbers of the system, see <see cref="MixedRandom"/>.</param>
    public static PrivateKeyFile Generate(KeyKind kind, string comment, byte[]? extra = null)
    {
        if (extra is not null)
        {
            var mixed = Generate(kind, new SecureRandom(new MixedRandom(extra)));
            mixed.Comment = comment;
            return new PrivateKeyFile(mixed);
        }
        var key = SshKey.Generate(new SshKeyGenerateInfo(kind.Type) { KeyLength = kind.Bits, Comment = comment });
        key.Key.Comment = comment;
        return new PrivateKeyFile(key.Key);
    }

    private static Key Generate(KeyKind kind, SecureRandom random)
    {
        if (kind.Type == SshKeyType.ED25519)
        {
            var seed = new byte[32];
            random.NextBytes(seed);
            return new ED25519Key(seed);
        }
        if (kind.Type == SshKeyType.RSA)
        {
            var generator = new RsaKeyPairGenerator();
            generator.Init(new RsaKeyGenerationParameters(Org.BouncyCastle.Math.BigInteger.ValueOf(65537), random, kind.Bits, 128));
            var key = (RsaPrivateCrtKeyParameters)generator.GenerateKeyPair().Private;
            static BigInteger Convert(Org.BouncyCastle.Math.BigInteger value) => new(value.ToByteArrayUnsigned(), isUnsigned: true, isBigEndian: true);
            return new RsaKey(Convert(key.Modulus), Convert(key.PublicExponent), Convert(key.Exponent), Convert(key.P), Convert(key.Q), Convert(key.QInv));
        }
        var curve = new ECKeyPairGenerator();
        curve.Init(new ECKeyGenerationParameters(ECNamedDomainParameters.LookupOid(SecNamedCurves.GetOid($"secp{kind.Bits}r1")), random));
        var pair = curve.GenerateKeyPair();
        return new EcdsaKey($"nistp{kind.Bits}", ((ECPublicKeyParameters)pair.Public).Q.GetEncoded(false), ((ECPrivateKeyParameters)pair.Private).D.ToByteArrayUnsigned());
    }

    public static PrivateKeyFile Open(string path, string? passphrase) => new(path, passphrase ?? "");

    /// <summary>Opens a key that has no passphrase. Returns null if it needs one; other problems are exceptions.</summary>
    public static PrivateKeyFile? OpenPlain(string path)
    {
        try { return new PrivateKeyFile(path); }
        catch (Renci.SshNet.Common.SshPassPhraseNullOrEmptyException) { return null; }
    }

    /// <summary>False also for unreadable files: the login then reports the real error.</summary>
    public static bool NeedsPassphrase(string path)
    {
        try
        {
            using var key = OpenPlain(path);
            return key is null;
        }
        catch (Exception) { return false; }
    }

    public static string ToOpenSsh(PrivateKeyFile key, string? passphrase) =>
        (string.IsNullOrEmpty(passphrase) ? key.ToOpenSshFormat() : key.ToOpenSshFormat(passphrase)).ReplaceLineEndings("\n");

    public static string ToPpk(PrivateKeyFile key, string? passphrase) =>
        string.IsNullOrEmpty(passphrase) ? key.ToPuttyFormat(SshKeyFormat.PuTTYv3) : key.ToPuttyFormat(passphrase, SshKeyFormat.PuTTYv3);

    /// <summary>The line for authorized_keys.</summary>
    public static string PublicLine(PrivateKeyFile key)
    {
        var blob = PublicBlob(key);
        return $"{TypeOf(blob)} {Convert.ToBase64String(blob)} {key.Key.Comment}".TrimEnd();
    }

    public static string Fingerprint(byte[] blob) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');

    /// <summary>Plain public key; certificate algorithms are skipped.</summary>
    public static byte[] PublicBlob(PrivateKeyFile key) =>
        key.HostKeyAlgorithms.First(a => !a.Name.Contains("-cert-", StringComparison.Ordinal)).Data;

    public static string TypeOf(byte[] blob)
    {
        int length = blob.Length < 4 ? -1 : BinaryPrimitives.ReadInt32BigEndian(blob);
        if (length < 0 || length > blob.Length - 4) throw new FormatException("Invalid public key");
        return Encoding.ASCII.GetString(blob, 4, length);
    }
}
