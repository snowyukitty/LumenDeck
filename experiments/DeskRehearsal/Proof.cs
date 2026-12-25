using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LumenDeck.Material;

namespace LumenDeck.Rehearsal;

/// <summary>
/// Can WPF draw the grainy light while the cord is dragged? Runs on a private
/// desktop, over real display bounds: WPF draws only the part of a window that
/// meets a display, so an off-screen window measures nothing. Windows never
/// presents GPU frames there, so --prove measures software rendering, and
/// --prove-gpu puts the same bare drawing behind every window for a few seconds.
/// </summary>
internal static partial class Program
{
    private static RoomScene ProofScene(int count, double late)
    {
        DisplayBounds[] desk = [new(0, 0, 2560, 1440), new(2560, -330, 1200, 1920), new(-1920, 390, 1920, 1200), new(0, -1080, 1920, 1080), new(3760, 0, 1920, 1080), new(-1920, -690, 1920, 1080)];
        double nits = late <= 0.5 ? 160 * Math.Pow(100 / 160.0, late * 2) : 100 * Math.Pow(0.6, late * 2 - 1), kelvin = late <= 0.5 ? 6500 - 3000 * late : 5000 - 2000 * (late - 0.5);
        return new([.. desk.Take(count).Select((b, i) => new RoomScreen("s" + i, b, nits, (int)kelvin, false, false, false))], late, false, false, null, "s0", null, 0, true, "light");
    }

    private static int Prove(string shots, bool visible = false)
    {
        double Median(List<double> v) { v.Sort(); return v.Count == 0 ? 0 : v[v.Count / 2]; }
        double High(List<double> v, double at) { v.Sort(); return v.Count == 0 ? 0 : v[(int)Math.Min(v.Count - 1, v.Count * at)]; }
        Console.WriteLine($"render tier {RenderCapability.Tier >> 16}, {Environment.ProcessorCount} logical processors");
        Console.WriteLine("pixels        scale screens mode      fps   median ms  p95 ms  p99 ms  worst  paint ms  cpu%/core  tiles");
        foreach (bool software in new[] { !visible })
            foreach (var (pw, ph, scale, count) in new[] { (1080, 728, 1.0, 3), (2160, 1456, 2.0, 3), (3840, 2080, 2.0, 3), (3840, 2080, 1.0, 6) })
            {
                RoomView.Weak = software;
                var room = new RoomView { PixelScale = scale };
                var stage = new System.Windows.Controls.Grid { LayoutTransform = new ScaleTransform(scale, scale) };
                stage.Children.Add(room); stage.Children.Add(room.Front);
                var window = new Window { Content = stage, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, Width = 400, Height = 300 };
                window.SourceInitialized += (_, _) => { if (software) ((HwndSource)PresentationSource.FromVisual(window)).CompositionTarget.RenderMode = RenderMode.SoftwareOnly; };
                window.Show();
                // Behind everything, never activated: the compositor still presents every frame of it.
                SetWindowPos(new WindowInteropHelper(window).Handle, 1, 0, 0, 0, 0, 0x13);
                double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
                window.Width = pw / dpi; window.Height = ph / dpi; stage.LayoutTransform = new ScaleTransform(scale / dpi, scale / dpi);
                room.Show(ProofScene(count, 0)); Pump(700);
                var gaps = new List<double>(); var paints = new List<double>(); TimeSpan last = default; var clock = Stopwatch.StartNew(); int tiles = Grain.TilesMade;
                var process = Process.GetCurrentProcess(); var cpu = process.TotalProcessorTime;
                EventHandler drag = (_, e) =>
                {
                    var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return;
                    if (last != default) gaps.Add((now - last).TotalMilliseconds); last = now;
                    double t = clock.Elapsed.TotalSeconds, late = 0.5 - 0.5 * Math.Cos(t * 2.1);
                    long at = Stopwatch.GetTimestamp();
                    room.Show(ProofScene(count, late)); room.Hold(room.Layout.CordAt(late), 20 * Math.Sin(t * 3));
                    paints.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
                };
                CompositionTarget.Rendering += drag; Pump(3000); CompositionTarget.Rendering -= drag;
                double used = (process.TotalProcessorTime - cpu).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100;
                Console.WriteLine($"{pw}x{ph,-7} {scale,4:0.0} {count,5}   {(software ? "software" : "gpu     ")} {gaps.Count / gaps.Sum() * 1000,6:0.0} {Median(gaps),9:0.0} {High(gaps, .95),8:0.0} {High(gaps, .99),7:0.0} {gaps.Max(),6:0.0} {Median(paints),8:0.00} {used,9:0}   {Grain.TilesMade - tiles,5}");
                if (shots != null) SaveWindow(window, Path.Combine(shots, $"proof-{pw}-{count}-{(software ? "software" : "gpu")}.png"));
                room.Hold(null); Pump(3500);
                bool running = room.Running; int frames = room.Frames; process.Refresh(); cpu = process.TotalProcessorTime; clock.Restart(); Pump(4000); process.Refresh();
                if (!software && count == 3) Console.WriteLine($"    at rest: loop {(running ? "RUNNING" : "stopped")}, {room.Frames - frames} frames in 4 s, {(process.TotalProcessorTime - cpu).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100:0.00}% of one core");
                window.Close();
            }
        return 0;
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    /// <summary>What the compositor actually holds for this window, not a re-render of its visuals.</summary>
    internal static void SaveWindow(Window window, string path)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        using var bitmap = new System.Drawing.Bitmap((int)Math.Ceiling(window.ActualWidth * scale), (int)Math.Ceiling(window.ActualHeight * scale));
        using (var g = System.Drawing.Graphics.FromImage(bitmap)) { var dc = g.GetHdc(); PrintWindow(handle, dc, 2); g.ReleaseHdc(dc); }
        bitmap.Save(path);
    }

    internal static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }
}
