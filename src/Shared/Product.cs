using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using GrabSHell.Core.Localization;

namespace GrabSHell.App;

/// <summary>Version, copyright and legal texts of the running program.</summary>
internal static class Product
{
    private static readonly Assembly Program = typeof(Product).Assembly;

    public static Version Version { get; } = Program.GetName().Version!;

    /// <summary>Version and the commit it was built from, with "-dirty" if there were changes: "0.1.5 (1a2b3c4)".</summary>
    public static string Build { get; } = Program.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
        ?.InformationalVersion.Split('+') is [var version, var commit] ? $"{version} ({(commit.Length == 40 ? commit[..7] : commit)})" : Version.ToString(3);

    public static string? Copyright { get; } = Program.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;

    /// <summary>The legal texts exist in German (binding) and English.</summary>
    public static IEnumerable<TabItem> LegalPages(params string[] names)
    {
        var language = Texts.Current == "de" ? "de" : "en";
        return names.Select(name => new TabItem { Header = T.S(name), Content = TextPage(name == "third_party" ? "third-party" : $"{name}.{language}") });
    }

    /// <summary>A legal text in the language of the program: "terms", "disclaimer", "privacy" or "third_party".</summary>
    public static string LegalText(string name)
    {
        var file = name == "third_party" ? "third-party" : $"{name}.{(Texts.Current == "de" ? "de" : "en")}";
        using var reader = new StreamReader(Program.GetManifestResourceStream("legal/" + file + ".txt")!);
        return reader.ReadToEnd();
    }

    private static TextBox TextPage(string name)
    {
        using var reader = new StreamReader(Program.GetManifestResourceStream("legal/" + name + ".txt")!);
        return new TextBox
        {
            Text = reader.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(12), Margin = new Thickness(4),
        };
    }
}
