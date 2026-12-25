using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumenDeck.Material;

/// <summary>
/// The printed edge: one tile of dots, coloured per ink. Tiles are small and
/// bounded in number, so a drag through many colours cannot grow without limit.
/// </summary>
internal static class Grain
{
    private const int Size = 128;
    private static readonly byte[] Dots = Speckle();
    private static readonly Dictionary<Color, ImageBrush> Tiles = [];
    internal static int TilesMade { get; private set; }

    private static byte[] Speckle()
    {
        // Anti-aliased dots from a fixed seed, wrapped at the edges so the tile never shows a seam.
        var alpha = new double[Size * Size];
        long seed = 7;
        double Next() => (seed = seed * 16807 % 2147483647) / 2147483647.0;
        for (int i = 0; i < 1500; i++)
        {
            double cx = Next() * Size, cy = Next() * Size, r = 0.35 + Next() * 1.05;
            for (int y = (int)Math.Floor(cy - r - 1); y <= cy + r + 1; y++)
                for (int x = (int)Math.Floor(cx - r - 1); x <= cx + r + 1; x++)
                {
                    double cover = Ink.Clamp(r + 0.5 - Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy)));
                    int at = (y + Size) % Size * Size + (x + Size) % Size;
                    alpha[at] = Math.Max(alpha[at], cover);
                }
        }
        return [.. alpha.Select(a => (byte)Math.Round(a * 255))];
    }

    /// <summary>
    /// A new tile is the dearest thing in a frame. While the light moves, dots
    /// share tiles in coarse colour steps; at rest they get their exact ink.
    /// </summary>
    internal static ImageBrush Brush(Color colour, bool moving = false)
    {
        if (moving)
        {
            static byte Step(byte v) => (byte)Math.Min(255, (v + 8) / 16 * 16);
            colour = Color.FromRgb(Step(colour.R), Step(colour.G), Step(colour.B));
        }
        if (Tiles.TryGetValue(colour, out var tile)) return tile;
        if (Tiles.Count >= 400) Tiles.Clear();
        TilesMade++;
        var pixels = new byte[Size * Size * 4];
        for (int i = 0; i < Dots.Length; i++)
        {
            int a = Dots[i];
            pixels[i * 4] = (byte)(colour.B * a / 255); pixels[i * 4 + 1] = (byte)(colour.G * a / 255);
            pixels[i * 4 + 2] = (byte)(colour.R * a / 255); pixels[i * 4 + 3] = (byte)a;
        }
        var bitmap = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * 4);
        bitmap.Freeze();
        tile = new ImageBrush(bitmap) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Size, Size), Stretch = Stretch.Fill };
        tile.Freeze();
        return Tiles[colour] = tile;
    }

    internal static Pen Pen(Color colour, double width)
    {
        var pen = new Pen(Brush(colour), width) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }
}
