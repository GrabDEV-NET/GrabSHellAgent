using System.IO;
using System.Net.Http;
using System.Windows;
using GrabSHell.Core;
using GrabSHell.Core.Updates;

namespace GrabSHell.App;

/// <summary>
/// The manual and automatic update of all three programs. What is updated depends on how the program was installed:
/// next to GrabSHell it is the complete package, otherwise the agent alone, or the portable GrabKEYgen file.
/// </summary>
internal static class UpdateFlow
{
    /// <summary>Product name on the server and for the user, and whether the update is a portable file instead of an installer.</summary>
    public static (string Key, string Name, bool Portable) Target { get; } = Find();

    private static (string, string, bool) Find()
    {
        var program = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "GrabSHell.exe"))) return ("grabshell", "GrabSHell", false);
        if (program.Equals("GrabSHellAgent", StringComparison.OrdinalIgnoreCase)) return ("agent", "GrabSHellAgent", false);
        return ("keygen", "GrabKEYgen", true);
    }

    public static UpdateChecker Checker { get; } = new(UpdateChecker.Server + Target.Key + "/latest.json", AppPaths.File($"update-{Target.Key}.json"));

    /// <summary>Name of the running program, which is closed for an installation.</summary>
    private static string Program => Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "GrabSHell");

    /// <summary>Null if up to date; the text for the user otherwise.</summary>
    /// <exception cref="HttpRequestException">Server not reachable or answer invalid.</exception>
    public static Task<UpdateInfo?> CheckAsync(CancellationToken ct = default) =>
        Checker.CheckAsync(Product.Version, DateOnly.FromDateTime(DateTime.Today), ct);

    public static string UpToDate => T.S("update_none", Target.Name);

    /// <summary>
    /// Asks, downloads and checks. An installer is started, and the caller closes the program afterwards (returns true).
    /// A portable file is saved in Downloads and shown in Explorer (returns false).
    /// </summary>
    public static async Task<bool> RunAsync(Window owner, UpdateInfo update, Action<string> status, CancellationToken ct)
    {
        int megabytes = (int)(update.Size / (1024 * 1024));
        var question = Target.Portable
            ? T.S("update_confirm_portable", update.Version, megabytes, Target.Name)
            : T.S("update_confirm", update.Version, megabytes, Target.Name, Program);
        if (!Notice.Confirm(owner, question, title: T.S("update_install"))) return false;
        FileStream? file = null;
        try
        {
            var progress = new Progress<double>(p => status(T.S("update_downloading", (int)(p * 100))));
            file = await UpdateDownloader.DownloadAsync(update, UpdateDownloader.DefaultDirectory, progress, ct: ct);
            if (Target.Portable)
            {
                var target = Path.Combine(Downloads, Path.GetFileName(file.Name));
                await using (var copy = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None)) await file.CopyToAsync(copy, ct);
                status(T.S("update_saved", target));
                System.Diagnostics.Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), ["/select,", target])?.Dispose();
                return false;
            }
            status(T.S("update_starting"));
            // The file stays open read-only until the installer runs; Windows asks for administrator rights.
            // The agent ends itself after this, so the installer would not see it running: /STARTAGENT asks it to start the agent again.
            var arguments = Program.Equals("GrabSHellAgent", StringComparison.OrdinalIgnoreCase) ? "/STARTAGENT" : "";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file.Name) { UseShellExecute = true, Arguments = arguments })?.Dispose();
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (InvalidDataException) { status(T.S("update_corrupt")); return false; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException) { status(T.S("update_failed")); return false; }
        catch (System.ComponentModel.Win32Exception ex) { status(T.S(ex.NativeErrorCode == 1223 ? "update_cancelled" : "update_failed")); return false; } // 1223: administrator rights refused
        finally { file?.Dispose(); }
    }

    /// <summary>The Downloads folder of the user (a known folder, may be moved to another drive).</summary>
    private static string Downloads
    {
        get
        {
            var folder = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var path) == 0 ? path : null;
            return Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out string path);
}
