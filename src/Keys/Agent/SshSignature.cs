using System.Security.Cryptography;
using System.Text;

namespace GrabSHell.Core.Agent;

/// <summary>Signatures of texts as made by "ssh-keygen -Y sign" (PROTOCOL.sshsig of OpenSSH).</summary>
internal static class SshSignature
{
    private const string Hash = "sha512";

    /// <summary>What the key signs. It starts with a mark, so it can never be a login to an SSH server.</summary>
    public static byte[] DataToSign(string nameSpace, byte[] message) =>
        [.. "SSHSIG"u8, .. Fields(w => w.Bytes(Encoding.UTF8.GetBytes(nameSpace)).Bytes([]).Bytes(Encoding.ASCII.GetBytes(Hash)).Bytes(SHA512.HashData(message)))];

    public static string Armor(byte[] publicKey, string nameSpace, byte[] signature)
    {
        byte[] blob =
        [
            .. "SSHSIG"u8,
            .. Fields(w => w.UInt32(1).Bytes(publicKey).Bytes(Encoding.UTF8.GetBytes(nameSpace)).Bytes([]).Bytes(Encoding.ASCII.GetBytes(Hash)).Bytes(signature)),
        ];
        var lines = Convert.ToBase64String(blob).Chunk(70).Select(c => new string(c));
        return $"-----BEGIN SSH SIGNATURE-----\n{string.Join('\n', lines)}\n-----END SSH SIGNATURE-----\n";
    }

    /// <summary>The writer is made for messages of the agent, which start with their type.</summary>
    private static byte[] Fields(Func<WireWriter, WireWriter> write) => write(new WireWriter(0)).ToArray()[1..];
}
