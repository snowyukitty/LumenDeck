using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumenDeck.Material;

namespace LumenDeck.Rehearsal;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool hidden = false;
        if (args.Length > 0 && (args[0] == "--desktop-worker" || args[0] is "--prove" or "--shots" or "--cables" or "--desk-check" or "--upgrade" or "--tray"))
        {
            if (!IsolatedDesktopRunner.EnterWorker(ref args))
            {
                var run = IsolatedDesktopRunner.Run(args, TimeSpan.FromMinutes(3));
                Console.Write(run.Output);
                return run.TimedOut ? 1 : run.ExitCode;
            }
            hidden = true;
        }
        if (args.Length > 0 && args[0] == "--prove-gpu") return Prove(args.Length > 1 ? args[1] : null, visible: true);
        if (args.Length > 0 && args[0] == "--desk" || hidden && args.Length > 0 && args[0] == "--desk-check") return Live(args);
        if (hidden && args.Length > 1 && args[0] == "--shots") return Shoot(Path.GetFullPath(args[1]), args[2..]);
        if (args.Length > 0 && args[0] == "--measure") return Measure(args);
        if (hidden && args is ["--cables"]) return Cables();
        if (hidden && args is ["--upgrade", var old, ..]) return Upgrade(Path.GetFullPath(old), args.Length > 2 ? Path.GetFullPath(args[2]) : null);
        if (hidden && args is ["--tray", var menus]) return Tray(Path.GetFullPath(menus));
        if (args is ["--cat", var path]) { CatSheet(Path.GetFullPath(path)); return 0; }
        if (hidden && args.Length > 0 && args[0] == "--prove") return Prove(args.Length > 1 ? args[1] : null);
        return 2;
    }

    /// <summary>The cat's four poses on the rooms it lives in, large and at the size people see.</summary>
    private static void CatSheet(string path)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var poses = Enum.GetValues<CatPose>();
            for (int i = 0; i < poses.Length; i++)
            {
                var room = RoomPalette.Rooms[i == 3 ? 4 : i == 2 ? 2 : 0];
                double x = i % 2 * 700, y = i / 2 * 480;
                dc.DrawRectangle(Ink.Brush(room.Wall), null, new(x, y, 700, 400));
                dc.DrawRectangle(Ink.Brush(room.DeskTop), null, new(x, y + 400, 700, 80));
                void Put(double px, double scale)
                {
                    dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x + px, y + 430));
                    Cat.Draw(dc, poses[i], poses[i] == CatPose.Bored ? 0.4 : -0.5, -0.5, i == 3 ? 0 : i == 0 ? 0.35 : 0.8);
                    dc.Pop();
                }
                Put(270, 2.7); Put(600, 0.84);
            }
        }
        Save(visual, 1400, 960, 96, path);
    }

    internal static void Save(Visual visual, double width, double height, double dpi, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * dpi / 96), (int)Math.Ceiling(height * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }
}
