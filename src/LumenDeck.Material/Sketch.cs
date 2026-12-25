using System.Windows;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>Small drawing vocabulary for the residents: filled paths, round lines and ovals from cached geometry.</summary>
internal readonly struct Sketch(DrawingContext context)
{
    private static readonly Dictionary<string, Geometry> Paths = [];
    private static readonly Dictionary<(Color, double), Pen> Pens = [];
    internal static Geometry Path(string data)
    {
        if (Paths.TryGetValue(data, out var path)) return path;
        path = Geometry.Parse(data); path.Freeze();
        return Paths[data] = path;
    }
    internal static Pen Pen(Color colour, double width)
    {
        if (Pens.TryGetValue((colour, width), out var pen)) return pen;
        if (Pens.Count > 400) Pens.Clear();
        pen = new Pen(Ink.Brush(colour), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return Pens[(colour, width)] = pen;
    }

    internal DrawingContext Context => context;
    internal void Fill(string path, Color colour) => context.DrawGeometry(Ink.Brush(colour), null, Path(path));
    internal void Line(string path, Color colour, double width) => context.DrawGeometry(null, Pen(colour, width), Path(path));
    /// <summary>A patch of coat whose edge breaks up into hairs instead of ending in a line.</summary>
    internal void Coat(string path, Color colour, double edge = 9)
    {
        var shape = Path(path);
        context.DrawGeometry(Ink.Brush(colour), null, shape);
        context.DrawGeometry(null, Grain.Pen(colour, edge), shape);
        context.DrawGeometry(null, Grain.Pen(colour, edge * 1.9), shape);
    }
    internal void Oval(double x, double y, double rx, double ry, Color colour) =>
        context.DrawEllipse(Ink.Brush(colour), null, new Point(x, y), rx, ry);
    internal void Clip(string path) => context.PushClip(Path(path));
    internal void Fade(double opacity) => context.PushOpacity(opacity);
    internal void Pop(int times = 1) { while (times-- > 0) context.Pop(); }
    /// <summary>Move, turn (degrees), then scale. Ends with one Pop.</summary>
    internal void Place(double x, double y, double turn = 0, double scaleX = 1, double scaleY = 1)
    {
        var matrix = Matrix.Identity;
        matrix.Scale(scaleX, scaleY); matrix.Rotate(turn); matrix.Translate(x, y);
        var transform = new MatrixTransform(matrix); transform.Freeze();
        context.PushTransform(transform);
    }
}
