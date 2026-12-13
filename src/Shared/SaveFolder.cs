using System.IO;

namespace GrabSHell.App;

/// <summary>
/// "Controlled folder access" of Windows (ransomware protection) lets unknown programs not write into Documents, Desktop and
/// similar folders. Files are therefore saved in Downloads by default, and the errors of Windows are explained.
/// </summary>
internal static class SaveFolder
{
    public static string Default => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private static readonly Environment.SpecialFolder[] Protected =
    [
        Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures,
        Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.Favorites,
    ];

    /// <param name="path">File or folder that could not be written.</param>
    public static string Explain(Exception ex, string path)
    {
        // Depending on the function, Windows reports a blocked file as "access denied" or as "not found".
        bool blocked = ex is UnauthorizedAccessException or FileNotFoundException && Protected.Select(Environment.GetFolderPath)
            .Any(f => f.Length > 0 && (path + "\\").StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        return blocked ? T.S("folder_blocked") : ex.Message;
    }
}
