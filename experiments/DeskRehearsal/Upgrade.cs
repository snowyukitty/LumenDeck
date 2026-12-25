using System.Drawing.Imaging;
using System.Text.Json;
using LumenDeck.Material;
using Forms = System.Windows.Forms;

namespace LumenDeck.Rehearsal;

internal static partial class Program
{
    /// <summary>
    /// A settings file of an earlier version, copied, opened by the real window on the synthetic desk, used and closed.
    /// Everything the old file said must still be there, apart from the one light that was moved.
    /// </summary>
    private static int Upgrade(string file, string picture)
    {
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2); Forms.Application.EnableVisualStyles();
        using var old = JsonDocument.Parse(File.ReadAllText(file)); string after = null; var lost = new List<string>();
        using (var r = new Rehearsal("three", () => SampleNow, quiet: true, from: file))
        {
            r.Open(1080, 728); r.Settle(700);
            Console.WriteLine($"Opened: written {r.Wire.Written.Count}, language {r.State.Language}, " + string.Join(", ", r.State.Displays.Select(d => $"{d.Name} {d.ShownPercent}% {d.Kelvin} K")));
            if (r.Wire.Written.Count > 0 && !r.Settings.Schedule.Enabled) lost.Add("opening moved a light");
            if (picture != null) r.Window.RenderReference(picture, 1);
            r.Do(MaterialAction.Brightness, 33, "fictitious-laptop"); r.Settle(2500);
            r.Do(MaterialAction.Exit); Pump(300); after = File.ReadAllText(r.Settings.PathOnDisk);
        }
        void Kept(JsonElement was, JsonElement now, string at)
        {
            if (was.ValueKind == JsonValueKind.Object) { foreach (var p in was.EnumerateObject()) if (now.ValueKind == JsonValueKind.Object && now.TryGetProperty(p.Name, out var next)) Kept(p.Value, next, at + "." + p.Name); else lost.Add(at + "." + p.Name + " is gone"); }
            else if (was.ValueKind == JsonValueKind.Array)
                for (int i = 0; i < was.GetArrayLength(); i++)
                {
                    // Screens are found by their key; the order of the list means nothing.
                    var item = was[i]; string key = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("Key", out var k) ? k.GetString() : null;
                    var match = key == null ? (i < now.GetArrayLength() ? now[i] : default) : now.EnumerateArray().FirstOrDefault(n => n.GetProperty("Key").GetString() == key);
                    if (match.ValueKind == JsonValueKind.Undefined) lost.Add($"{at}[{key ?? i.ToString()}] is gone"); else Kept(item, match, $"{at}[{key ?? i.ToString()}]");
                }
            else if (was.ValueKind != JsonValueKind.Null && !JsonElement.DeepEquals(was, now)) lost.Add($"{at}: {was} became {now}");
        }
        using var document = JsonDocument.Parse(after); Kept(old.RootElement, document.RootElement, "$");
        foreach (string what in lost) Console.WriteLine("CHANGED: " + what);
        Console.WriteLine(lost.Count == 0 ? "PASS: everything in the old file is still there" : "FAIL"); return lost.Count == 0 ? 0 : 1;
    }

    /// <summary>The menu of the tray icon, as it opens in each language.</summary>
    private static int Tray(string folder)
    {
        Directory.CreateDirectory(folder); Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2); Forms.Application.EnableVisualStyles();
        foreach (string language in new[] { "en", "ja", "zh-Hant" })
        {
            using var r = new Rehearsal("three", () => SampleNow, quiet: false, s => s.DeskLanguage = language);
            r.Form.Show(); Rehearsal.Until(() => r.State.Displays.Count == 3 && !r.State.Reading, "first scan"); Pump(300);
            var menu = r.Form.TrayMenu; menu.Show(40, 40); Pump(200);
            using (var bitmap = new System.Drawing.Bitmap(menu.Width, menu.Height)) { menu.DrawToBitmap(bitmap, new(0, 0, menu.Width, menu.Height)); bitmap.Save(Path.Combine(folder, "tray-" + language + ".png"), ImageFormat.Png); }
            Console.WriteLine($"{language}: {string.Join(" | ", menu.Items.OfType<Forms.ToolStripMenuItem>().Select(i => i.Text + (i.Enabled ? "" : " (off)")))}");
            menu.Items[^1].PerformClick(); Pump(400); Console.WriteLine(r.Form.IsDisposed ? "PASS: Exit in the menu closed the app" : "FAIL: still open after Exit");
        }
        return 0;
    }
}
