namespace GrabSHell.Core;

public enum ThemeChoice { System, Light, Dark, Neon, Synthwave, Matrix, Amber, Custom }

/// <summary>Colours of a futuristic or an own design, as "#RRGGBB". Wrong values, e.g. from an edited file, become those of Neon.</summary>
public sealed record ThemeColors
{
    /// <summary>Glowing edges, symbols and the cursor.</summary>
    public string Accent { get; init => field = Valid(value, "#22D3F5"); } = "#22D3F5";
    public string Button { get; init => field = Valid(value, "#0B5FE0"); } = "#0B5FE0";
    public string Background { get; init => field = Valid(value, "#0D1A24"); } = "#0D1A24";
    public string Terminal { get; init => field = Valid(value, "#080F1A"); } = "#080F1A";
    public string Text { get; init => field = Valid(value, "#D8E8F2"); } = "#D8E8F2";
    public bool Glow { get; init; } = true;

    private static string Valid(string? value, string fallback) => Rgb.TryParse(value, out var color) ? color.ToString() : fallback;

    public static IReadOnlyDictionary<ThemeChoice, ThemeColors> Presets { get; } = new Dictionary<ThemeChoice, ThemeColors>
    {
        [ThemeChoice.Neon] = new(),
        [ThemeChoice.Synthwave] = new() { Accent = "#FF4FD8", Button = "#7A2BE0", Background = "#1B1030", Terminal = "#120A22", Text = "#F0E0FF" },
        [ThemeChoice.Matrix] = new() { Accent = "#33FF77", Button = "#0F7A38", Background = "#07140C", Terminal = "#030A05", Text = "#7CF5A0" },
        [ThemeChoice.Amber] = new() { Accent = "#FFB020", Button = "#9A5B00", Background = "#1A1208", Terminal = "#0E0904", Text = "#FFCE80" },
    };

    private static Rgb Parse(string value) => Rgb.TryParse(value, out var color) ? color : default;

    // What is really drawn. Any choice has to stay readable, otherwise the settings could not be found again.

    /// <summary>The texts of the windows are white or black, so medium colours are made darker or lighter.</summary>
    public Rgb BackgroundColor
    {
        get
        {
            var color = Parse(Background);
            var text = color.TextOn;
            var away = text == Rgb.White ? Rgb.Black : Rgb.White;
            for (int i = 0; i < 20; i++)
                if (color.Mix(away, i / 20.0) is var c && c.Contrast(text) >= 10) return c;
            return away;
        }
    }

    public bool IsDark => BackgroundColor.TextOn == Rgb.White;
    public Rgb ButtonColor => Parse(Button);
    public Rgb AccentColor => Parse(Accent).ReadableOn(BackgroundColor, 4.5);
    public Rgb TerminalColor => Parse(Terminal);
    public Rgb TextColor => Parse(Text).ReadableOn(TerminalColor, 4.5);
    public Rgb CursorColor => Parse(Accent).ReadableOn(TerminalColor, 3);
    public Rgb SelectionColor => TerminalColor.Mix(CursorColor, 0.35) is var c && TextColor.Contrast(c) >= 3 ? c : TerminalColor.Mix(CursorColor, 0.18);
}
