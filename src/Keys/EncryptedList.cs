using System.Security.Cryptography;
using System.Text.Json;

namespace GrabSHell.Core;

/// <summary>Encrypts data for the current user; on Windows this is DPAPI.</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] data);
    /// <exception cref="CryptographicException">The data belongs to another user or computer, or is damaged.</exception>
    byte[] Unprotect(byte[] data);
}

/// <summary>
/// Stores a list in one encrypted file. It is read again on every access,
/// so that several running programs see each other's changes.
/// </summary>
public class EncryptedList<T>(string path, ISecretProtector protector)
{
    /// <exception cref="CryptographicException">The file cannot be decrypted.</exception>
    public List<T> Load()
    {
        if (!File.Exists(path)) return [];
        var plain = protector.Unprotect(File.ReadAllBytes(path));
        try { return JsonSerializer.Deserialize<List<T>>(plain) ?? []; }
        catch (JsonException ex) { throw new CryptographicException(ex.Message, ex); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Save(IEnumerable<T> items)
    {
        // A file that cannot be read here may still be readable elsewhere, so it is never overwritten.
        try { Load(); }
        catch (CryptographicException) { File.Move(path, $"{path}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.bak"); }

        var plain = JsonSerializer.SerializeToUtf8Bytes(items);
        try { AppPaths.WriteAtomic(path, protector.Protect(plain)); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
