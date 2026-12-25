using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using LumenDeck.Material;

namespace LumenDeck.Rehearsal;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, ref Bounds l);
    [StructLayout(LayoutKind.Sequential)] private struct Bounds { public int L, T, R, B; }

    /// <summary>
    /// What the whole app costs, on the ordinary desktop but behind every other window and never active:
    /// frames while the cord is pulled, a change of scaling halfway through the pull, and the price of doing nothing.
    /// </summary>
    private static int Measure(string[] args)
    {
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        using var r = new Rehearsal("three", () => SampleNow, quiet: true);
        r.Open(1080, 728);
        var handle = new WindowInteropHelper(r.Window).Handle; SetWindowPos(handle, 1, 0, 0, 0, 0, 0x13);
        var process = Process.GetCurrentProcess();
        if (args.Length == 3 && args[1] == "--capture")
        {
            Directory.CreateDirectory(args[2]);
            foreach (var (name, moment) in new[] { ("live-day", 0), ("live-night", 1000) }) { r.Do(MaterialAction.Moment, moment); r.Settle(3500); SaveWindow(r.Window, Path.Combine(args[2], name + ".png")); }
            return 0;
        }
        double Cpu(int seconds) { process.Refresh(); var was = process.TotalProcessorTime; var clock = Stopwatch.StartNew(); Pump(seconds * 1000); process.Refresh(); return (process.TotalProcessorTime - was).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100; }
        void Memory(string when) { GC.Collect(); GC.WaitForPendingFinalizers(); process.Refresh(); Console.WriteLine($"memory {when,-22} private {process.PrivateMemorySize64 / 1048576.0,6:0} MB   working set {process.WorkingSet64 / 1048576.0,6:0} MB"); }
        var cord = Find<CordHandle>(r.Window); var room = r.Window.Room;
        void Drag(string name, bool change)
        {
            var gaps = new List<double>(); TimeSpan last = default; var clock = Stopwatch.StartNew(); process.Refresh(); var cpu = process.TotalProcessorTime; int sent = r.Wire.Written.Count; double x = room.Layout.CordX; bool changed = false;
            cord.Taken(new(x, room.Layout.CordAt(r.State.Moment))); double grab = room.Layout.CordAt(r.State.Moment);
            EventHandler tick = (_, e) =>
            {
                var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; if (last != default) gaps.Add((now - last).TotalMilliseconds); last = now;
                double t = clock.Elapsed.TotalSeconds; cord.Pulled(new(room.Layout.CordX + 12 * Math.Sin(t * 3), room.Layout.CordAt(0.5 - 0.5 * Math.Cos(t * 2.1))));
                if (change && !changed && t > 1.5) { changed = true; r.Window.Dispatcher.BeginInvoke(() => Rescale(handle, r.Window)); }
            };
            CompositionTarget.Rendering += tick; Pump(3000); CompositionTarget.Rendering -= tick; cord.LetGo(); process.Refresh();
            gaps.Sort(); double used = (process.TotalProcessorTime - cpu).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100;
            Console.WriteLine($"{name,-34} {gaps.Count / gaps.Sum() * 1000,5:0.0} fps   median {gaps[gaps.Count / 2],4:0.0} ms   p95 {gaps[(int)(gaps.Count * .95)],4:0.0} ms   worst {gaps[^1],5:0.0} ms   cpu {used,3:0}% of one core   {r.Wire.Written.Count - sent} brightness writes to 3 screens");
            r.Settle(400);
        }
        double Dpi() => VisualTreeHelper.GetDpi(r.Window).DpiScaleX;
        Console.WriteLine($"window at {Dpi():0.##}x scaling, render tier {RenderCapability.Tier >> 16}"); Memory("opened");
        Drag("whole app, 1080 x 728", false); Drag("scaling changes halfway", true); Console.WriteLine($"    window is now at {Dpi():0.##}x; cord at {r.State.Moment:0.00}, picture {room.Layout.Width:0} x {room.Layout.Height:0}");
        if (args.Contains("--big")) { r.Size(3840 / Dpi(), 2080 / Dpi()); SetWindowPos(handle, 1, 0, 0, 0, 0, 0x13); Drag("whole app, 3840 x 2080 pixels", false); }
        Pump(12000); int frames = room.Frames;
        Console.WriteLine($"idle and visible: {Cpu(15):0.00}% of one core, {room.Frames - frames} frames in 15 s"); Memory("after dragging");
        r.Window.Hide(); Pump(500); Console.WriteLine($"idle and hidden:  {Cpu(10):0.00}% of one core"); r.Window.Show();
        return 0;
    }
    /// <summary>Pull the cord for three seconds over cables with different manners. What arrives, when, and what the picture said meanwhile.</summary>
    private static int Cables()
    {
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2); bool good = true;
        foreach (string manner in new[] { "", "slow300", "slow1500", "silent", "cannot" })
        {
            const string odd = "fictitious-24";
            using var r = new Rehearsal("three", () => SampleNow, quiet: true, cannot: manner == "cannot" ? odd : null);
            r.Open(1080, 728); if (manner is not ("" or "cannot")) r.Wire.Manner[odd] = manner;
            var cord = Find<CordHandle>(r.Window); var layout = r.Window.Room.Layout; int moments = 0, from = r.Wire.Written.Count; var clock = Stopwatch.StartNew(); var seen = new HashSet<string>();
            double began = r.Wire.Clock.Elapsed.TotalMilliseconds;
            cord.Taken(new(layout.CordX, layout.CordAt(r.State.Moment)));
            while (clock.Elapsed.TotalSeconds < 3) { moments++; cord.Pulled(new(layout.CordX, layout.CordAt(0.5 - 0.5 * Math.Cos(clock.Elapsed.TotalSeconds * 1.9)))); Pump(8); foreach (var d in r.State.Displays.Where(d => d.Key == odd)) seen.Add(d.Answer.ToString()); }
            cord.LetGo(); double let = r.Wire.Clock.Elapsed.TotalMilliseconds; int queued = r.Wire.Written.Count - from;
            Rehearsal.Until(() => r.Worker.Idle, "quiet cables"); double quiet = r.Wire.Clock.Elapsed.TotalMilliseconds - let; r.Settle(700);
            Console.WriteLine($"{(manner == "" ? "all prompt" : "one " + manner),-13} {moments} moments in 3 s, {queued} brightness writes; last one {quiet:0} ms after letting go");
            foreach (var d in r.State.Displays)
            {
                double[] at = [.. r.Wire.Written.Skip(from).Where(w => w.Key == d.Key).Select(w => w.At)]; double gap = at.Zip(at.Skip(1), (a, b) => b - a).DefaultIfEmpty(0).Max();
                bool right = !d.BrightnessSupported ? at.Length == 0 : d.Answer == MaterialAnswer.Unanswered ? manner == "silent" && d.Key == odd : r.Wire.Values[d.Key] == d.Brightness && d.Answer is MaterialAnswer.Confirmed; good &= right;
                Console.WriteLine($"    {d.Name,-11} {at.Length,3} writes, longest pause {gap,5:0} ms   ends {(d.BrightnessSupported ? $"{d.Answer}, asked {d.AskedPercent}%, shows {d.ShownPercent}%" : "without brightness control, never asked")}   {(right ? "right" : "WRONG")}{(d.Key == odd ? "   during the pull: " + string.Join(", ", seen) : "")}");
            }
        }
        return good ? 0 : 1;
    }
    /// <summary>The message Windows sends when a window crosses to a display with other scaling.</summary>
    private static void Rescale(IntPtr handle, System.Windows.Window window)
    {
        double from = VisualTreeHelper.GetDpi(window).DpiScaleX; int to = from > 1.6 ? 96 : 192; double by = to / 96.0 / from;
        var bounds = new Bounds { L = 0, T = 0, R = (int)(window.ActualWidth * from * by), B = (int)(window.ActualHeight * from * by) };
        SendMessage(handle, 0x02E0, to | to << 16, ref bounds);
    }
    private static T Find<T>(System.Windows.DependencyObject root) where T : class
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        }
        return null;
    }
}
