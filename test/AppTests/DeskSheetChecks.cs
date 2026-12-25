using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Input;
using LumenDeck;
using LumenDeck.Material;
using Display = LumenDeck.Monitor;
using WpfButton = System.Windows.Controls.Button;
using WpfText = System.Windows.Controls.TextBox;

internal static partial class Program
{
    private static System.Windows.FrameworkElement SheetOf(MaterialWindow window) { window.UpdateLayout(); return (System.Windows.FrameworkElement)window.FindName("Sheet"); }
    private static bool SheetOpen(MaterialWindow window) => SheetOf(window).Visibility == System.Windows.Visibility.Visible;
    private static WpfButton SheetButton(MaterialWindow window, string word) => Descend(SheetOf(window)).OfType<WpfButton>().First(b => AutomationProperties.GetName(b) == (Words.All.TryGetValue(word, out var said) ? said[0] : word));
    private static void Press(WpfButton button) { if (!button.IsEnabled) throw new InvalidOperationException("FAIL: " + AutomationProperties.GetName(button) + " cannot be pressed"); button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
    private static string Note(MaterialWindow window) => ((System.Windows.Controls.TextBlock)window.FindName("SheetNote")) is { IsVisible: true } note ? note.Text : "";
    private static string SheetText(MaterialWindow window) => string.Join("\n", Descend(SheetOf(window)).OfType<System.Windows.Controls.TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));
    private static LevelRow[] SheetLevels(MaterialWindow window) => [.. Descend(SheetOf(window)).OfType<LevelRow>()];
    private static WpfText SheetField(MaterialWindow window, string name) => Descend(SheetOf(window)).OfType<WpfText>().Single(t => AutomationProperties.GetName(t) == name);
    private static void Until(Func<bool> done, string what) { PumpUntil(done, what); Application.DoEvents(); }

    /// <summary>A monitor to compare on, that can be told to misbehave.</summary>
    private sealed class DeskComfort(string key) : IComfortHardware
    {
        internal ComfortProfile Value = new() { Key = key, DisplayName = "Studio 27", Brightness = 40, Contrast = 50, Kelvin = 6500, HardwareMode = "Custom" };
        internal int Writes; internal bool Ignores, Sleeps; internal readonly ManualResetEventSlim Gate = new(true);
        public ComfortReading Read() { Gate.Wait(TimeSpan.FromSeconds(10)); return Sleeps ? throw new TimeoutException("no answer") : new(Value, ["Custom", "Reader"], "", true); }
        public void SetMode(string mode) { Writes++; if (!Ignores) Value = Value with { HardwareMode = mode, Brightness = 28 }; }
        public void SetLevels(ComfortProfile profile) { Writes++; Value = profile; }
    }

    private static void CheckDeskEditors(string directory, string renderDirectory)
    {
        CheckDeskWarnings();
        const string main = "desk-fixture-0", tall = "desk-fixture-1";
        CheckDeskLevels(directory); CheckDeskSchedule(directory); CheckDeskEstimate(directory);
        CheckDeskComfort(directory); CheckDeskOffers(directory, main); CheckDeskShortcut(directory, main, tall);
        CheckDeskShell(directory);
    }

    /// <summary>Every warning the controller can send has a sentence in all three languages that takes exactly its values.</summary>
    private static void CheckDeskWarnings()
    {
        // Release builds do not carry the source paths of this computer, so look upwards from the build folder.
        string source = "";
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null && source == ""; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "LumenDeck.slnx"))) source = Path.Combine(folder.FullName, "src", "LumenDeck");
        if (!Directory.Exists(source)) { Console.WriteLine("SKIP: the sources are not beside this build, so warning codes were not compared."); return; }
        var codes = new HashSet<string>();
        foreach (string file in Directory.GetFiles(source, "MainForm*.cs"))
            foreach (Match match in Regex.Matches(File.ReadAllText(file), "Warn\\(\"([a-z.]*)\"")) if (match.Groups[1].Value.Length > 0) codes.Add(match.Groups[1].Value);
        Assert(codes.Count >= 15 && codes.All(Words.All.ContainsKey), "every warning of the controller has words: " + string.Join(", ", codes.Where(c => !Words.All.ContainsKey(c))));
    }

    private static void CheckDeskLevels(string directory)
    {
        var cable = new MoodyTransport(); int refuse = 0; using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(true);
        using var fixture = DeskFixture(directory, cable, write: write => { if (Volatile.Read(ref refuse) != 0) return SettingsSaveResult.Failed; entered.Set(); release.Wait(TimeSpan.FromSeconds(10)); return write(); });
        try
        {
            var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; Checkpoint(fixture); int writes = cable.Written.Count;
            window.OpenSheet("levels"); var levels = SheetLevels(window);
            Assert(levels.Length == 6 && !SheetButton(window, "save").IsEnabled, "the levels of the three modes stand in one sheet, and nothing needs saving yet");
            levels[2].Slider.Value = 120; Assert(SheetButton(window, "save").IsEnabled && fixture.Settings.PresetLevel("Evening").Nits == 100, "moving a level changes the draft, not the setting");
            levels[2].Open(); levels[2].Input.Text = "1001"; levels[2].Apply(); Assert(levels[2].Editing, "a level outside the range is not taken");
            BoxKey(window, levels[2].Input, Key.Escape); Assert(SheetOpen(window) && !levels[2].Editing, "Escape leaves the number first, not the sheet");
            levels[2].Open(); levels[2].Input.Text = "850"; levels[2].Apply(); Assert(levels[2].Slider.Maximum == 850, "a rare number can still be typed");
            Assert(SheetText(window).Contains(Words.All["levels.high"][0].Split("{0}")[1]), "a level no screen can reach is said before it is saved");
            window.CloseSheet(); Assert(SheetOpen(window) && Note(window) == Words.All["draft.open"][0], "a draft asks once before it is thrown away");
            host.Execute(MaterialAction.Refresh, "", host.Capture().Generation); int scans = fixture.Scans; Until(() => fixture.Scans > scans - 1 && !host.Capture().Reading, "rescan under a draft"); window.RefreshState();
            Assert(SheetOpen(window) && SheetLevels(window)[2].Slider.Value == 850, "a new scan does not take a draft away");
            window.OpenSheet("keys"); // The second time it is asked, the draft goes.
            Assert(SheetText(window).Contains(Words.All["key.cord"][0]), "asked twice, another sheet takes its place"); window.CloseSheet();
            window.OpenSheet("levels"); Assert(SheetLevels(window)[2].Slider.Value == 100, "a draft that was thrown away is gone"); 
            SettleSettings(fixture); Checkpoint(fixture);
            Volatile.Write(ref refuse, 1); SheetLevels(window)[2].Slider.Value = 120; Press(SheetButton(window, "save")); Until(() => Note(window) != Words.All["saving"][0], "refused save");
            Assert(SheetOpen(window) && Note(window) == Words.All["save.failed"][0] && fixture.Settings.PresetLevel("Evening").Nits == 100 && SheetLevels(window)[2].Slider.Value == 120, "a save that fails says so, keeps the draft and leaves the setting alone");
            Volatile.Write(ref refuse, 0); SettleSettings(fixture); entered.Reset(); release.Reset();
            Press(SheetButton(window, "save")); Assert(entered.Wait(TimeSpan.FromSeconds(5)), "the save is being written");
            window.CloseSheet(); window.CloseSheet(); Assert(SheetOpen(window) && Note(window) == Words.All["wait"][0], "a sheet does not leave in the middle of its save");
            Assert(!SheetButton(window, "save").IsEnabled && fixture.Settings.PresetLevel("Evening").Nits == 100 && Shown(window, "Message") != Words.All["levels.saved"][0], "nothing is called saved before the file has it");
            release.Set(); Until(() => !SheetOpen(window), "levels saved");
            Assert(AppSettings.Load(fixture.SettingsPath).PresetLevel("Evening").Nits == 120 && Shown(window, "Message") == Words.All["levels.saved"][0], "saved levels are in the file, and then the desk says so");
            Assert(cable.Written.Count == writes, "saving levels asks no screen for anything");
            // The light of this screen, now.
            host.Execute(MaterialAction.Brightness, host.Capture().SelectedKey, host.Capture().Generation, 20); PumpUntil(() => fixture.Worker.Idle, "a light to copy"); SettleSettings(fixture); window.RefreshState();
            var here = host.OpenLevels(); window.OpenSheet("levels"); string use = "Night, " + string.Format(Words.All["levels.here"][0], here.HereName);
            Press(SheetButton(window, use)); Assert(here.HereKnown && SheetLevels(window)[4].Slider.Value == here.HereNits, "a mode can take the light a screen has now");
            Press(SheetButton(window, "Night, " + Words.All["levels.back"][0])); Assert(!SheetButton(window, "save").IsEnabled, "and go back to the original");
            window.CloseSheet(); Assert(!SheetOpen(window), "an unchanged sheet closes at once");
            Assert(host.SaveLevels([new("Day", 5000, 6500), new("Evening", 100, 5000), new("Night", 60, 4000)]).Result == MaterialSave.Invalid, "the host checks levels itself");
        }
        finally { release.Set(); Volatile.Write(ref refuse, 0); }
    }

    private static void CheckDeskSchedule(string directory)
    {
        var cable = new MoodyTransport(); var now = new DateTime(2026, 10, 9, 19, 0, 0);
        using var fixture = DeskFixture(directory, cable, now: () => now); var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; Checkpoint(fixture); int writes = cable.Written.Count;
        ClickMaterial(window, "ClockButton"); Assert(SheetOpen(window) && fixture.ScheduleEditor == null, "the clock opens the day on paper, not a dialog of the old window");
        string Time(string mode) => string.Format(Words.All["schedule.time"][0], mode);
        Assert(Switches(window).Length == 5 && SheetText(window).Contains(Words.All["schedule.off"][0]), "following is a switch, and each mode has one");
        void Flip(int index) { Switches(window)[index].IsChecked = Switches(window)[index].IsChecked != true; Switches(window)[index].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        Flip(0); Assert(SheetText(window).Contains("straight away") && SheetText(window).Contains("Evening"), "the sheet says beforehand that saving asks for the mode of this hour");
        var evening = SheetField(window, Time("Evening")); evening.Text = "7:"; Assert(!SheetButton(window, "save").IsEnabled && SheetText(window).Contains(Words.All["schedule.write"][0]), "half a time cannot be saved");
        evening.Text = SheetField(window, Time("Day")).Text; Assert(!SheetButton(window, "save").IsEnabled && SheetText(window).Contains("start at the same time"), "two modes cannot start together");
        evening.Text = "1830"; Assert(SheetButton(window, "save").IsEnabled, "a time may be typed without its colon");
        BoxKey(window, evening, Key.Up); Assert(evening.Text == "18:45", "arrows move a time by a quarter of an hour"); BoxKey(window, evening, Key.Down);
        var dial = Descend(SheetOf(window)).OfType<DayDial>().Single(); dial.Drag("Evening", dial.At(17 * 60 + 33, 80), 15); Assert(evening.Text == "17:30", "a dot dragged along the ring writes its time beside it");
        dial.Drag("Night", dial.At(5, 80), 15); Assert(SheetField(window, Time("Night")).Text == "00:00", "a start can be drawn past midnight"); dial.Drag("Night", dial.At(22 * 60, 80), 15);
        Assert(cable.Written.Count == writes && !fixture.Settings.Schedule.Enabled, "drawing a day changes neither screens nor settings");
        Press(SheetButton(window, "save")); Until(() => !SheetOpen(window), "schedule saved");
        Assert(AppSettings.Load(fixture.SettingsPath) is { Schedule.Enabled: true } saved && saved.ScheduleRow("Evening").Start == new TimeSpan(17, 30, 0), "the saved day is in the file");
        PumpUntil(() => fixture.Worker.Idle, "the mode of this hour"); window.RefreshState(); Assert(cable.Written.Count > writes && host.Capture() is { Mode: "Evening", NextMode: "Night", NextMinute: 1320 }, "saving asks for the mode of this hour, once");
        SettleSettings(fixture); writes = cable.Written.Count; window.OpenSheet("schedule"); Assert(!SheetText(window).Contains("straight away") && !SheetButton(window, "save").IsEnabled, "an unchanged day promises nothing");
        Flip(0); Press(SheetButton(window, "save")); Until(() => !SheetOpen(window), "schedule off"); Assert(!AppSettings.Load(fixture.SettingsPath).Schedule.Enabled && AppSettings.Load(fixture.SettingsPath).ScheduleRow("Evening").Start == new TimeSpan(17, 30, 0) && cable.Written.Count == writes, "switched off, the times are kept and no screen is asked");
        // Night saver holds the screens; a schedule leaves them alone until it ends.
        SettleSettings(fixture); now = now.AddHours(4); host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle && host.Capture().NightActive, "Night saver"); SettleSettings(fixture); window.RefreshState();
        window.OpenSheet("schedule"); Flip(0); Assert(SheetText(window).Contains("Night saver keeps its screens") && !SheetText(window).Contains("straight away"), "with Night saver running the sheet promises no change its screens will not make"); window.CloseSheet(); window.CloseSheet();
        host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle, "Night saver ends");
        Assert(host.SaveSchedule(true, [.. host.OpenSchedule().Select(t => t with { Used = false })]).Result == MaterialSave.Invalid, "the host refuses a schedule without a mode");
    }

    private static void CheckDeskEstimate(string directory)
    {
        var cable = new MoodyTransport(); using var fixture = DeskFixture(directory, cable); var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; Checkpoint(fixture); int writes = cable.Written.Count;
        try
        {
            void Open() { window.OpenSheet("estimate"); Until(() => Descend(SheetOf(window)).OfType<WpfText>().Any(), "estimate read"); }
            Open(); string peak = Words.All["estimate.peak"][0], floor = Words.All["estimate.floor"][0]; Assert(SheetText(window).Contains(Words.All["estimate.generic"][0]) && fixture.EditorCreations == 0, "a guess is called one where it can be corrected");
            SheetField(window, floor).Text = "400"; Assert(!SheetButton(window, "save").IsEnabled && SheetText(window).Contains(Words.All["estimate.bad"][0]), "a panel cannot be darker at 100 % than at 0 %");
            SheetField(window, floor).Text = "20"; SheetField(window, peak).Text = "420"; Press(SheetButton(window, "save")); Until(() => !SheetOpen(window), "estimate saved");
            var d = host.Capture().Displays.Single(x => x.Key == host.Capture().SelectedKey); Assert(d is { PeakNits: 420, FloorNits: 20, Guess: false } && cable.Written.Count == writes, "a corrected estimate counts at once and touches no screen");
            Open(); File.WriteAllText(fixture.ProfilePath, File.ReadAllText(fixture.ProfilePath) + "\n"); SheetField(window, peak).Text = "430"; Press(SheetButton(window, "save")); Until(() => Note(window) != Words.All["saving"][0], "changed file");
            Assert(SheetOpen(window) && Note(window) == Words.All["estimate.changed"][0], "a file somebody else changed is not written over"); window.CloseSheet(); window.CloseSheet();
            Open(); Press(SheetButton(window, "estimate.forget")); Until(() => !SheetOpen(window), "estimate forgotten"); Assert(host.Capture().Displays.Single(x => x.Key == d.Key).Guess, "and it can be taken back");
            File.WriteAllText(fixture.ProfilePath, "[]"); window.OpenSheet("estimate"); Until(() => !SheetOpen(window), "unreadable estimates"); Assert(Shown(window, "Message") == Words.All["estimate.unreadable"][0] && File.ReadAllText(fixture.ProfilePath) == "[]", "a file that cannot be read is left alone, and said so");
        }
        finally { PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }

    private static void CheckDeskComfort(string directory)
    {
        var cable = new MoodyTransport(); DeskComfort panel = null; int refuse = 0;
        using var fixture = DeskFixture(directory, cable, comfort: (key, _) => panel ??= new DeskComfort(key), write: write => Volatile.Read(ref refuse) != 0 ? SettingsSaveResult.Failed : write());
        var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; SettleSettings(fixture); Checkpoint(fixture); window.RefreshState();
        bool Holds() => Private<bool>(fixture.Form, "_comfortSessionActive"); int scans = fixture.Scans;
        void Open() { window.OpenSheet("comfort"); Until(() => Note(window).Length > 0 || Descend(SheetOf(window)).OfType<DeskMiniature>().Any(), "light read"); }
        void Ready(string said) => Until(() => Note(window) == Words.All[said][0], said);
        Open(); Assert(Holds() && SheetText(window).Contains("Brightness 40%") && SheetText(window).Contains(Words.All["comfort.nothing"][0]), "the sheet shows the light the monitor reports, and that nothing is remembered");
        int writes = cable.Written.Count; host.Execute(MaterialAction.Brightness, host.Capture().SelectedKey, host.Capture().Generation, 5); Assert(cable.Written.Count == writes, "while a light is compared, nothing else moves the screens");
        Press(SheetButton(window, "remember")); Ready("comfort.kept"); Assert(AppSettings.Load(fixture.SettingsPath).ComfortProfiles.Single() is { Brightness: 40, HardwareMode: "Custom" } && panel.Writes == 0, "remembering writes the file and not the screen");
        var reader = Picks(window).Single(p => AutomationProperties.GetName(p).EndsWith("Reader")); reader.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Ready("comfort.applied");
        Assert(panel.Value.HardwareMode == "Reader" && SheetText(window).Contains("Brightness 28%"), "a picture mode is asked for, read back and shown");
        Press(SheetButton(window, "comfort.undo")); Ready("comfort.applied"); Assert(panel.Value is { HardwareMode: "Custom", Brightness: 40 }, "the last change can be taken back");
        panel.Ignores = true; Picks(window).Single(p => AutomationProperties.GetName(p).EndsWith("Reader")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Ready("comfort.unverified");
        Assert(SheetButton(window, "comfort.undo").IsEnabled, "a mode the monitor did not take is not called applied, and the way back stays open"); panel.Ignores = false;
        panel.Sleeps = true; Press(SheetButton(window, "comfort.again")); Ready("comfort.failed"); Assert(!SheetButton(window, "remember").IsEnabled, "a monitor that does not answer has no light to remember"); panel.Sleeps = false;
        Press(SheetButton(window, "comfort.again")); Until(() => SheetButton(window, "remember").IsEnabled, "answers again");
        Volatile.Write(ref refuse, 1); panel.Value = panel.Value with { Brightness = 33 }; Press(SheetButton(window, "remember")); Ready("comfort.unsaved"); Volatile.Write(ref refuse, 0);
        Assert(fixture.Settings.ComfortProfiles.Single().Brightness == 40, "a light that could not be written down is not called remembered");
        panel.Gate.Reset(); Press(SheetButton(window, "comfort.again")); window.CloseSheet(); Assert(SheetOpen(window) && Holds(), "the sheet stays while the monitor is being asked");
        window.Hide(); Application.DoEvents(); panel.Gate.Set(); Until(() => !Holds(), "a window that was put away gives the screens back"); Until(() => fixture.Scans > scans && !host.Capture().Reading, "the desk is read again after changes");
        window.Show(); Application.DoEvents(); window.RefreshState(); Assert(!SheetOpen(window) && host.Capture().Displays.Count == 3, "afterwards the desk is itself again");
        SettleSettings(fixture); Checkpoint(fixture); scans = fixture.Scans; window.RefreshState(); Open(); window.CloseSheet(); Assert(!Holds() && fixture.Scans == scans, "looking alone needs no new scan");
        host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle && host.Capture().NightActive, "Night saver"); SettleSettings(fixture); window.RefreshState();
        Open(); Assert(Note(window) == Words.All["comfort.later"][0] && !Holds() && !SheetButton(window, "remember").IsEnabled, "a temporary light cannot be remembered as a comfortable one"); window.CloseSheet();
        host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle, "Night saver ends"); SettleSettings(fixture);
        window.RefreshState(); Open(); Assert(Holds(), "a comparison is open when the app is asked to leave"); // Disposing the fixture chooses Exit.
    }

    private static void CheckDeskOffers(string directory, string main)
    {
        var cable = new MoodyTransport(); int loads = 0; using var gate = new ManualResetEventSlim(false);
        using var fixture = DeskFixture(directory, cable, features: m =>
        {
            Interlocked.Increment(ref loads); gate.Wait(TimeSpan.FromSeconds(10)); m.Features.Clear();
            void Offer(byte code, int now, int max, bool odd, params int[] allowed) => m.Features.Add(new VcpFeature { Definition = VcpCatalog.Find(code), Current = now, Max = max, AllowedValues = [.. allowed], CurrentIsUnadvertised = odd });
            Offer(0x60, 0x0F, 0, false, 0x0F, 0x11); Offer(0x14, 0x99, 0, true, 0x05, 0x0B, 0x99); Offer(0x62, 30, 100, false); Offer(0x04, 0, 0, false); m.FeaturesLoaded = true;
        });
        var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; Checkpoint(fixture); window.RefreshState();
        window.OpenSheet("offers"); Assert(SheetText(window).Contains(Words.All["offers.wait"][0]), "asking a monitor takes a while, and the sheet says so"); window.CloseSheet(); Assert(!SheetOpen(window), "a question may be walked away from");
        gate.Set(); window.OpenSheet("offers"); Until(() => Picks(window).Length == 5, "offers"); Assert(loads == 1, "a monitor is asked once");
        Assert(SheetText(window).Contains("Not on its list (0x99)") && SheetText(window).Contains("User 1"), "a value outside the monitor's own list is shown as that");
        var volume = SheetLevels(window).Single(); volume.Slider.Value = 45; PumpUntil(() => fixture.Worker.Idle, "volume"); Assert(cable.Vcp.Last() == (0x62, 45), "a control asks the monitor for its value");
        int before = cable.Vcp.Count; var hdmi = Picks(window).Single(p => AutomationProperties.GetName(p).EndsWith("HDMI 1"));
        void Pick() => hdmi.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Pick(); Assert(cable.Vcp.Count == before && SheetText(window).Contains("will show HDMI 1") && hdmi.IsChecked != true, "leaving this computer's picture asks first, and nothing is chosen until then");
        Press(SheetButton(window, "offers.leave")); PumpUntil(() => fixture.Worker.Idle, "nothing"); Assert(cable.Vcp.Count == before, "leaving it asks for nothing");
        Pick(); Press(SheetButton(window, "offers.sure")); PumpUntil(() => fixture.Worker.Idle, "input"); Assert(cable.Vcp.Last() == (0x60, 0x11), "said yes to, it is asked for");
        before = cable.Vcp.Count; Press(SheetButton(window, "vcp.04")); Assert(cable.Vcp.Count == before && SheetText(window).Contains(Words.All["vcp.04.ask"][0]), "a factory reset asks first");
        host.SetOffer(host.Capture().SelectedKey, host.Capture().Generation - 1, 0x62, 10); host.SetOffer(host.Capture().SelectedKey, host.Capture().Generation, 0x62, 101); host.SetOffer(host.Capture().SelectedKey, host.Capture().Generation, 0x60, 0x12); PumpUntil(() => fixture.Worker.Idle, "refused offers");
        Assert(cable.Vcp.Count == before, "an old desk, a value out of range and an input the monitor never listed reach no cable"); window.CloseSheet();
    }

    private static void CheckDeskShortcut(string directory, string main, string tall)
    {
        var cable = new MoodyTransport(); using var fixture = DeskFixture(directory, cable); var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; Checkpoint(fixture);
        void Select(string key) { host.Execute(MaterialAction.SelectDisplay, key, host.Capture().Generation); window.RefreshState(); }
        Assert(host.ShortcutText(0x42, true, true, false) == "Ctrl+Alt+B" && host.ShortcutText(0x42, false, false, false) == null, "a shortcut needs a key that is held");
        Select(main); window.OpenSheet("shortcut"); Assert(!SheetButton(window, "save").IsEnabled, "there is nothing to save before keys were pressed"); window.CloseSheet();
        var saved = host.SaveShortcut(main, host.Capture().Generation, "Ctrl+Alt+B"); PumpUntil(() => saved.IsCompleted, "shortcut"); window.RefreshState();
        Assert(saved.Result == MaterialSave.Saved && AppSettings.Load(fixture.SettingsPath).ScreenBlankHotkeyFor(main) == "Ctrl+Alt+B", "a shortcut is saved and registered"); SettleSettings(fixture);
        Assert(host.SaveShortcut(tall, host.Capture().Generation, "Alt+Ctrl+B").Result is MaterialSave.Taken or MaterialSave.Invalid && host.SaveShortcut(tall, host.Capture().Generation, "Ctrl+Alt+B").Result == MaterialSave.Taken, "two screens cannot share one");
        fixture.RefuseShortcutRegistration = true; saved = host.SaveShortcut(tall, host.Capture().Generation, "Ctrl+Alt+N"); PumpUntil(() => saved.IsCompleted, "a held shortcut"); window.RefreshState();
        Assert(saved.Result == MaterialSave.Unavailable && Shown(window, "Message").Contains("another program holds it"), "a shortcut another program holds is not called working"); fixture.RefuseShortcutRegistration = false; SettleSettings(fixture);
        Select(main); window.OpenSheet("shortcut"); Assert(SheetField(window, Words.All["shortcut.press"][0]).Text == "Ctrl+Alt+B", "the sheet shows the shortcut in force"); Press(SheetButton(window, "shortcut.clear")); Until(() => !SheetOpen(window), "shortcut cleared");
        Assert(AppSettings.Load(fixture.SettingsPath).ScreenBlankHotkeyFor(main).Length == 0, "and lets it go");
        window.OpenSheet("report"); string report = Descend(SheetOf(window)).OfType<WpfText>().Single().Text; Assert(report.Contains("support report") && !report.Contains("Studio") && !report.Contains("desk-fixture") && fixture.ConnectionHelpCreations == 0, "the support report is shown as it would be copied, without names"); window.CloseSheet();
        window.OpenSheet("about"); Assert(SheetText(window).Contains(AboutForm.VersionText) && fixture.AboutCreations == 0, "about is a sheet too");
        Assert(SheetText(window).Contains("Snowy (snowyukitty)") && SheetText(window).Contains(Words.All["about.made"][0]), "about says who made it");
        var open = MaterialWindow.OpenPage; var asked = new List<string>();
        try
        {
            MaterialWindow.OpenPage = asked.Add; Press(SheetButton(window, "about.snowy")); Assert(asked is ["https://github.com/snowyukitty"], "one press asks the browser for the author's page, and nothing asked before it");
            MaterialWindow.OpenPage = _ => throw new System.ComponentModel.Win32Exception(1155); Press(SheetButton(window, "about.snowy")); Assert(SheetText(window).Contains(MaterialWindow.AuthorPage), "without a browser the address is shown");
        }
        finally { MaterialWindow.OpenPage = open; }
        window.CloseSheet();
    }

    /// <summary>Outside the window: the tray follows the desk's language, and the classic window keeps its English.</summary>
    private static void CheckDeskShell(string directory)
    {
        var cable = new MoodyTransport(); using var fixture = DeskFixture(directory, cable, prepare: s => { s.DeskLanguage = "ja"; s.UseMaterialInterface = true; }, material: true); var window = OpenDesk(fixture);
        var menu = Private<NotifyIcon>(fixture.Form, "_tray").ContextMenuStrip;
        string[] Read() { typeof(ToolStripDropDown).GetMethod("OnOpening", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(menu, [new System.ComponentModel.CancelEventArgs()]); return [.. menu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text)]; }
        string[] ja = Read(); Assert(ja.SequenceEqual(new[] { "tray.show", "Day", "Evening", "Night", "Custom", "saver", "warmth.off", "startup", "hidden", "exit" }.Select(w => Words.All[w][1])), "the tray speaks the desk's language: " + string.Join(", ", ja));
        fixture.Settings.UseMaterialInterface = false; Assert(Read().SequenceEqual(["Show LumenDeck", "Day", "Evening", "Night", "Custom", "Night saver", "Warmth off", "Start with Windows", "Start minimised", "Exit"]), "with the classic window it keeps the words that window uses");
    }
}
