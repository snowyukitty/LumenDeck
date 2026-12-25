using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>
/// One printed room. Neutral and Warm hold the seven rings of light, outermost
/// first; Exposure is how strongly the same light reads against this wall.
/// </summary>
internal sealed record RoomPalette(Color Wall, Color[] Neutral, Color[] Warm, Color Desk, Color DeskTop, Color DeskInk,
    Color Text, Color Bezel, Color Pole, Color Paper, Color PaperInk, double Exposure, double Dark)
{
    private static RoomPalette Room(string wall, string neutral, string warm, string desk, string top, string deskInk,
        string text, string bezel, string pole, string paper, string paperInk, double exposure, double dark)
    {
        static Color[] Ramp(string values) => [.. values.Split(' ').Select(v => Ink.Hex("#" + v))];
        return new(Ink.Hex(wall), Ramp(neutral), Ramp(warm), Ink.Hex(desk), Ink.Hex(top), Ink.Hex(deskInk),
            Ink.Hex(text), Ink.Hex(bezel), Ink.Hex(pole), Ink.Hex(paper), Ink.Hex(paperInk), exposure, dark);
    }

    /// <summary>
    /// Day, gold, evening, plum, night. Gold and plum are only passed through:
    /// they keep the mint-to-coral and coral-to-blue blends out of the mud.
    /// </summary>
    internal static readonly RoomPalette[] Rooms =
    [
        Room("#62C3AE", "79CEB6 93DABF AFE5C9 CBEFD4 E2F7E0 F3FCEB FCFFF4", "84CDA4 ACD79A D3DF93 F1DF8C FFDB8B FFE09B FFE8B0",
            "#FF8463", "#FFA382", "#2B1238", "#0F2F3A", "#2B1238", "#2C7F78", "#FFF3DF", "#2B1238", 1.06, 0),
        Room("#F4B94F", "F7C466 F9CF7F FBDA99 FDE5B4 FEEECD FFF6E2 FFFBF0", "F8C05A FBCB68 FDD67A FFE08E FFE8A4 FFEEB9 FFF3CC",
            "#A62E5E", "#C54A72", "#FFF6E4", "#3A1636", "#2B1238", "#B0752A", "#FFF3DF", "#2B1238", 1.36, 0),
        Room("#F0745C", "F38670 F69A86 F9B09E FBC6B7 FDDACF FFEBE3 FFF6F1", "F58A5C F9A05F FCB666 FFCA74 FFDA8A FFE6A5 FFEFC0",
            "#6B1F5C", "#8B2F6B", "#FFF1DC", "#33102F", "#2B1238", "#A83E45", "#FFF1DC", "#33102F", 1.76, 0),
        Room("#8E3472", "A2467F B65E8E C97BA0 DA9CB5 E9BFCC F5DDE2 FCEFF0", "AD4275 CB5676 E37076 F39078 FEB382 FFCE97 FFE2B4",
            "#3A1C5C", "#532A72", "#FFF1DC", "#FFF1DC", "#1E0F33", "#5B2560", "#FFEBD0", "#2B1238", 2.3, 1),
        Room("#1B3F7D", "25508F 3464A2 4C7DB6 6E9AC9 98B9DA C2D6E8 E4EDF3", "334B94 5A56A0 8E61A3 C46E98 EC8684 FDAA7A FFCB8C",
            "#142A5C", "#1F3A74", "#FFF1DC", "#FFF1DC", "#0D1838", "#13305F", "#FFE6C2", "#1B1F4A", 3.1, 1),
    ];
    internal const double Day = 0, Evening = 2, Night = 4;

    /// <summary>The room somewhere between two printed ones, 0 (day) to 4 (night).</summary>
    internal static RoomPalette At(double x)
    {
        x = Ink.Clamp(x, 0, 4);
        int i = Math.Min(3, (int)x);
        double t = x - i;
        RoomPalette a = Rooms[i], b = Rooms[i + 1], near = t < 0.5 ? a : b;
        if (t < 0.002) return a;
        if (t > 0.998) return b;
        Color[] Ramp(Color[] p, Color[] q) => [.. p.Select((c, k) => Ink.Mix(c, q[k], t, true))];
        // The desk front carries the controls, so it changes over in a few
        // pixels of cord and never rests at a middling tone. Text never fades
        // through its own background: it changes over at once.
        double desk = Ink.Clamp((t - 0.47) / 0.06);
        return new(Ink.Mix(a.Wall, b.Wall, t, true), Ramp(a.Neutral, b.Neutral), Ramp(a.Warm, b.Warm),
            Ink.Mix(a.Desk, b.Desk, desk), Ink.Mix(a.DeskTop, b.DeskTop, desk), near.DeskInk, near.Text,
            Ink.Mix(a.Bezel, b.Bezel, t, true), Ink.Mix(a.Pole, b.Pole, t, true), near.Paper, near.PaperInk,
            a.Exposure + (b.Exposure - a.Exposure) * t, a.Dark + (b.Dark - a.Dark) * t);
    }

    /// <summary>Estimated light at which each ring appears. The same steps for every screen.</summary>
    internal static readonly double[] Steps = [0.08, 0.2, 0.32, 0.44, 0.56, 0.68, 0.8];
    internal double Strength(double nits) => Ink.Clamp(Math.Pow(Ink.Clamp((nits - 14) / 286), 0.92) * Exposure);
    internal static double Warmth(double kelvin) => Ink.Clamp((6500 - kelvin) / 2300);

    internal Color Ring(int k, double warmth) => Ink.Mix(Neutral[k], Warm[k], warmth);
    /// <summary>What the glass itself shows at this light.</summary>
    internal Color Glass(double strength, double warmth)
    {
        if (strength < 0.02) return Ink.Mix(Bezel, Wall, 0.16);
        double i = Ink.Clamp(1.5 + 1.4 * Dark + strength * (5.1 - 1.2 * Dark), 0, 6);
        int a = (int)i, b = Math.Min(6, a + 1);
        return Ink.Mix(Ink.Mix(Neutral[a], Neutral[b], i - a), Ink.Mix(Warm[a], Warm[b], i - a), warmth);
    }
}
