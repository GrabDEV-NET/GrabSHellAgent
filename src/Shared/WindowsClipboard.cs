using System.Runtime.InteropServices;
using System.Windows;

namespace GrabSHell.App;

/// <summary>The Windows clipboard can be locked by other programs at any time; that must not crash us.</summary>
internal static class WindowsClipboard
{
    public static string Get()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
        catch (COMException) { return ""; }
    }

    public static void Set(string text)
    {
        try { Clipboard.SetText(text); }
        catch (COMException) { }
    }
}
