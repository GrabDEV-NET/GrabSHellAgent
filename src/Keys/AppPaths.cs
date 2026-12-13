namespace GrabSHell.Core;

public static class AppPaths
{
    /// <summary>%APPDATA%\GrabSHell; can be redirected with GRABSHELL_DATA (portable use, tests).</summary>
    public static string DataDirectory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("GRABSHELL_DATA");
            return string.IsNullOrWhiteSpace(custom)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GrabSHell")
                : custom;
        }
    }

    public static string File(string name) => Path.Combine(DataDirectory, name);

    /// <summary>Writes to a temporary file first, so that a crash cannot leave a truncated file behind.</summary>
    internal static void WriteAtomic(string path, string content) => WriteAtomic(path, System.Text.Encoding.UTF8.GetBytes(content));

    internal static void WriteAtomic(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        System.IO.File.WriteAllBytes(temp, content);
        System.IO.File.Move(temp, path, overwrite: true);
    }
}
