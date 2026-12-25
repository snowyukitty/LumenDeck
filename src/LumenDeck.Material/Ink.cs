using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>Colour arithmetic for the desk picture, in OKLab so blends stay clean.</summary>
internal static class Ink
{
    internal static Color Hex(string value) => (Color)ColorConverter.ConvertFromString(value);
    internal static double Clamp(double value, double low = 0, double high = 1) => value < low ? low : value > high ? high : value;

    private static double Linear(byte value) => (value / 255.0) is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    private static byte Encode(double v) => (byte)Math.Round(255 * Clamp(v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055));

    private static (double L, double A, double B) Lab(Color c)
    {
        double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s);
    }

    /// <summary>Perceived lightness, 0 to 1. Decides which ink can sit on a colour.</summary>
    internal static double Lightness(Color c) => Lab(c).L;

    /// <summary>
    /// Vivid keeps the strength of the two colours, so halfway between mint and
    /// gold is a leaf rather than khaki.
    /// </summary>
    internal static Color Mix(Color a, Color b, double t, bool vivid = false)
    {
        if (t <= 0 || a == b) return a;
        if (t >= 1) return b;
        var p = Lab(a); var q = Lab(b);
        double L = p.L + (q.L - p.L) * t, A = p.A + (q.A - p.A) * t, B = p.B + (q.B - p.B) * t;
        if (vivid)
        {
            double chroma = Math.Max(1e-6, Math.Sqrt(A * A + B * B));
            double wanted = Math.Sqrt(p.A * p.A + p.B * p.B) * (1 - t) + Math.Sqrt(q.A * q.A + q.B * q.B) * t;
            double k = Math.Min(wanted / chroma, 2.2);
            A *= k; B *= k;
        }
        double l = L + 0.3963377774 * A + 0.2158037573 * B, m = L - 0.1055613458 * A - 0.0638541728 * B, s = L - 0.0894841775 * A - 1.291485548 * B;
        l *= l * l; m *= m * m; s *= s * s;
        return Color.FromRgb(Encode(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
            Encode(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
            Encode(-0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s));
    }

    /// <summary>WCAG contrast ratio of two opaque colours.</summary>
    internal static double Contrast(Color a, Color b)
    {
        static double Y(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        double x = Y(a), y = Y(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static readonly Dictionary<Color, SolidColorBrush> Solid = [];
    /// <summary>Frozen brushes, reused. A long drag passes through many colours, so the store is bounded.</summary>
    internal static SolidColorBrush Brush(Color colour)
    {
        if (Solid.TryGetValue(colour, out var brush)) return brush;
        if (Solid.Count > 1500) Solid.Clear();
        brush = new SolidColorBrush(colour); brush.Freeze();
        return Solid[colour] = brush;
    }
    internal static SolidColorBrush Brush(string value) => Brush(Hex(value));
}
