using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace GrabSHell.Core.Localization;

/// <param name="Name">The language's own name, e.g. "Deutsch".</param>
public sealed record Language(string Code, string Name);

/// <summary>
/// User interface texts. The Windows display language is used unless the user chose another one;
/// English is the fallback. A new language only needs another file in Localization/Languages.
/// </summary>
public static class Texts
{
    private const string Prefix = "lang/";
    private static readonly Assembly Assembly = typeof(Texts).Assembly;
    private static Dictionary<string, string> _texts = Load("en");

    private static string ChoiceFile => AppPaths.File("language.txt");

    public static string Current { get; private set; } = "en";

    public static IReadOnlyList<Language> Languages { get; } =
    [
        .. Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(n => n[Prefix.Length..])
            .Select(code => (Code: code, Name: CultureInfo.GetCultureInfo(code).NativeName))
            .Select(l => new Language(l.Code, char.ToUpper(l.Name[0]) + l.Name[1..])).OrderBy(l => l.Name, StringComparer.Ordinal),
    ];

    public static Dictionary<string, string> Load(string code)
    {
        using var stream = Assembly.GetManifestResourceStream(Prefix + code)!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    public static void Initialize()
    {
        var choice = LoadChoice();
        Use(choice.Length > 0 ? choice : Match(CultureInfo.CurrentUICulture));
    }

    public static void Use(string code)
    {
        _texts = Load(code);
        Current = code;
    }

    /// <summary>Finds the closest language, e.g. de-AT → de, zh-TW → zh-Hant.</summary>
    public static string Match(CultureInfo culture)
    {
        for (var c = culture; c.Name.Length > 0; c = c.Parent)
        {
            var code = c.Name switch { "no" or "nn" => "nb", "zh" => "zh-Hans", var name => name };
            if (Languages.Any(l => l.Code == code)) return code;
        }
        return "en";
    }

    /// <summary>The language chosen by the user, or "" for the Windows language.</summary>
    public static string LoadChoice()
    {
        var code = File.Exists(ChoiceFile) ? File.ReadAllText(ChoiceFile).Trim() : "";
        return Languages.Any(l => l.Code == code) ? code : "";
    }

    public static void SaveChoice(string code) => AppPaths.WriteAtomic(ChoiceFile, code);

    public static string Get(string key, params object[] args) =>
        args.Length == 0 ? _texts[key] : string.Format(CultureInfo.CurrentCulture, _texts[key], args);
}
