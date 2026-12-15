using System.Security.Cryptography;
using System.Text.Json;

namespace GrabSHell.Core.Updates;

public enum UpdateInterval { Weekly, Daily, Monthly, Never }

/// <summary>A newer version: where its installer is, and the size and SHA-256 it must have.</summary>
public sealed record UpdateInfo(Version Version, Uri Download, long Size, byte[] Sha256);

/// <summary>
/// Looks for a newer version. The server file is {"content": "...", "signature": "..."} in Base64, written by tools/sign-update.sh;
/// the content is {"product": "grabshell", "version": "1.2.0", "download": "https://...", "size": 123, "sha256": "..."}.
/// The product must match the folder of the file, so the signed file of another product (agent, keygen) is not accepted.
/// A manipulated web server therefore can neither announce an update nor hand out another installer (see UpdateDownloader).
/// Nothing is installed without asking the user. No data about the user or the computer is sent.
/// </summary>
public sealed class UpdateChecker(string url, string stateFile, HttpMessageHandler? handler = null, string publicKey = UpdatePublicKey.Pem)
{
    /// <summary>Address of the server file. An empty address switches the check off.</summary>
    public const string DefaultUrl = Server + "grabshell/latest.json";

    /// <summary>Each product has its own file: grabshell (complete package), agent (agent alone), keygen (portable file).</summary>
    public const string Server = "https://updates.grabdev.net/";

    private sealed record Envelope(byte[]? Content, byte[]? Signature);
    private sealed record Manifest(string? Product, string? Version, string? Download, long Size, string? Sha256);
    /// <summary>Date of the last successful check and the signed answer, so that another program can use it without asking again.</summary>
    private sealed record State(DateOnly LastCheck, string? Answer = null);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public bool IsConfigured => url.Length > 0;

    private State? LoadState()
    {
        try { return File.Exists(stateFile) ? JsonSerializer.Deserialize<State>(File.ReadAllText(stateFile)) : null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; } // damaged or busy: check again
    }

    public bool IsDue(UpdateInterval interval, DateOnly today)
    {
        if (!IsConfigured || interval == UpdateInterval.Never) return false;
        var state = LoadState();
        if (state is null || state.LastCheck > today) return true; // a date in the future means a changed clock
        return today >= interval switch
        {
            UpdateInterval.Daily => state.LastCheck.AddDays(1),
            UpdateInterval.Monthly => state.LastCheck.AddMonths(1),
            _ => state.LastCheck.AddDays(7),
        };
    }

    /// <summary>Returns null if the current version is up to date. Only successful checks count for the interval.</summary>
    /// <exception cref="HttpRequestException">The server could not be reached or its answer is invalid.</exception>
    public async Task<UpdateInfo?> CheckAsync(Version current, DateOnly today, CancellationToken ct = default)
    {
        var source = new Uri(url);
        if (source.Scheme != Uri.UriSchemeHttps) throw new HttpRequestException("HTTPS required");
        using var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = TimeSpan.FromSeconds(15);
        client.MaxResponseContentBufferSize = 64 * 1024;
        string answer;
        try { answer = await client.GetStringAsync(source, ct).ConfigureAwait(false); }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) { throw new HttpRequestException("Timeout", ex); }
        var latest = Parse(answer, source);
        AppPaths.WriteAtomic(stateFile, JsonSerializer.Serialize(new State(today, answer)));
        return Newer(latest, current);
    }

    /// <summary>
    /// The result of the last check, also of another program (GrabSHell and its agent share the file), without asking the server.
    /// The stored answer is checked again like a fresh one, so a changed file is ignored.
    /// </summary>
    public UpdateInfo? Cached(Version current)
    {
        if (!IsConfigured || LoadState()?.Answer is not { } answer) return null;
        try { return Newer(Parse(answer, new Uri(url)), current); }
        catch (HttpRequestException) { return null; }
    }

    private static UpdateInfo? Newer(UpdateInfo latest, Version current) => Normalize(latest.Version) > Normalize(current) ? latest : null;

    /// <exception cref="HttpRequestException">Not signed with the update key, or not a valid version file.</exception>
    private UpdateInfo Parse(string answer, Uri source)
    {
        Manifest? manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(Verify(answer), Json); }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException) { throw new HttpRequestException("Invalid answer", ex); }

        // The installer is downloaded and started, so it must come from the same server and be a plain .exe of limited size.
        if (!Version.TryParse(manifest?.Version, out var version) || !Uri.TryCreate(manifest.Download, UriKind.Absolute, out var download)
            || download.Scheme != Uri.UriSchemeHttps || !download.Host.Equals(source.Host, StringComparison.OrdinalIgnoreCase)
            || UpdateDownloader.FileName(download) is null || manifest.Size is <= 0 or > UpdateDownloader.MaxSize
            || manifest.Sha256 is not { Length: 64 } hex || !hex.All(Uri.IsHexDigit)
            || ProductOf(source) is not { } product || manifest.Product != product)
            throw new HttpRequestException("Invalid answer");
        return new(version, download, manifest.Size, Convert.FromHexString(hex));
    }

    private byte[] Verify(string answer)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(publicKey);
        return JsonSerializer.Deserialize<Envelope>(answer, Json) is { Content: { } content, Signature: { } signature }
               && key.VerifyData(content, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
            ? content : throw new HttpRequestException("Invalid signature");
    }

    /// <summary>"grabshell" for https://updates.grabdev.net/grabshell/latest.json.</summary>
    private static string? ProductOf(Uri source) => source.Segments is [.., var folder, _] && folder.Length > 1 ? folder.TrimEnd('/') : null;

    /// <summary>Otherwise 1.2 would be older than 1.2.0.0.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
}
