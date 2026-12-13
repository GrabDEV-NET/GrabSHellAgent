using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace GrabSHell.Core.Updates;

/// <summary>
/// Downloads the installer of an update and checks it against the size and SHA-256 from the signed server file.
/// The result is returned as an open, read-only handle that lets nobody else write: the file cannot be exchanged
/// between the check and the start of the installer. A file that does not match is deleted.
/// </summary>
public static partial class UpdateDownloader
{
    /// <summary>Upper limit for an installer, also when the server file names a larger one.</summary>
    public const long MaxSize = 1L << 30;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\.exe$")]
    private static partial Regex SafeName();

    /// <summary>Folder for downloaded installers; only the newest one is kept.</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GrabSHell", "Updates");

    /// <summary>The file name from the address, or null if it is not a plain name of an .exe file.</summary>
    public static string? FileName(Uri download)
    {
        var name = Uri.UnescapeDataString(download.Segments[^1]);
        return SafeName().IsMatch(name) && !name.Contains("..") ? name : null;
    }

    /// <summary>Downloads and checks the installer. Progress is reported from 0 to 1.</summary>
    /// <exception cref="HttpRequestException">The server could not be reached or refused the file.</exception>
    /// <exception cref="InvalidDataException">The file has another size or content than the signed server file says.</exception>
    public static async Task<FileStream> DownloadAsync(UpdateInfo update, string directory, IProgress<double>? progress = null,
        HttpMessageHandler? handler = null, CancellationToken ct = default)
    {
        if (update.Download.Scheme != Uri.UriSchemeHttps || FileName(update.Download) is not { } name || update.Size is <= 0 or > MaxSize)
            throw new InvalidDataException("Invalid update");
        Directory.CreateDirectory(directory);
        foreach (var old in Directory.EnumerateFiles(directory))
            try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { } // still running: removed next time

        var target = Path.Combine(directory, name);
        var part = target + ".part";
        try
        {
            using (var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false))
            {
                client.Timeout = TimeSpan.FromMinutes(30);
                using var response = await client.GetAsync(update.Download, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is { } length && length != update.Size) throw new InvalidDataException("Wrong size");
                await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > update.Size) throw new InvalidDataException("Wrong size");
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    progress?.Report((double)total / update.Size);
                }
                if (total != update.Size) throw new InvalidDataException("Wrong size");
            }
            File.Move(part, target, overwrite: true);

            // Checked on the handle that is kept open, so the checked file is the one that will be started.
            var handle = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (handle.Length != update.Size || !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(handle, ct).ConfigureAwait(false), update.Sha256))
                    throw new InvalidDataException("Wrong checksum");
                handle.Position = 0;
                return handle;
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            Delete(part, target);
            throw new HttpRequestException("Timeout", ex);
        }
        catch
        {
            Delete(part, target);
            throw;
        }
    }

    private static void Delete(params string[] files)
    {
        foreach (var file in files)
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
