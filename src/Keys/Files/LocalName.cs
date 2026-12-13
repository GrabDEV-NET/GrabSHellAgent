namespace GrabSHell.Core.Files;

/// <summary>
/// Turns file names sent by a server into safe Windows names. The server is not trusted: names
/// like "..\..\autostart.bat", "file:stream" or "CON" must not leave the target folder or reach a device.
/// </summary>
public static class LocalName
{
    private const string Invalid = "<>:\"/\\|?*";
    private const int MaxLength = 200; // Windows allows 255 including our additions
    private static readonly HashSet<string> Devices = new(
        ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", .. "0123456789¹²³".SelectMany(d => new[] { "COM" + d, "LPT" + d })],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Invisible characters that change the direction of text: they make "invoice[RLO]txt.exe" look like "invoiceexe.txt".</summary>
    public static bool IsDirectionMark(char c) => c is '\u061c' or '\u200e' or '\u200f' or (>= '\u202a' and <= '\u202e') or (>= '\u2066' and <= '\u2069');

    public static string Make(string name)
    {
        if (name.Length > MaxLength)
        {
            var extension = Path.GetExtension(name);
            if (extension.Length > 20) extension = "";
            name = name[..(MaxLength - extension.Length)] + extension;
        }
        var safe = string.Concat(name.Select(c => char.IsControl(c) || IsDirectionMark(c) || Invalid.Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        if (safe.Length == 0) return "_";
        return Devices.Contains(safe.Split('.')[0].TrimEnd()) ? "_" + safe : safe;
    }
}
