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

    /// <summary>Crash reports of Windows must not contain the heap, where passwords and keys can be.</summary>
    [ModuleInitializer]
    internal static void Apply() => _ = WerSetFlags(NoHeap);
}
