using System.Security.Cryptography;
using GrabSHell.Core;

namespace GrabSHell.App;

/// <summary>Windows data protection: only the same Windows account on the same computer can decrypt.</summary>
internal sealed class DpapiProtector : ISecretProtector
{
    private static readonly byte[] Purpose = "GrabSHell.Credentials.v1"u8.ToArray();

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Purpose, DataProtectionScope.CurrentUser);
}
