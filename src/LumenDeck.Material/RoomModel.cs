using System.Runtime.CompilerServices;
using System.Windows;

[assembly: InternalsVisibleTo("LumenDeck")]
[assembly: InternalsVisibleTo("LumenDeck.AppTests")]
[assembly: InternalsVisibleTo("LumenDeck.DeskRehearsal")]

namespace LumenDeck.Material;

/// <summary>What the picture may know about one screen. Null light means nobody can say.</summary>
internal sealed record RoomScreen(string Key, DisplayBounds Bounds, double? Nits, int Kelvin, bool Dark, bool Waiting, bool Silent);

/// <summary>Everything the picture shows, and nothing else. The window builds it from a snapshot.</summary>
internal sealed record RoomScene(IReadOnlyList<RoomScreen> Screens, double Late, bool Busy, bool Saver, string? KeepKey, string? Selected,
    string? GlareKey, double GlareRatio, bool Moths, string Follow)
{
    internal static readonly RoomScene Empty = new([], 0, true, false, null, null, null, 0, true, "light");
    internal double Room => Follow == "day" ? RoomPalette.Day
        : Follow == "night" || Saver || Screens.Count == 0 && !Busy ? RoomPalette.Night
        : Late <= 0.5 ? Late * 4 : Late < 0.74 ? RoomPalette.Evening : RoomPalette.Night;
}

/// <summary>Where everything stands for one client size, in device-independent units.</summary>
internal sealed record RoomLayout(double Width, double Height)
{
    internal const double DeskDepth = 34;
    /// <summary>Text size of the person's Windows, 1 to 2.25. Below: what the words need, measured by the window.</summary>
    internal double Text { get; init; } = 1;
    /// <summary>Height of the desk front, bottom of the title row, and width kept for the tags beside the cord. 0 means the drawn default.</summary>
    internal double Front { get; init; } = 208;
    internal double Head { get; init; } = 56;
    internal double Side { get; init; }
    /// <summary>With larger words the moths' sentence gets wall of its own above the screens, instead of lying on them.</summary>
    internal double Told { get; init; }
    private double Grow => 1 + (Text - 1) * 0.8;
    internal bool Compact => Width < 900 * Grow || Height < 660 * Grow;
    /// <summary>Text so large for this width that things stand under each other instead of side by side.</summary>
    internal bool Stacked => Compact && Width < 560 * Text;
    private double Tag => 36 * Text;
    /// <summary>The least wall the cord, its four tags and the cat can hang on without touching.</summary>
    private double Wall => Text <= 1 ? 240 : Math.Max(Compact ? 0 : 340, Math.Max(78 + 3 * (Tag + 9) + Tag / 2 + (Width < 800 ? 84 : 128), Head + Told + 190));
    /// <summary>A window lower than this scrolls. At the ordinary text size none can be.</summary>
    internal double Least => Wall + DeskDepth + Front;
    internal double DeskY => Math.Max(Wall, Height - Front - DeskDepth);
    /// <summary>1 at the size the picture was drawn for.</summary>
    internal double Unit => Ink.Clamp(Math.Min(Width / 1080, DeskY / 486), 0.6, 1.9);
    internal double CordX => Width - Math.Max(Side, Compact ? 146 : 164);
    internal double CordDay => Compact ? 78 : Math.Max(80, DeskY * 0.165);
    internal double CordNight => CordDay + Math.Max(Text <= 1 ? 0 : 2 * (Tag + 9), Compact ? Math.Min(92, DeskY * 0.29) : DeskY * 0.378);
    internal double CordSaver => CordNight + Math.Max(Text <= 1 ? 0 : Tag + 9, Compact ? 50 : Math.Max(66, DeskY * 0.152));
    internal double CordAt(double late) => CordDay + (CordNight - CordDay) * late;
    /// <summary>Past here, letting go starts Night saver.</summary>
    internal double CordArmed => CordNight + (CordSaver - CordNight) * 0.52;
    internal Point Cat => new(Width - (Compact ? 82 : 112 * Math.Min(Unit, 1.25)), DeskY + 20);
    internal double CatScale => 0.84 * Ink.Clamp(Unit, 0.7, 1.5);

    internal Dictionary<string, Rect> Place(IReadOnlyList<RoomScreen> screens)
    {
        var placed = new Dictionary<string, Rect>();
        if (screens.Count == 0) return placed;
        // A uniform scale of the Windows arrangement: negative origins, portrait and stacked desks included.
        double left = screens.Min(s => (double)s.Bounds.Left), top = screens.Min(s => (double)s.Bounds.Top);
        double wide = Math.Max(1, screens.Max(s => (double)s.Bounds.Left + s.Bounds.Width) - left);
        double high = Math.Max(1, screens.Max(s => (double)s.Bounds.Top + s.Bounds.Height) - top);
        double margin = Compact ? 30 : 50, boxTop = Head + Told + (Compact ? 24 : 40), boxBottom = DeskY - (Compact ? 26 : 42);
        var box = new Rect(margin, boxTop, Math.Max(60, CordX - (Compact ? 44 : 60) - margin), Math.Max(60, boxBottom - boxTop));
        double scale = Math.Min(Math.Min(box.Width / wide, box.Height / high), 0.17 * Unit), gap = Math.Min(5, 0.02 * box.Height);
        double x = box.X + (box.Width - wide * scale) / 2, y = box.Y + (box.Height - high * scale) * 0.62;
        foreach (var s in screens)
            placed[s.Key] = new Rect(x + (s.Bounds.Left - left) * scale + gap, y + (s.Bounds.Top - top) * scale + gap,
                Math.Max(18, s.Bounds.Width * scale - gap * 2), Math.Max(14, s.Bounds.Height * scale - gap * 2));
        return placed;
    }
}
