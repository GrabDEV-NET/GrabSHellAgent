using GrabSHell.Core.Keys;
using Renci.SshNet;

namespace GrabSHell.Core.Agent;

/// <summary>How long a key stays usable after its passphrase was entered. The numbers are stored.</summary>
public enum KeyRetention { EveryUse = 0, Minutes30 = 1, Hours2 = 2, Hours4 = 3, Hours8 = 4, UntilExit = 5 }

/// <summary>
/// A key of the agent. One with a passphrase is locked, and then only its public part is in memory, until the passphrase is
/// entered. The passphrase itself is not kept, only the decrypted key, and no longer than <see cref="Retention"/> allows.
/// </summary>
public sealed class AgentKey : IDisposable
{
    public const KeyRetention DefaultRetention = KeyRetention.Hours8;

    private readonly Lock _lock = new();
    private readonly TimeProvider _clock;
    private PrivateKeyFile? _key;
    private KeyRetention? _retention;
    private long _unlockedAt;
    private bool _disposed;

    /// <summary>A key without a passphrase, which is always usable.</summary>
    public AgentKey(PrivateKeyFile key, string path, bool confirm) : this(path, KeyTool.PublicBlob(key), NameOf(key, path), confirm, null, null) => _key = key;

    /// <summary>A locked key.</summary>
    public AgentKey(string path, byte[] publicBlob, string name, bool confirm, KeyRetention retention, TimeProvider? clock = null)
        : this(path, publicBlob, name, confirm, (KeyRetention?)retention, clock) { }

    private AgentKey(string path, byte[] publicBlob, string name, bool confirm, KeyRetention? retention, TimeProvider? clock)
    {
        (Path, PublicBlob, Name, Confirm, _retention, _clock) = (path, publicBlob, name, confirm, retention, clock ?? TimeProvider.System);
        Type = KeyTool.TypeOf(publicBlob);
    }

    /// <summary>A key whose passphrase was just entered.</summary>
    public static AgentKey Unlocked(PrivateKeyFile key, string path, bool confirm, KeyRetention retention, TimeProvider? clock = null)
    {
        var result = new AgentKey(path, KeyTool.PublicBlob(key), NameOf(key, path), confirm, retention, clock);
        result.Keep(key);
        return result;
    }

    private static string NameOf(PrivateKeyFile key, string path) =>
        string.IsNullOrWhiteSpace(key.Key.Comment) ? System.IO.Path.GetFileName(path) : key.Key.Comment;

    public string Path { get; }
    public string Name { get; }
    /// <summary>Ask the user before every signature.</summary>
    public bool Confirm { get; set; }
    /// <summary>GrabSHell offers the key to every server of a session with forwarding, not only where it was used for the login.</summary>
    public bool Released { get; set; }
    public byte[] PublicBlob { get; }
    public string Type { get; }
    public string Fingerprint => KeyTool.Fingerprint(PublicBlob);
    public string PublicLine => $"{Type} {Convert.ToBase64String(PublicBlob)} {Name}";

    /// <summary>Held while the user is asked about this key, so that several programs do not cause several questions at once.</summary>
    internal Lock Asking { get; } = new();

    /// <summary>Null for a key without a passphrase. A change counts from the time the passphrase was entered.</summary>
    public KeyRetention? Retention
    {
        get { lock (_lock) return _retention; }
        set
        {
            lock (_lock)
            {
                if (_retention is null || value is null) return;
                _retention = value;
                LockIfExpired();
            }
        }
    }

    public bool IsUnlocked
    {
        get { lock (_lock) { LockIfExpired(); return _key is not null; } }
    }

    /// <summary>Remaining time, or null if the key is locked or has no time limit.</summary>
    public TimeSpan? Remaining
    {
        get { lock (_lock) { LockIfExpired(); return _key is null ? null : Limit - _clock.GetElapsedTime(_unlockedAt); } }
    }

    /// <summary>Null means no limit.</summary>
    private TimeSpan? Limit => _retention switch
    {
        null or KeyRetention.UntilExit => null,
        KeyRetention.Minutes30 => TimeSpan.FromMinutes(30),
        KeyRetention.Hours2 => TimeSpan.FromHours(2),
        KeyRetention.Hours4 => TimeSpan.FromHours(4),
        KeyRetention.Hours8 => TimeSpan.FromHours(8),
        _ => TimeSpan.Zero, // also for unknown values
    };

    /// <summary>Opens the key file. The result belongs to the caller.</summary>
    /// <exception cref="FormatException">The file now contains another key.</exception>
    public PrivateKeyFile Open(string passphrase)
    {
        var key = KeyTool.Open(Path, passphrase);
        if (KeyTool.PublicBlob(key).AsSpan().SequenceEqual(PublicBlob)) return key;
        key.Dispose();
        throw new FormatException("The file contains a different key: " + Path);
    }

    /// <summary>Takes over the decrypted key, and releases it at once if every use needs the passphrase.</summary>
    internal void Keep(PrivateKeyFile key)
    {
        lock (_lock)
        {
            _key?.Dispose();
            _key = key;
            _unlockedAt = _clock.GetTimestamp();
            if (_disposed) Forget();
            LockIfExpired();
        }
    }

    /// <summary>Returns false if the key is locked. The signature is null if the key does not support the algorithm.</summary>
    internal bool TrySign(string algorithm, byte[] data, out byte[]? signature)
    {
        lock (_lock)
        {
            LockIfExpired();
            signature = _key is null ? null : Sign(_key, algorithm, data);
            return _key is not null;
        }
    }

    internal static byte[]? Sign(PrivateKeyFile key, string algorithm, byte[] data) =>
        key.HostKeyAlgorithms.FirstOrDefault(a => a.Name == algorithm)?.Sign(data);

    /// <summary>Forgets the decrypted key. Has no effect on a key without a passphrase.</summary>
    public void LockNow()
    {
        lock (_lock) if (_retention is not null) Forget();
    }

    private void LockIfExpired()
    {
        if (_key is not null && Limit is { } limit && _clock.GetElapsedTime(_unlockedAt) >= limit) Forget();
    }

    private void Forget()
    {
        _key?.Dispose();
        _key = null;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            Forget();
        }
    }
}
