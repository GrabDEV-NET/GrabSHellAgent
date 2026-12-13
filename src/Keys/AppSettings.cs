using System.Text.Json;
using System.Text.Json.Serialization;
using GrabSHell.Core.Updates;

namespace GrabSHell.Core;

/// <summary>Appearance settings, shared by all GrabSHell programs.</summary>
public sealed record AppSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, IgnoreReadOnlyProperties = true, Converters = { new JsonStringEnumConverter() } };
    private static string FilePath => AppPaths.File("settings.json");

    public static IReadOnlyList<int> FontSizes { get; } = [10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28];

    public ThemeChoice Theme { get; init; } = ThemeChoice.System;
    /// <summary>The own design; null until it was chosen for the first time.</summary>
    public ThemeColors? CustomTheme { get; init; }
    public int FontSize { get; init; } = 14;
    public UpdateInterval Updates { get; init; } = UpdateInterval.Weekly;
    /// <summary>
    /// Open folders of the sidebar (session folders, and groups of the server lists with the prefix "db:"). Folders that are not listed are closed,
    /// so a lost or reset state never opens everything. Null until the first change: then <see cref="ClosedFolders"/> of older versions applies.
    /// </summary>
    public IReadOnlyList<string>? OpenFolders { get; init; }
    /// <summary>Closed folders, as saved by version 0.1.12 and older; only read for the change to <see cref="OpenFolders"/>.</summary>
    public IReadOnlyList<string>? ClosedFolders { get; init; }
    /// <summary>Folded sections of the sidebar: "servers", "wsl", "serial", "local".</summary>
    public IReadOnlyList<string>? FoldedSections { get; init; }
    /// <summary>The sidebar is at the end side of the terminals: on the right, or on the left in right-to-left languages.</summary>
    public bool SidebarRight { get; init; }
    /// <summary>The sidebar is folded away; a button in the status bar brings it back.</summary>
    public bool SidebarCollapsed { get; init; }
    /// <summary>Width of the sidebar in pixels as the user dragged it; null for the default.</summary>
    public double? SidebarWidth { get; init; }
    /// <summary>Local shells that the sidebar does not show: their names, and "WSL" for all distributions.</summary>
    public IReadOnlyList<string>? HiddenShells { get; init; }

    /// <summary>
    /// Settings of a single program that the others do not know (GrabSHell: "SerialPorts"). They are kept as they are, so a
    /// program that saves the file never loses them. Read and change them with <see cref="Get{T}"/> and <see cref="With{T}"/>.
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? Other { get; init; }

    public T? Get<T>(string name) where T : class =>
        Other is not null && Other.TryGetValue(name, out var value) ? value.Deserialize<T>(Json) : null;

    public AppSettings With<T>(string name, T value) =>
        this with { Other = new Dictionary<string, JsonElement>(Other ?? new Dictionary<string, JsonElement>()) { [name] = JsonSerializer.SerializeToElement(value, Json) } };

    /// <summary>A damaged file must not prevent the start; the defaults apply then.</summary>
    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath)) : new();
        }
        catch (JsonException) { return new(); }
    }

    internal static AppSettings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<AppSettings>(json, Json) ?? new();
        return s with { FontSize = Math.Clamp(s.FontSize, FontSizes[0], FontSizes[^1]) };
    }

    internal string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Nothing is saved.</summary>
    public static bool ReadOnly { get; set; }

    public void Save()
    {
        if (!ReadOnly) AppPaths.WriteAtomic(FilePath, ToJson());
    }
}
