using System.Buffers.Binary;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Prng;

namespace GrabSHell.Core.Keys;

/// <summary>Collects positions and times of mouse movements. Not for use by several threads.</summary>
public sealed class MouseEntropy : IDisposable
{
    private const int Enough = 400;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
    private (double X, double Y) _last = (double.NaN, double.NaN);
    private int _count;

    /// <summary>From 0 to 1. It is only a goal for the display: any amount may be used.</summary>
    public double Progress => Math.Min(1, (double)_count / Enough);

    public void Add(double x, double y, long time)
    {
        if (_last == (x, y)) return;
        _last = (x, y);
        _count++;
        Span<byte> data = stackalloc byte[24];
        BinaryPrimitives.WriteDoubleLittleEndian(data, x);
        BinaryPrimitives.WriteDoubleLittleEndian(data[8..], y);
        BinaryPrimitives.WriteInt64LittleEndian(data[16..], time);
        _hash.AppendData(data);
    }

    /// <summary>Returns what was collected and starts again, or null if there was nothing.</summary>
    public byte[]? Take()
    {
        var result = _hash.GetHashAndReset();
        return Interlocked.Exchange(ref _count, 0) > 0 ? result : null;
    }

    public void Dispose() => _hash.Dispose();
}

/// <summary>
/// The random numbers of the operating system, XORed with a stream derived from additional data. The result is at least as
/// good as the numbers of the system, also if the additional data is worthless or known to somebody.
/// </summary>
internal sealed class MixedRandom(byte[] extra, Action<byte[]>? system = null) : IRandomGenerator
{
    private readonly Action<byte[]> _system = system ?? (bytes => RandomNumberGenerator.Fill(bytes));
    private long _block;

    public void NextBytes(Span<byte> bytes)
    {
        var random = new byte[bytes.Length];
        _system(random);
        Span<byte> counter = stackalloc byte[8], stream = stackalloc byte[HMACSHA512.HashSizeInBytes];
        for (int i = 0; i < bytes.Length; i++)
        {
            int at = i % stream.Length;
            if (at == 0)
            {
                BinaryPrimitives.WriteInt64LittleEndian(counter, _block++);
                HMACSHA512.HashData(extra, counter, stream);
            }
            bytes[i] = (byte)(random[i] ^ stream[at]);
        }
        CryptographicOperations.ZeroMemory(random);
        CryptographicOperations.ZeroMemory(stream);
    }

    public void NextBytes(byte[] bytes) => NextBytes(bytes.AsSpan());
    public void NextBytes(byte[] bytes, int start, int len) => NextBytes(bytes.AsSpan(start, len));
    public void AddSeedMaterial(byte[] seed) { }
    public void AddSeedMaterial(ReadOnlySpan<byte> seed) { }
    public void AddSeedMaterial(long seed) { }
}
