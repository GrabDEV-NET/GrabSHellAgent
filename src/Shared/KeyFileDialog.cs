using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace GrabSHell.App;

internal static class KeyFileDialog
{
    /// <summary>Lets the user pick a private key, starting in the .ssh folder. Null if cancelled.</summary>
    public static string? Ask(Window owner) => Ask(owner, false).FirstOrDefault();

    /// <summary>The same for several keys at once. Empty if cancelled.</summary>
    public static string[] AskMany(Window owner) => Ask(owner, true);

    private static string[] Ask(Window owner, bool many)
    {
        var dialog = new OpenFileDialog { Filter = $"{T.S("all_files")}|*.*|{T.S("putty_keys")}|*.ppk", Multiselect = many };
        var ssh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        if (Directory.Exists(ssh)) dialog.InitialDirectory = ssh;
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : [];
    }
}
