using System.Diagnostics;
using System.Windows;
using LumenDeck.Material;
using Display = LumenDeck.Monitor;
using FormsApp = System.Windows.Forms.Application;

namespace LumenDeck.Rehearsal;

/// <summary>
/// The real application on a desk that does not exist. The main window, controller, worker, settings and
/// schedule are the shipping ones; the monitors, their cables, the clock, gamma, hot keys and startup are
/// not. Settings live in a temporary folder that is removed at the end. Every synthetic screen lies far
/// outside the real desktop, so blackout covers and name cards have nothing real to land on.
/// </summary>
internal sealed class Rehearsal : IDisposable
{
    internal sealed record Screen(string Key, string Name, int X, int Y, int W, int H, int Floor, int Peak, bool Primary = false, bool Built = false);
    private static readonly Screen Main27 = new("fictitious-27", "Studio 27", 0, 0, 2560, 1440, 40, 350, true), Tall = new("fictitious-24", "Reading 24", 2560, -330, 1200, 1920, 45, 250),
        Laptop = new("fictitious-laptop", "Laptop", -1920, 390, 1920, 1200, 15, 300, Built: true), Wide = new("fictitious-34", "Wide 34", 0, 1080, 3440, 1440, 45, 300, true), Upper = new("fictitious-upper", "Upper 24", 760, 0, 1920, 1080, 45, 300);
    internal static readonly Dictionary<string, Screen[]> Desks = new()
    {
        ["one"] = [Main27], ["two"] = [Main27, Tall], ["three"] = [Laptop, Main27, Tall], ["stacked"] = [Upper, Wide],
        ["four"] = [Laptop, Main27, Tall, new("fictitious-top", "Reference 27", 0, -1440, 2560, 1440, 40, 320)],
        ["portrait"] = [new("fictitious-p1", "Left page", 0, 0, 1080, 1920, 40, 280, true), new("fictitious-p2", "Right page", 1080, 0, 1080, 1920, 40, 280)],
        ["six"] = [.. Enumerable.Range(0, 6).Select(i => new Screen("fictitious-w" + i, "Wall " + (i + 1), i % 3 * 1920, i / 3 * 1080, 1920, 1080, 40, 300, i == 4))],
        ["names"] = [new("fictitious-n1", "書斎のとても長い名前のモニター 27インチ カラーマネジメント対応", 0, 0, 2560, 1440, 40, 350, true), new("fictitious-n2", "Extraordinarily Long Professional Reference Display Name 32UHD-X", 2560, 0, 1200, 1920, 45, 250)],
        ["none"] = [],
    };

    /// <summary>A cable with a temperament. Counts what reaches it.</summary>
    internal sealed class Cable : IDdcTransport
    {
        internal readonly Dictionary<string, int> Values = [];
        internal readonly Dictionary<string, string> Manner = [];
        internal readonly List<(string Key, int Value, double At)> Written = [];
        internal readonly Stopwatch Clock = Stopwatch.StartNew();
        public bool CanWrite(Display m) => true;
        private void Wait(Display m) { if (Manner.GetValueOrDefault(m.StableKey) is { } how && how.StartsWith("slow")) Thread.Sleep(int.Parse(how[4..])); }
        public bool Write(Display m, DdcWorker.Feature feature, byte code, int value)
        {
            if (feature == DdcWorker.Feature.Brightness) lock (Written) Written.Add((m.StableKey, value, Clock.Elapsed.TotalMilliseconds));
            Wait(m); string how = Manner.GetValueOrDefault(m.StableKey, "");
            if (how == "silent") return false;
            if (feature == DdcWorker.Feature.Brightness && how != "stubborn") Values[m.StableKey] = value;
            if (feature == DdcWorker.Feature.Contrast) Values[m.StableKey + "/c"] = value;
            return true;
        }
        public bool Read(Display m, DdcWorker.Feature feature, out int actual)
        {
            Wait(m); actual = 0;
            return Manner.GetValueOrDefault(m.StableKey) != "silent" && Values.TryGetValue(m.StableKey + (feature == DdcWorker.Feature.Contrast ? "/c" : ""), out actual);
        }
        public bool RestoreBrightness(Display m, int value) { Values[m.StableKey] = value; return true; }
    }
    /// <summary>A monitor to compare on: it has three picture modes, and each brings a brightness of its own.</summary>
    private sealed class Studio(Cable wire, string key, int kelvin) : IComfortHardware
    {
        private string _mode = "Custom"; private int _kelvin = kelvin;
        public ComfortReading Read() => new(new ComfortProfile { Key = key, DisplayName = "Rehearsal", Brightness = wire.Values[key], Contrast = wire.Values[key + "/c"], Kelvin = _kelvin, HardwareMode = _mode, RememberedAt = DateTimeOffset.UnixEpoch }, ["Custom", "Reader", "Cinema"], "", true);
        public void SetMode(string mode) { _mode = mode; wire.Values[key] = mode switch { "Reader" => 28, "Cinema" => 55, _ => 45 }; }
        public void SetLevels(ComfortProfile profile) { wire.Values[key] = (int)Math.Round(profile.Brightness ?? 0); wire.Values[key + "/c"] = (int)Math.Round(profile.Contrast ?? 0); _kelvin = profile.Kelvin; }
    }
    private sealed class QuietMain(MainFormHost host, bool quiet) : MainForm(host) { protected override bool ShowWithoutActivation => quiet; }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "LumenDeck-rehearsal-" + Guid.NewGuid().ToString("N"));
    internal readonly Cable Wire = new();
    internal readonly AppSettings Settings;
    internal readonly DdcWorker Worker;
    internal readonly MainForm Form;
    internal MaterialWindow Window;
    internal int ScanMilliseconds, Scans;

    internal Rehearsal(string desk, Func<DateTime> now, bool quiet, Action<AppSettings> prepare = null, bool guesses = false, string cannot = null, int scan = 0, string from = null)
    {
        Environment.SetEnvironmentVariable("LUMENDECK_DIAG", null);
        Directory.CreateDirectory(_folder); ScanMilliseconds = scan;
        var screens = Desks[desk];
        PanelDatabase.InstallProfiles(guesses ? [] : screens.ToDictionary(s => s.Name, s => new PanelDatabase.Profile(s.Peak, s.Floor)));
        foreach (var s in screens) { Wire.Values[s.Key] = (int)Math.Round((160.0 - s.Floor) / (s.Peak - s.Floor) * 100); Wire.Values[s.Key + "/c"] = 50; }
        string path = Path.Combine(_folder, "settings.json");
        if (from != null) { File.Copy(from, path); Settings = AppSettings.Load(path); }
        else { Settings = new AppSettings(path) { MinimiseToTray = false, ReapplyColourOnStart = false, UseMaterialInterface = true }; Settings.Schedule.Enabled = true; }
        prepare?.Invoke(Settings);
        Worker = new DdcWorker(Wire, DdcWorker.VerifySettleMilliseconds);
        var host = new MainFormHost
        {
            Settings = Settings, Worker = Worker, ShowTrayIcon = false, EnableMaterialInterface = !quiet, Now = now, ScheduleCheckMilliseconds = 3_600_000,
            EnumerateMonitors = () =>
            {
                Scans++; Thread.Sleep(ScanMilliseconds);
                return [.. screens.Select(s => new Display
                {
                    StableKey = s.Key, Description = s.Name, IsPrimary = s.Primary, IsInternalPanel = s.Built,
                    Rect = new Native.RECT { Left = s.X - 30000, Top = s.Y - 30000, Right = s.X + s.W - 30000, Bottom = s.Y + s.H - 30000 },
                    SupportsBrightness = s.Key != cannot, Brightness = Wire.Values[s.Key], BrightnessMin = 0, BrightnessMax = 100,
                    SupportsContrast = s.Primary, Contrast = Wire.Values[s.Key + "/c"], ContrastMin = 0, ContrastMax = 100,
                })];
            },
            SaveGamma = () => { }, ApplyGamma = _ => true, RepairStartup = () => { }, ReadStartupState = () => false, SetStartup = _ => false,
            RegisterHotKey = (_, _, _, _) => true, UnregisterHotKey = (_, _) => true,
            CreateComfortHardware = (key, kelvin) => new Studio(Wire, key, kelvin),
            LoadFeatures = m =>
            {
                m.Features.Clear();
                void Offer(byte code, int now, int max, params int[] allowed) => m.Features.Add(new VcpFeature { Definition = VcpCatalog.Find(code), Current = now, Max = max, AllowedValues = [.. allowed] });
                Offer(0x60, 0x0F, 0, 0x0F, 0x11, 0x12); Offer(0x14, 0x05, 0, 0x04, 0x05, 0x08, 0x0B); Offer(0xDC, 0x00, 0, 0x00, 0x03, 0x05); Offer(0x62, 30, 100); Offer(0x16, 50, 100); Offer(0x18, 50, 100); Offer(0x1A, 48, 100); Offer(0x04, 0, 0); Offer(0x08, 0, 0);
                m.FeaturesLoaded = true;
            },
            OpenProfile = context => PanelProfileStore.Open(Path.Combine(_folder, "panels.json"), context.ModelName, context.InternalPanel),
            CreateProfileEditor = (store, context) => new ProfileEditorForm(store, context), ShowProfileReadError = (_, _) => { },
        };
        Form = new QuietMain(host, quiet) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-30000, -30000), ShowInTaskbar = false };
    }

    /// <summary>For scripts: the window is shown without taking focus, at a client size in device-independent units.</summary>
    internal void Open(double width, double height)
    {
        Form.Show();
        Window = Form.OpenMaterialWindow(false);
        Window.ShowActivated = false; Window.ShowInTaskbar = false; Window.WindowStartupLocation = WindowStartupLocation.Manual; Window.Left = 0; Window.Top = 0;
        Window.Show(); Size(width, height);
        if (ScanMilliseconds == 0) Until(() => !State.Reading, "first scan");
        Settle();
    }
    internal void Size(double width, double height)
    {
        Window.UpdateLayout(); var root = (FrameworkElement)Window.FindName("Root");
        Window.Width = width + Window.ActualWidth - root.ActualWidth; Window.Height = height + Window.ActualHeight - root.ActualHeight; Window.UpdateLayout(); Program.Pump(60);
    }
    internal MaterialSnapshot State => ((IMaterialHost)Form).Capture();
    internal void Do(MaterialAction action, int value = 0, string key = null) { var s = State; ((IMaterialHost)Form).Execute(action, key ?? s.SelectedKey, s.Generation, value); Window.RefreshState(); }
    internal void Settle(int milliseconds = 250) { Until(() => Worker.Idle && !State.SavePending, "a quiet worker"); Program.Pump(milliseconds); Window?.RefreshState(); }
    internal static void Until(Func<bool> done, string what, int seconds = 20)
    {
        var clock = Stopwatch.StartNew();
        while (!done()) { if (clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException("Waited too long for " + what); Program.Pump(15); }
    }
    public void Dispose()
    {
        try
        {
            var save = Stopwatch.StartNew(); while (!Form.IsDisposed && State.SavePending && save.Elapsed.TotalSeconds < 5) Program.Pump(20);
            if (!Form.IsDisposed) { if (Window != null) Do(MaterialAction.Exit); Program.Pump(100); }
            Form.Dispose(); Worker.Dispose();
        }
        finally
        {
            for (int i = 0; i < 20 && Directory.Exists(_folder); i++) try { Directory.Delete(_folder, true); } catch (IOException) { Thread.Sleep(50); }
        }
    }
}

internal static partial class Program
{
    private static readonly DateTime SampleNow = new(2026, 6, 10, 16, 10, 0);

    /// <summary>The app to hold in your hands: `--desk three`, with options for the situation.</summary>
    private static int Live(string[] args)
    {
        string Option(string name, string fallback) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
        string desk = args.Length > 1 && Rehearsal.Desks.ContainsKey(args[1]) ? args[1] : "three", state = Option("--state", "calm");
        var screens = Rehearsal.Desks[desk]; string last = screens.LastOrDefault()?.Key;
        FormsApp.SetHighDpiMode(HighDpiMode.PerMonitorV2); FormsApp.EnableVisualStyles(); FormsApp.SetCompatibleTextRenderingDefault(false);
        using var rehearsal = new Rehearsal(desk, () => DateTime.Now, quiet: false, s =>
        {
            s.DeskLanguage = Option("--lang", "en"); s.DeskMoths = !args.Contains("--no-moths");
            // A schedule asks for its mode as soon as the first scan is done. A desk that should start in a certain
            // state must not be asked for anything, so there it is off unless --schedule on says otherwise.
            s.Schedule.Enabled = Option("--schedule", state is "calm" or "cannot" or "busy" ? "on" : "off") == "on";
        }, guesses: state == "guess", cannot: state == "cannot" ? last : null, scan: state == "busy" ? 6000 : 300);
        if (int.TryParse(Option("--text", ""), out int text)) TextSize.Pretend = Math.Clamp(text, 100, 225) / 100.0;
        if (last != null)
        {
            if (state is "glare" or "guess") rehearsal.Wire.Values[last] = 92;
            if (state is "silent" or "stubborn") rehearsal.Wire.Manner[last] = state;
            if (state == "slow") rehearsal.Wire.Manner[last] = "slow700";
        }
        Console.WriteLine($"Synthetic desk '{desk}', state '{state}'. No real monitor, setting, hot key or startup entry is used. Close the window to end.");
        if (args[0] == "--desk-check")
        {
            // The same start on a private desktop, closed the way a person would close it.
            var end = new System.Windows.Forms.Timer { Interval = 2500 };
            end.Tick += (_, _) => { end.Stop(); Console.WriteLine($"At rest: written {rehearsal.Wire.Written.Count}, glare {rehearsal.State.Glare?.Key ?? "none"}, " + string.Join(", ", rehearsal.State.Displays.Select(d => $"{d.Name} {d.ShownPercent}% {d.Answer}"))); var window = System.Windows.PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().Select(s => s.RootVisual).OfType<MaterialWindow>().FirstOrDefault(); Console.WriteLine(window is { IsVisible: true } ? $"PASS: the window is open with {rehearsal.State.Displays.Count} screens" : "FAIL: no window"); window?.Close(); };
            end.Start();
        }
        FormsApp.Run(rehearsal.Form); Console.WriteLine("Closed.");
        return 0;
    }

    private sealed record Shot(string Name, string Desk, Action<Rehearsal> Act, double W = 1080, double H = 728, bool Guess = false, string Cannot = null, int Scan = 0, Action<AppSettings> Prepare = null, double Scale = 1, bool Plain = false, int Text = 100);

    private static void Late(Rehearsal r, int moment) { r.Do(MaterialAction.Moment, moment); r.Settle(700); }
    private static void Glare(Rehearsal r, string key = "fictitious-24") { r.Do(MaterialAction.Brightness, 92, key); r.Settle(700); r.Do(MaterialAction.SelectDisplay, key: r.State.Displays.First(d => d.Primary).Key); }
    private static void Sheet(Rehearsal r, string button) { ((System.Windows.Controls.Button)r.Window.FindName(button)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(150); }
    private static readonly Shot[] Shots =
    [
        new("day", "three", r => Late(r, 0)), new("evening", "three", r => Late(r, 500)), new("night", "three", r => Late(r, 1000)), new("between", "three", r => Late(r, 760)),
        new("glare", "three", r => Glare(r)), new("glare-no-moths", "three", r => Glare(r), Prepare: s => s.DeskMoths = false), new("glare-guess", "three", r => Glare(r), Guess: true),
        new("guess-tried", "three", r => { Glare(r); r.Do(MaterialAction.Shoo, key: "fictitious-24"); r.Do(MaterialAction.SelectDisplay, key: "fictitious-24"); r.Settle(700); }, Guess: true),
        new("saver", "three", r => { Late(r, 1000); r.Do(MaterialAction.NightSaver); r.Settle(700); }),
        new("silent", "three", r => { r.Wire.Manner["fictitious-24"] = "silent"; r.Do(MaterialAction.SelectDisplay, key: "fictitious-24"); r.Do(MaterialAction.Brightness, 40, "fictitious-24"); r.Settle(700); }),
        new("waiting", "three", r => { r.Wire.Manner["fictitious-24"] = "slow4000"; r.Do(MaterialAction.SelectDisplay, key: "fictitious-24"); r.Do(MaterialAction.Brightness, 40, "fictitious-24"); Pump(1900); r.Window.RefreshState(); }),
        new("cannot", "three", r => r.Do(MaterialAction.SelectDisplay, key: "fictitious-24"), Cannot: "fictitious-24"),
        new("dark", "three", r => { r.Do(MaterialAction.Blank); r.Settle(600); }), new("busy", "three", _ => Pump(300), Scan: 2500), new("rescan", "three", r => { r.ScanMilliseconds = 3000; r.Do(MaterialAction.Refresh); Pump(900); }), new("empty", "none", _ => Pump(300)), new("empty-no-moths", "none", _ => Pump(300), Prepare: s => s.DeskMoths = false),
        new("settings", "three", r => Sheet(r, "SettingsButton")), new("more", "three", r => Sheet(r, "MoreButton")), new("keys", "three", r => { Sheet(r, "SettingsButton"); }),
        new("one", "one", r => Late(r, 500)), new("two", "two", r => Late(r, 500)), new("four", "four", r => Late(r, 0)), new("six", "six", r => Late(r, 500)), new("stacked", "stacked", r => Late(r, 1000)), new("portrait", "portrait", r => Late(r, 0)),
        new("names", "names", r => Late(r, 0)), new("small-day", "three", r => Late(r, 0), 644, 571), new("small-glare", "three", r => Glare(r), 644, 571), new("small-guess", "six", r => Glare(r, "fictitious-w2"), 644, 571, Guess: true), new("small-saver-ja", "three", r => { r.Do(MaterialAction.NightSaver); r.Settle(700); }, 644, 571, Prepare: s => s.DeskLanguage = "ja"),
        new("small-silent-ja", "three", r => { r.Wire.Manner["fictitious-27"] = "stubborn"; r.Do(MaterialAction.Brightness, 80); r.Settle(700); }, 644, 571, Prepare: s => s.DeskLanguage = "ja"),
        .. new[] { "ja", "zh" }.SelectMany(l => new (string Name, Action<Rehearsal> Act)[] { ("day", r => Late(r, 0)), ("evening", r => Late(r, 500)), ("night", r => Late(r, 1000)), ("glare", r => Glare(r)), ("saver", r => { Late(r, 1000); r.Do(MaterialAction.NightSaver); r.Settle(700); }) }
            .Select(shot => new Shot($"{l}-{shot.Name}", "three", shot.Act, Prepare: s => s.DeskLanguage = l == "zh" ? "zh-Hant" : l))),
        new("zh-settings", "three", r => Sheet(r, "SettingsButton"), Prepare: s => s.DeskLanguage = "zh-Hant"),
        .. new[] { "levels", "schedule", "estimate", "comfort", "offers", "shortcut", "report", "about", "guide", "help", "keys" }.SelectMany(sheet => new[] { "en", "ja", "zh" }.SelectMany(l => new[] { true, false }.Select(large => new Shot($"sheet-{sheet}{(large ? "" : "-small")}{(l == "en" ? "" : "-" + l)}", "three",
            r => { r.Do(MaterialAction.SelectDisplay, key: "fictitious-27"); r.Window.OpenSheet(sheet); Pump(500); r.Window.RefreshState(); Pump(100); }, large ? 1080 : 644, large ? 728 : 571, Prepare: s => { s.DeskLanguage = l == "zh" ? "zh-Hant" : l; if (sheet == "comfort") s.ComfortProfiles = [new ComfortProfile { Key = "fictitious-27", DisplayName = "Studio 27", Brightness = 31, Contrast = 50, Kelvin = 4800, HardwareMode = "Reader", RememberedAt = new(SampleNow) }]; })))),
        new("big", "three", r => Late(r, 500), 1880, 990),
        new("plain", "three", r => Glare(r), Plain: true), new("plain-cannot", "three", _ => { }, Cannot: "fictitious-24", Plain: true), new("plain-saver", "three", r => { r.Do(MaterialAction.NightSaver); r.Settle(700); }, Plain: true), new("plain-settings", "three", r => Sheet(r, "SettingsButton"), Plain: true), new("plain-silent", "three", r => { r.Wire.Manner["fictitious-24"] = "silent"; r.Do(MaterialAction.SelectDisplay, key: "fictitious-24"); r.Do(MaterialAction.Brightness, 40, "fictitious-24"); r.Settle(700); }, Plain: true),
    ];

    /// <summary>Every state of the real window as a picture, on a private desktop.</summary>
    private static int Shoot(string folder, string[] only)
    {
        Directory.CreateDirectory(folder); int failed = 0;
        FormsApp.SetHighDpiMode(HighDpiMode.PerMonitorV2); FormsApp.EnableVisualStyles();
        double scale = only.Select(o => o.StartsWith("--scale=") ? double.Parse(o[8..], System.Globalization.CultureInfo.InvariantCulture) : 0).DefaultIfEmpty(0).Max(); int text = only.Select(o => o.StartsWith("--text=") ? int.Parse(o[7..]) : 0).DefaultIfEmpty(0).Max(); string mark = only.FirstOrDefault(o => o.StartsWith("--mark="))?[7..] ?? ""; bool desert = only.Contains("--theme=desert"), night = only.Contains("--theme=night"), still = only.Contains("--still"); only = [.. only.Where(o => !o.StartsWith("--"))];
        foreach (var shot in Shots.Where(s => only.Length == 0 || only.Contains(s.Name)))
        {
            try
            {
                ContrastTheme.Pretend = desert ? ContrastTheme.Desert : shot.Plain || night ? ContrastTheme.NightSky : null; RoomView.PretendStill = still ? true : null; TextSize.Pretend = (text > 0 ? text : shot.Text) / 100.0;
                using var r = new Rehearsal(shot.Desk, () => SampleNow, quiet: true, shot.Prepare, shot.Guess, shot.Cannot, shot.Scan);
                r.Open(shot.W, shot.H); shot.Act(r);
                r.Window.RenderReference(Path.Combine(folder, shot.Name + mark + ".png"), scale > 0 ? scale : shot.Scale);
                if (shot.Scan > 0 || shot.Name == "rescan") Rehearsal.Until(() => !r.State.Reading, "scan");
                Console.WriteLine("PASS: " + shot.Name);
            }
            catch (Exception ex) { failed++; Console.WriteLine($"FAIL: {shot.Name}: {ex}"); }
        }
        return failed == 0 ? 0 : 1;
    }
}
