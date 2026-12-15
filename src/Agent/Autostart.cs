using Microsoft.Win32;

namespace GrabSHell.Agent;

/// <summary>Start with Windows, for the current user only (no administrator rights needed).</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "GrabSHellAgent";
    // In the package the folder changes with every update, the alias stays
    private static string Command => $"\"{(GrabSHell.App.AppPackage.IsPackaged ? GrabSHell.App.AppPackage.Alias("GrabSHellAgent.exe") : Environment.ProcessPath)}\" --tray";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) as string == Command;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
