using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using GrabSHell.App;
using GrabSHell.Core;
using Microsoft.Win32;

namespace GrabSHell.Agent;

/// <summary>
/// In the MSIX package the agent registers the bridge for the browser extension itself, for the current user: there is no installer
/// that writes HKLM. The manifests point to the alias of the bridge, which stays the same across updates of the package.
/// Needs writes outside the package (desktop6:RegistryWriteVirtualization/FileSystemWriteVirtualization disabled), otherwise
/// the browsers would not see them.
/// </summary>
internal static class BrowserBridge
{
    private const string Name = "net.grabdev.grabshell", OldName = "net.grablabs.grabshell"; // the old name for extensions that are not updated yet

    private static readonly (string Key, string Name, string File)[] Hosts =
    [
        (@"Software\Mozilla\NativeMessagingHosts", Name, "GrabSHellBridge.firefox.json"),
        (@"Software\Google\Chrome\NativeMessagingHosts", Name, "GrabSHellBridge.chrome.json"),
        (@"Software\Microsoft\Edge\NativeMessagingHosts", Name, "GrabSHellBridge.chrome.json"),
        (@"Software\Mozilla\NativeMessagingHosts", OldName, "GrabSHellBridge.firefox-old.json"),
        (@"Software\Google\Chrome\NativeMessagingHosts", OldName, "GrabSHellBridge.chrome-old.json"),
        (@"Software\Microsoft\Edge\NativeMessagingHosts", OldName, "GrabSHellBridge.chrome-old.json"),
    ];

    public static void Register()
    {
        if (!AppPackage.IsPackaged) return; // the installer registers it for all users
        try
        {
            var bridge = AppPackage.Alias("GrabSHellBridge.exe");
            var folder = AppPaths.File("bridge");
            Directory.CreateDirectory(folder);
            foreach (var (key, name, file) in Hosts)
            {
                var source = Path.Combine(AppContext.BaseDirectory, file);
                if (!File.Exists(source)) continue;
                var manifest = JsonNode.Parse(File.ReadAllText(source))!.AsObject();
                manifest["path"] = bridge;
                var text = manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                var target = Path.Combine(folder, file);
                if (!File.Exists(target) || File.ReadAllText(target) != text) File.WriteAllText(target, text);
                using var entry = Registry.CurrentUser.CreateSubKey($@"{key}\{name}");
                if (entry.GetValue("") as string != target) entry.SetValue("", target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException) { } // the agent works without it
    }
}
