using System.Text.Json.Serialization;
using GrabSHell.Core.Keys;

namespace GrabSHell.Core.Agent;

/// <summary>A key in the list of the agent. The key file itself stays where it is, and a passphrase is never stored.</summary>
public sealed record StoredKey
{
    public required string Path { get; init; }
    public bool Confirm { get; init; }
    public bool Released { get; init; }
    /// <summary>Lets the agent offer a locked key. Missing in entries of older versions.</summary>
    public byte[]? PublicKey { get; init; }
    public string? Name { get; init; }
    /// <summary>Null for a key without a passphrase.</summary>
    public KeyRetention? Retention { get; init; }

    /// <summary>Only for reading files of older versions, which stored it. Without a getter it can never be written again.</summary>
    public string? Passphrase { init => OldPassphrase = value; }
    [JsonIgnore]
    public string? OldPassphrase { get; private init; }

    public static StoredKey From(AgentKey key) =>
        new() { Path = key.Path, Confirm = key.Confirm, Released = key.Released, PublicKey = key.PublicBlob, Name = key.Name, Retention = key.Retention };

    /// <summary>Uses the passphrase of an older version one last time, to learn the public key, and drops it in any case.</summary>
    public StoredKey WithoutPassphrase()
    {
        if (string.IsNullOrEmpty(OldPassphrase)) return this with { OldPassphrase = null };
        try
        {
            using var key = AgentKey.Unlocked(KeyTool.Open(Path, OldPassphrase), Path, Confirm, AgentKey.DefaultRetention);
            return From(key);
        }
        catch (Exception) { return this with { OldPassphrase = null }; } // e.g. file moved: has to be added again
    }

    /// <summary>A key with a passphrase is locked at first, and its file is not needed before the first use.</summary>
    public AgentKey Load()
    {
        var key = Create();
        key.Released = Released;
        return key;
    }

    private AgentKey Create()
    {
        if (Retention is null)
        {
            if (KeyTool.OpenPlain(Path) is { } plain) return new AgentKey(plain, Path, Confirm);
            if (PublicKey is null) KeyTool.Open(Path, null).Dispose(); // reports the missing passphrase
        }
        return new AgentKey(Path, PublicKey!, Name ?? System.IO.Path.GetFileName(Path), Confirm, Retention ?? AgentKey.DefaultRetention);
    }

    /// <summary>The generated version would print everything, e.g. into a log.</summary>
    public override string ToString() => Path;
}
