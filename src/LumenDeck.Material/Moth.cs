using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>A small cloth moth, about 90 wide before scaling. It knows nothing about displays.</summary>
internal static class Moth
{
    private sealed record Cloth(Color Upper, Color Lower, Color Spot, Color Body, Color Collar);
    private static Cloth Of(string upper, string lower, string spot, string body, string collar) =>
        new(Ink.Hex(upper), Ink.Hex(lower), Ink.Hex(spot), Ink.Hex(body), Ink.Hex(collar));
    private static readonly Cloth[] Cloths =
    [
        Of("#E8472F", "#FFB03B", "#FFF3D6", "#3A1636", "#FFE9C9"),
        Of("#FFC23D", "#F47A4A", "#7A1F4C", "#4A1B3C", "#FFF5DF"),
        Of("#7C2C8A", "#F07A9B", "#FFD66B", "#2B1238", "#FFE3E0"),
        Of("#FFF1D2", "#F39AAE", "#D9412F", "#4A1B3C", "#FFFFFF"),
        Of("#2F6FB5", "#A6D8E6", "#FFF3D6", "#1B1F4A", "#F4FBFF"),
        Of("#F0668A", "#FFD9A0", "#5A1A55", "#4A1B3C", "#FFF1E0"),
        Of("#1F8F7E", "#FFD05A", "#FFF3D6", "#123A45", "#FBF6DC"),
    ];
    private const string Upper = "M3,-7 C12,-24 32,-32 43,-27 C50,-23 45,-8 34,1 C24,7 11,5 3,2 Z";
    private const string Lower = "M3,-1 C14,-1 29,3 31,13 C32,24 21,30 13,25 C7,20 3,12 3,5 Z";
    private const string Collar = "M10.8,-4 Q10,-1 8.2,-.8 Q8,2.4 5,2.9 Q3,5.6 0,4.7 Q-3,5.6 -5,2.9 Q-8,2.4 -8.2,-.8 Q-10,-1 -10.8,-4 Q-10,-7 -8.2,-7.2 Q-8,-10.4 -5,-10.9 Q-3,-13.6 0,-12.7 Q3,-13.6 5,-10.9 Q8,-10.4 8.2,-7.2 Q10,-7 10.8,-4 Z";
    private static readonly string Feathers = BuildFeathers();
    internal const int Kinds = 7;

    private static string BuildFeathers()
    {
        var data = new System.Text.StringBuilder();
        foreach (int side in new[] { -1, 1 })
            for (int i = 1; i <= 5; i++)
            {
                double t = i / 5.4, u = 1 - t, x = side * (u * u * 3.4 + 2 * u * t * 8 + t * t * 17), y = -(u * u * 19 + 2 * u * t * 31 + t * t * 34);
                double l = 5.6 * (1 - Math.Abs(t - 0.45));
                data.Append(FormattableString.Invariant($"M{x - side * l * 0.45:0.##},{y - l * 0.85:0.##} L{x:0.##},{y:0.##} L{x + side * l * 0.9:0.##},{y + l * 0.35:0.##} "));
            }
        return data.ToString();
    }

    /// <param name="open">1 spread, small when the wings meet mid-flap.</param><param name="fold">0 flying, 1 settled.</param>
    /// <param name="line">Antenna colour when the wall is dark.</param>
    internal static void Draw(DrawingContext context, int kind, double open, double fold, bool asleep, bool shades, Color? line)
    {
        var s = new Sketch(context);
        var k = Cloths[kind % Kinds];
        foreach (int side in new[] { -1, 1 })
        {
            s.Place(0, 0, 0, side * (0.22 + 0.78 * open));
            // Settled moths draw the upper wings back over the lower pair, like a little cape.
            s.Place(0, 0, fold * 16); s.Fill(Lower, k.Lower); s.Clip(Lower);
            for (int i = 0; i < 5; i++) s.Oval(34 - i * 6.2, 13 + i * 4.8, 4.4, 4.4, k.Upper);
            s.Pop(2);
            s.Place(0, 0, fold * 35.5); s.Fill(Upper, k.Upper); s.Clip(Upper);
            s.Line("M47,-14 C38,-8 34,-1 26,8", k.Lower, 4); s.Pop();
            s.Oval(27, -14, 6.4, 6, k.Spot); s.Oval(27.6, -13.6, 3.1, 3.1, k.Body);
            s.Pop(2);
        }
        s.Line("M-3.4,-19 Q-8,-31 -17,-34 M3.4,-19 Q8,-31 17,-34", line ?? k.Body, 1.8);
        s.Line(Feathers, line ?? k.Body, 1.3);
        s.Oval(0, 8, 5.4, 14, k.Body);
        s.Line("M-4,9 Q0,11 4,9 M-4,13 Q0,15 4,13 M-4,17 Q0,19 4,17", k.Collar, 2);
        s.Fill(Collar, k.Collar); s.Oval(0, -14.5, 9.2, 7.8, k.Collar);
        if (shades)
        {
            var glass = Ink.Hex("#20122E");
            s.Fill("M-9.4,-18.6 L9.4,-18.6 L9.4,-16.7 L9,-16.7 L9,-14.6 Q9,-12.2 6.4,-12.2 L3.4,-12.2 Q.8,-12.2 .8,-14.6 L.8,-16.7 L-.8,-16.7 L-.8,-14.6 Q-.8,-12.2 -3.4,-12.2 L-6.4,-12.2 Q-9,-12.2 -9,-14.6 L-9,-16.7 L-9.4,-16.7 Z", glass);
            s.Line("M-6.9,-14.6 L-4.7,-16.6 M2.9,-14.6 L5.1,-16.6", Colors.White, 1.1);
        }
        else if (asleep) s.Line("M-6.8,-14.4 Q-4.6,-12 -2.4,-14.4 M2.4,-14.4 Q4.6,-12 6.8,-14.4", k.Body, 1.5);
        else
            foreach (int side in new[] { -1, 1 })
            {
                s.Oval(side * 4.7, -15, 2.9, 3.3, k.Body);
                s.Oval(side * 4.7 + 0.9, -16.2, 1.05, 1.05, Colors.White);
            }
    }
}
