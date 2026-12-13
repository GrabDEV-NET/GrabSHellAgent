using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace GrabSHell.Core.Agent;

/// <summary>
/// Signs with private keys, which the protocol never hands out: it only offers the public keys and signatures.
/// </summary>
/// <param name="confirm">Asks the user whether a program may use the key.</param>
/// <param name="unlock">Asks for the passphrase and returns the decrypted key, or null if the user refuses.</param>
/// <remarks>Both functions may block for as long as the user needs, so <see cref="Handle"/> must not run on the thread of the windows.</remarks>
public sealed class KeyAgent(Func<AgentKey, bool> confirm, Func<AgentKey, PrivateKeyFile?>? unlock = null)
{
    /// <summary>A passphrase was entered. Raised on any thread.</summary>
    public event Action? Unlocked;

    private readonly Lock _lock = new();
    private readonly List<AgentKey> _keys = [];

    public IReadOnlyList<AgentKey> Keys
    {
        get { lock (_lock) return [.. _keys]; }
    }

    /// <summary>Adds a key at the end; a key that is already loaded is replaced in its place.</summary>
    public void Add(AgentKey key)
    {
        lock (_lock)
        {
            int place = _keys.FindIndex(k => k == key || k.PublicBlob.AsSpan().SequenceEqual(key.PublicBlob));
            foreach (var old in _keys.Where(k => k != key && k.PublicBlob.AsSpan().SequenceEqual(key.PublicBlob)).ToList())
            {
                _keys.Remove(old);
                old.Dispose();
            }
            _keys.Remove(key);
            _keys.Insert(place < 0 ? _keys.Count : Math.Min(place, _keys.Count), key);
        }
    }

    /// <summary>
    /// Moves a key by <paramref name="offset"/> places. Clients and servers try the keys in this order, and many servers
    /// close the connection after about six refused keys ("Too many authentication failures").
    /// </summary>
    /// <returns>False if the key is not in the list or would leave it.</returns>
    public bool Move(AgentKey key, int offset)
    {
        lock (_lock)
        {
            int from = _keys.IndexOf(key), to = from + offset;
            if (from < 0 || offset == 0 || to < 0 || to >= _keys.Count) return false;
            _keys.RemoveAt(from);
            _keys.Insert(to, key);
            return true;
        }
    }

    public void Remove(AgentKey key)
    {
        lock (_lock) _keys.Remove(key);
    }

    /// <summary>Answers one protocol message (without the length prefix).</summary>
    public byte[] Handle(ReadOnlySpan<byte> request)
    {
        try
        {
            if (request.IsEmpty) return [AgentMessage.Failure];
            return request[0] switch
            {
                AgentMessage.RequestIdentities => ListKeys(Keys),
                AgentMessage.SignRequest => Sign(request[1..]),
                AgentMessage.Extension => Extension(request[1..]),
                _ => [AgentMessage.Failure], // adding, removing and locking is only possible in the window
            };
        }
        catch (Exception ex) when (ex is FormatException or SshException or ObjectDisposedException
                                       or System.Security.Cryptography.CryptographicException)
        {
            return [AgentMessage.Failure];
        }
    }

    /// <summary>For requests of the browser extension, or null.</summary>
    public WebLogin? WebLogin { get; set; }

    private byte[] Extension(ReadOnlySpan<byte> body)
    {
        var reader = new WireReader(body);
        return Encoding.UTF8.GetString(reader.Bytes()) switch
        {
            AgentMessage.ReleasedKeys or AgentMessage.OldReleasedKeys => ListKeys([.. Keys.Where(k => k.Released)]),
            AgentMessage.WebLogin or AgentMessage.OldWebLogin when WebLogin is { } web => new WireWriter(AgentMessage.Success).Bytes(Encoding.UTF8.GetBytes(web.Handle(reader.Bytes()))).ToArray(),
            _ => [AgentMessage.Failure],
        };
    }

    private static byte[] ListKeys(IReadOnlyList<AgentKey> keys)
    {
        var writer = new WireWriter(AgentMessage.Identities).UInt32((uint)keys.Count);
        foreach (var key in keys) writer.Bytes(key.PublicBlob).Bytes(Encoding.UTF8.GetBytes(key.Name));
        return writer.ToArray();
    }

    private byte[] Sign(ReadOnlySpan<byte> body)
    {
        var reader = new WireReader(body);
        byte[] blob = reader.Bytes(), data = reader.Bytes();
        uint flags = reader.UInt32();
        var key = Keys.FirstOrDefault(k => k.PublicBlob.AsSpan().SequenceEqual(blob));
        return key is not null && Sign(key, data, flags, confirmed: false) is { } signature ? new WireWriter(AgentMessage.SignResponse).Bytes(signature).ToArray() : [AgentMessage.Failure];
    }

    /// <summary>The user has already agreed to this use. A locked key still asks for its passphrase. Null if that is refused.</summary>
    internal byte[]? SignConfirmed(AgentKey key, byte[] data)
    {
        try { return Sign(key, data, AgentMessage.RsaSha512, confirmed: true); }
        catch (Exception ex) when (ex is SshException or ObjectDisposedException or System.Security.Cryptography.CryptographicException) { return null; }
    }

    private byte[]? Sign(AgentKey key, byte[] data, uint flags, bool confirmed)
    {
        var name = key.Type != "ssh-rsa" ? key.Type
            : (flags & AgentMessage.RsaSha512) != 0 ? "rsa-sha2-512"
            : (flags & AgentMessage.RsaSha256) != 0 ? "rsa-sha2-256" : "ssh-rsa";
        // SHA-1 is outdated, but some devices (e.g. older routers) know nothing else: never without asking.
        bool ask = !confirmed && (key.Confirm || name == "ssh-rsa");
        if (!ask && key.TrySign(name, data, out var signature)) return signature;
        lock (key.Asking)
        {
            if (key.IsUnlocked) // perhaps only since another program has asked
            {
                if (ask && !confirm(key)) return null;
                if (key.TrySign(name, data, out signature)) return signature;
            }
            if (unlock?.Invoke(key) is not { } opened) return null; // entering the passphrase is also the permission
            try { signature = AgentKey.Sign(opened, name, data); }
            finally { key.Keep(opened); }
        }
        Unlocked?.Invoke();
        return signature;
    }
}
