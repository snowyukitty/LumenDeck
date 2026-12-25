using System.Reflection;
using LumenDeck;
using LumenDeck.Material;
using Display = LumenDeck.Monitor;

internal static partial class Program
{
    private sealed class QuietComfort(string name, ComfortSession session, ComfortProfile saved,
        Func<ComfortProfile, Task<bool>> remember, Func<ComfortProfile, Task<bool>> applied)
        : ComfortForm(name, session, saved, remember, applied)
    {
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams => NonActivating(base.CreateParams);
    }
    private sealed class WindowComfortHardware : IComfortHardware
    {
        public ComfortProfile Value = new() { Key = "comfort-panel", DisplayName = "Synthetic LG display",
            Brightness = 100, Contrast = 70, Kelvin = 6000, HardwareMode = "Cinema" };
        public int Writes;
        public readonly ManualResetEventSlim ModeEntered = new();
        public readonly ManualResetEventSlim ModeRelease = new();
        public ComfortReading Read() => new(Value, ["Cinema", "Custom", "Reader"],
            "Includes the LG picture mode. A mode can also change brightness, contrast and image processing.", true);
        public void SetMode(string mode)
        {
            if (mode == "Reader") { ModeEntered.Set(); ModeRelease.Wait(TimeSpan.FromSeconds(10)); }
            Interlocked.Increment(ref Writes);
            Value = Value with { HardwareMode = mode, Brightness = 38, Contrast = 70 };
        }
        public void SetLevels(ComfortProfile profile) { Interlocked.Increment(ref Writes); Value = profile; }
    }
    private static FlatButton ComfortButton(ComfortForm form, string text) => Controls(form).OfType<FlatButton>().Single(b => b.Text == text);
    private static void CheckComfortWindow(string directory, string renderDirectory)
    {
        var hardware = new WindowComfortHardware();
        int refuse = 0;
        using var fixture = new Fixture(directory, enumerate: _ => [new Display { StableKey = "comfort-panel",
            Description = "Synthetic LG display", SupportsBrightness = true, BrightnessMin = 0, BrightnessMax = 100,
            Brightness = (int)hardware.Value.Brightness.Value, SupportsContrast = true, ContrastMin = 0, ContrastMax = 100,
            Contrast = 70, Rect = new Native.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 } }],
            comfortHardware: (_, _) => hardware,
            writeSettings: write => Volatile.Read(ref refuse) != 0 ? SettingsSaveResult.Failed : write());
        SettleSettings(fixture);
        var card = Controls(fixture.Form).OfType<MonitorCard>().Single();
        fixture.Settings.SetNightDim(card.Monitor.StableKey, card.Monitor.DisplayName, true, 100, 100);
        typeof(MainForm).GetMethod("ShowComfortSettings", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Form, [card]);
        Assert(fixture.ComfortEditor == null && hardware.Writes == 0, "temporary dimming cannot be remembered or overwritten by comfort editor");
        fixture.Settings.SetNightDim(card.Monitor.StableKey, card.Monitor.DisplayName, false, null, null);
        int stage = 0;
        Exception failure = null;
        using var timer = new System.Windows.Forms.Timer { Interval = 20 };
        var deadline = DateTime.UtcNow.AddSeconds(20);
        timer.Tick += (_, _) =>
        {
            try
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Comfort window scenario timed out at " + stage);
                var editor = fixture.ComfortEditor;
                if (stage == 0 && editor?.Visible == true && !editor.IsBusy && ComfortButton(editor, "Remember as comfortable").Enabled)
                {
                    Assert(editor.Modal && !IsWindowEnabled(fixture.Form.Handle), "comfort editor owns a real modal session");
                    int scans = fixture.Scans;
                    typeof(MainForm).GetMethod("RebuildAsync", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Form, ["synthetic display change"]);
                    Assert(fixture.Scans == scans && !card.IsDisposed, "display rebuild is deferred while comfort session owns I/O");
                    ((IMaterialHost)fixture.Form).Execute(MaterialAction.AllNight, null, Private<int>(fixture.Form, "_generation"));
                    Assert(fixture.Transport.Writes == 0, "material desk commands cannot race the comfort session");
                    ComfortButton(editor, "Remember as comfortable").PerformClick(); stage = 1;
                }
                else if (stage == 1 && !editor.IsBusy && fixture.Settings.ComfortProfiles.Count == 1)
                {
                    Assert(fixture.Settings.ComfortProfiles[0].HardwareMode == "Cinema" && hardware.Writes == 0,
                        "remembering captures mode and levels without hardware writes");
                    if (renderDirectory != null)
                    {
                        Directory.CreateDirectory(renderDirectory);
                        using var bitmap = new Bitmap(editor.Width, editor.Height);
                        editor.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(Path.Combine(renderDirectory, "comfort-settings.png"));
                    }
                    Controls(editor).OfType<ComboBox>().Single().SelectedItem = "Reader";
                    ComfortButton(editor, "Apply mode").PerformClick(); stage = 2;
                }
                else if (stage == 2 && hardware.ModeEntered.IsSet)
                {
                    editor.Close();
                    Assert(editor.Visible && editor.IsBusy, "pending mode change prevents closing the recovery window");
                    fixture.Form.Close();
                    Assert(!fixture.Form.IsDisposed && !Private<bool>(fixture.Form, "_reallyClosing"), "owner exit waits for comfort I/O");
                    hardware.ModeRelease.Set(); stage = 3;
                }
                else if (stage == 3 && !editor.IsBusy && hardware.Value.HardwareMode == "Reader")
                {
                    Assert(fixture.Settings.Find("comfort-panel").CustomBrightnessPercent == 38 &&
                        fixture.Settings.ComfortProfiles[0].Brightness == 100,
                        "mode-dependent observed values update Custom without replacing remembered comfort");
                    ComfortButton(editor, "Restore remembered").PerformClick(); stage = 4;
                }
                else if (stage == 4 && !editor.IsBusy && hardware.Value.HardwareMode == "Cinema")
                {
                    Assert(hardware.Value.Brightness == 100 && fixture.Settings.Find("comfort-panel").CustomBrightnessPercent == 100,
                        "remembered mode and levels restore through actual window orchestration");
                    hardware.Value = hardware.Value with { Brightness = 80 };
                    Volatile.Write(ref refuse, 1);
                    ComfortButton(editor, "Remember as comfortable").PerformClick(); stage = 5;
                }
                else if (stage == 5 && !editor.IsBusy)
                {
                    Assert(fixture.Settings.ComfortProfiles[0].Brightness == 100 &&
                        Controls(editor).OfType<Label>().Any(l => l.Text.Contains("Save was not confirmed")),
                        "failed save keeps prior comfort reference and exposes failure");
                    Volatile.Write(ref refuse, 0);
                    ComfortButton(editor, "Close").PerformClick(); stage = 6;
                }
                else if (stage == 6 && !Private<bool>(fixture.Form, "_comfortSessionActive") && fixture.Scans >= 2)
                { timer.Stop(); stage = 7; }
            }
            catch (Exception ex)
            {
                failure = ex; hardware.ModeRelease.Set(); timer.Stop(); stage = 7;
                fixture.ComfortEditor?.Dispose();
            }
        };
        try
        {
            timer.Start();
            var link = Controls(fixture.Form).OfType<LinkLabel>().Single(l => l.Name == "comfort-settings");
            typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(link, [new LinkLabelLinkClickedEventArgs(link.Links[0])]);
            PumpUntil(() => stage == 7, "comfort window scenario", 25000);
            if (failure != null) throw new InvalidOperationException("Comfort window scenario failed", failure);
            Assert(!Private<bool>(fixture.Form, "_comfortSessionActive"), "closing releases exclusive adjustment ownership");
        }
        finally { hardware.ModeRelease.Set(); }
    }
}
