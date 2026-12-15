using System.IO;
using System.Runtime.InteropServices;

namespace GrabSHell.App;

/// <summary>
/// Installed as an MSIX package (Microsoft Store). Windows then updates the program, and it lives in a folder whose name
/// changes with every version; other programs (browsers, autostart) reach it through the aliases of the package.
/// </summary>
internal static class AppPackage
{
    private const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE

    public static bool IsPackaged { get; } = Check();

    private static bool Check()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(8)) return false;
        int length = 0;
        try { return GetCurrentPackageFullName(ref length, null) != NoPackage; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>The alias that Windows creates for a program of the package (uap3:AppExecutionAlias); the path stays the same across updates.</summary>
    public static string Alias(string program) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", program);

    /// <summary>The page of GrabSHellAgent in the Microsoft Store, a product of its own there.</summary>
    public const string AgentInStore = "ms-windows-store://pdp/?ProductId=9N7JLNZJLWRB";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? name);
}
