using System.Buffers.Binary;

namespace GrabSHell.Core.Agent;

/// <summary>Reads the length-prefixed fields of the SSH agent protocol. Input is untrusted.</summary>
internal ref struct WireReader(ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> _rest = data;

    public uint UInt32()
    {
        if (_rest.Length < 4) throw new FormatException("Truncated agent message");
        uint value = BinaryPrimitives.ReadUInt32BigEndian(_rest);
        _rest = _rest[4..];
        return value;
    }

    public byte[] Bytes()
    {
        uint length = UInt32();
        if (length > _rest.Length) throw new FormatException("Truncated agent message");
        var value = _rest[..(int)length].ToArray();
        _rest = _rest[(int)length..];
        return value;
    }
}

internal sealed class WireWriter
{
    private readonly MemoryStream _stream = new();

    public WireWriter(byte type) => _stream.WriteByte(type);

    public WireWriter UInt32(uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        _stream.Write(buffer);
        return this;
    }

    public WireWriter Bytes(ReadOnlySpan<byte> value)
    {
        UInt32((uint)value.Length);
        _stream.Write(value);
        return this;
    }

    public byte[] ToArray() => _stream.ToArray();
}

/// <summary>Message numbers and framing (draft-ietf-sshm-ssh-agent).</summary>
internal static class AgentMessage
{
    public const byte Failure = 5, Success = 6, RequestIdentities = 11, Identities = 12, SignRequest = 13, SignResponse = 14, Extension = 27;
    /// <summary>Own extension: asks for the keys that may be forwarded in all sessions. The answer is the same as for a list of all keys.</summary>
    public const string ReleasedKeys = "released-keys@grabdev.net";
    /// <summary>Own extension: a request of the browser extension as JSON, see <see cref="WebLogin"/>.</summary>
    public const string WebLogin = "web-login@grabdev.net";
    /// <summary>The names up to 0.1.15: the agent still answers them, and the clients fall back to them for an older agent.</summary>
    public const string OldReleasedKeys = "released-keys@grablabs.net", OldWebLogin = "web-login@grablabs.net";
    public const uint RsaSha256 = 2, RsaSha512 = 4;
    public const int MaxLength = 256 * 1024;

    /// <summary>Returns null when the other side has closed the connection.</summary>
    public static async Task<byte[]?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[4];
        int n = await stream.ReadAtLeastAsync(header, 4, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        if (n < 4) return null;
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length is 0 or > MaxLength) throw new FormatException("Invalid agent message length");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, ct).ConfigureAwait(false);
        return body;
    }

    public static async Task WriteAsync(Stream stream, byte[] body, CancellationToken ct)
    {
        var message = new byte[4 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(message, (uint)body.Length);
        body.CopyTo(message, 4);
        await stream.WriteAsync(message, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }
}
