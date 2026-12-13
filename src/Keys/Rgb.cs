using System.Globalization;

namespace GrabSHell.Core;

/// <summary>A colour with the calculations that the designs need.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb White { get; } = new(255, 255, 255);
    public static Rgb Black { get; }

    /// <summary>"#1A2B3C", also without "#".</summary>
    public static bool TryParse(string? text, out Rgb color)
    {
        var hex = (text ?? "").Trim().TrimStart('#');
        bool ok = hex.Length == 6 & int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v);
        color = ok ? new((byte)(v >> 16), (byte)(v >> 8), (byte)v) : default;
        return ok;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Relative luminance as defined by WCAG, 0 to 1.</summary>
    public double Luminance
    {
        get
        {
            static double Linear(byte v) => v / 255.0 is var c && c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
        }
    }

    /// <summary>From 1 (the same) to 21 (black and white).</summary>
    public double Contrast(Rgb other)
    {
        double a = Luminance, b = other.Luminance;
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public Rgb Mix(Rgb other, double amount)
    {
        byte Part(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return new(Part(R, other.R), Part(G, other.G), Part(B, other.B));
    }

    /// <summary>Black or white, whichever is easier to read on this colour.</summary>
    public Rgb TextOn => Contrast(White) >= Contrast(Black) ? White : Black;

    /// <summary>This colour, or the closest lighter or darker one with enough contrast.</summary>
    public Rgb ReadableOn(Rgb background, double contrast)
    {
        var target = background.TextOn;
        for (int i = 0; i < 20; i++)
            if (Mix(target, i / 20.0) is var color && color.Contrast(background) >= contrast) return color;
        return target;
    }

    /// <returns>Hue 0 to 360, saturation and value 0 to 1.</returns>
    public (double H, double S, double V) ToHsv()
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        double h = d == 0 ? 0 : max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
        return ((h * 60 + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    public static Rgb FromHsv(double h, double s, double v)
    {
        byte Part(int n)
        {
            double k = (n + h / 60) % 6;
            return (byte)Math.Round(255 * (v - v * s * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
        }
        return new(Part(5), Part(3), Part(1));
    }
}
