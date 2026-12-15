using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Windows functions are only loaded from System32, never from the program folder or the current directory.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace GrabSHell.App;

internal static class ProcessHardening
{
    private const uint NoHeap = 1;

    [DllImport("kernel32")]
    private static extern int WerSetFlags(uint flags);

    private const uint SearchDefaultDirs = 0x1000; // program folder, System32 and folders added on purpose; not the current folder or PATH
    private const int ImageLoadPolicy = 10;
    private const uint NoLowLabelImages = 2, PreferSystem32 = 4;

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetDefaultDllDirectories(uint flags);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetProcessMitigationPolicy(int policy, ref uint value, nint size);

    /// <summary>
    /// Crash reports of Windows must not contain the heap, where passwords and keys can be. DLLs that Windows loads by name
    /// are only searched in the program folder and System32, and no DLL is loaded from places that sandboxed (low integrity)
    /// programs can write to. Programs on a network share keep working (no "remote images" rule). See Apply for the rest.
    /// </summary>
    [ModuleInitializer]
    internal static void Apply()
    {
        _ = WerSetFlags(NoHeap);
        _ = SetDefaultDllDirectories(SearchDefaultDirs);
        uint images = NoLowLabelImages | PreferSystem32;
        _ = SetProcessMitigationPolicy(ImageLoadPolicy, ref images, sizeof(uint));
        // Every DLL at a random address, also one built without ASLR (bottom-up randomization can only be set at the start)
        uint aslr = ForceRelocateImages;
        _ = SetProcessMitigationPolicy(AslrPolicy, ref aslr, sizeof(uint));
    }

    // Not set: ExtensionPointDisable. It also blocks the in-process hooks of screen readers and dictation software
    // (NVDA, JAWS, Dragon), and a keylogger of the user does not need them (low-level hooks, raw input).
    private const int AslrPolicy = 1;
    private const uint ForceRelocateImages = 2;
}
