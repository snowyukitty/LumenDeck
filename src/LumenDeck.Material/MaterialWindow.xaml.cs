using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LumenDeck.Material;

/// <summary>
/// The desk as a room you can touch. Presentation only: it shows one snapshot, asks for things,
/// and owns no device, no settings and no idea of its own about what a screen did.
/// </summary>
public partial class MaterialWindow : Window
{
    private const int Active = 250, Resting = 1000;
    private readonly IMaterialHost _host;
    private readonly DispatcherTimer _timer, _sayTimer, _nameTimer;
    private readonly RoomView _room = new();
    private readonly Canvas _glasses = new();
    private readonly CordHandle _cord = new() { Width = 56, Height = 76 };
    private readonly DayDial _dial = new();
    private readonly LevelRow _brightness = new(), _warmth = new();
    private readonly Dictionary<string, GlassPane> _panes = [];
    private readonly Dictionary<string, (int Asked, bool Queued, long Since)> _asked = [];
    private readonly Dictionary<string, SolidColorBrush> _inks = [];
    private readonly Dictionary<(MaterialAction Action, string Key, int Generation), int> _wishes = [];
    private Words _words = new("en");
    private MaterialSnapshot? _snapshot;
    private IReadOnlyList<MaterialDisplay> _known = [];
    private MaterialDisplay? Selected => _snapshot?.Displays.FirstOrDefault(d => d.Key == _snapshot.SelectedKey);
    private HwndSource? _source;
    private bool _shutdown, _refreshQueued, _naming, _flushing, _wasNight;
    private string? _warming; private string _hostWarning = "", _trackDrawn = "";
    private double _grabY, _paneFrom; private int _lastMoment = -1; private bool _pulling; private double _cordY;

    public MaterialWindow(IMaterialHost host)
    {
        _host = host;
        foreach (string name in new[] { "Ink", "DeskInk", "Desk", "Well", "WellInk", "Bezel", "BezelInk", "Sun", "SunInk", "Rim" })
            Resources[name] = _inks[name] = Brushes.Transparent;
        InitializeComponent();
        Stage.Children.Add(_room); Screens.Children.Add(_glasses); Screens.Children.Add(_room.Front);
        Tags.Children.Insert(0, _cord); DialHost.Child = _dial;
        LevelHost.Children.Add(_brightness); LevelHost.Children.Add(_warmth);
        Register(_brightness, "Brightness"); Register(_warmth, "Warmth");
        Hold(_brightness, MaterialAction.Brightness); Hold(_warmth, MaterialAction.Warmth);
        _warmth.Convert = v => 6500 - v; _warmth.Slider.SmallChange = 50; _warmth.Slider.LargeChange = 500; _warmth.Slider.IsSnapToTickEnabled = true; _warmth.Slider.TickFrequency = 50;
        _brightness.Range = () => Selected is { BrightnessSupported: true } d ? (d.BrightnessMin, d.BrightnessMax, d.Brightness, _words.Say("exact.range", d.BrightnessMin, d.BrightnessMax)) : null;
        _warmth.Range = () => Selected is { } d ? (3000, 6500, d.Kelvin, _words.Say("exact.range", 3000, 6500)) : null;
        WireCord(); ReadText();
        if (_text > 1)
        {
            // Larger words open a larger window, as far as the screen allows.
            Width = Math.Max(MinWidth, Math.Min(SystemParameters.WorkArea.Width * 0.92, Width * (1 + (_text - 1) * 0.6))); Height = Math.Max(MinHeight, Math.Min(SystemParameters.WorkArea.Height * 0.92, Height * (1 + (_text - 1) * 0.6)));
        }
        _room.PaletteChanged += Skin; _room.Placed += Place; _room.Relit += PaintGlass;
        _timer = Every(Active, RefreshState); _sayTimer = Every(6000, () => Say("")); _nameTimer = Every(2500, () => { _nameTimer!.Stop(); _naming = false; PaintGlass(); });
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            _source = HwndSource.FromHwnd(handle); _source?.AddHook(WindowMessage);
            DeskFrame.Quiet(handle); Skin();
        };
        IsVisibleChanged += (_, _) => { _host.VisibilityChanged(); Watch(); };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) _host.MinimiseRequested(); Watch(); };
        Closing += (_, e) =>
        {
            if (_shutdown) return;
            e.Cancel = true;
            // Let WPF finish cancellation before the application may close this window for real.
            Dispatcher.BeginInvoke(_host.CloseRequested, DispatcherPriority.Normal);
        };
        Closed += (_, _) => { _timer.Stop(); _sayTimer.Stop(); _nameTimer.Stop(); StopFlushing(); _source?.RemoveHook(WindowMessage); };
        PreviewKeyDown += WindowKeyDown; Activated += (_, _) => ReadText();
        // A measured part only knows its new size after a layout pass, so the picture follows once it does.
        foreach (var part in new FrameworkElement[] { Desk, Message, HeaderActions, Tell }) part.SizeChanged += (_, _) => { if (_text > 1) Fit(); };
        Speak(); Skin(); RefreshState();
    }
    private DispatcherTimer Every(int milliseconds, Action action)
    {
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => action(), Dispatcher);
        timer.Stop(); return timer;
    }
    private void Register(LevelRow row, string name)
    {
        row.Slider.Name = name; RegisterName(name, row.Slider); RegisterName(name + "Value", row.Value); RegisterName(name + "Input", row.Input); RegisterName(name + "Hint", row.Hint);
        row.Value.SetResourceReference(StyleProperty, "Value"); row.Input.SetResourceReference(StyleProperty, "Field");
    }

    public void Shutdown() { _shutdown = true; _timer.Stop(); Close(); }
    public void Reveal()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
    internal RoomView Room => _room;
    internal bool Watching => _timer.IsEnabled;

    /// <summary>Nothing runs for a window nobody can see: no clock, no frames, no questions to the host.</summary>
    private bool Seen => IsVisible && WindowState != WindowState.Minimized;
    private void Watch()
    {
        bool seen = Seen;
        // A light being compared holds the schedule and the scan. Nobody is comparing in a window that is put away.
        if (!seen && _sheet == "comfort" && !_working) CloseSheet();
        Stage.Visibility = Screens.Visibility = seen ? Visibility.Visible : Visibility.Collapsed;
        if (seen && !_shutdown) { RefreshState(); _timer.Start(); } else _timer.Stop();
    }
    private IntPtr WindowMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is 0x1A or 0x15 or 0x31E && !_refreshQueued)
        {
            _refreshQueued = true;
            Dispatcher.BeginInvoke(() => { _refreshQueued = false; if (_shutdown) return; _room.SettingsChanged(); Skin(); ReadText(); }, DispatcherPriority.Background);
        }
        return IntPtr.Zero;
    }

    // ------------------------------------------------------------- asking

    private void Send(MaterialAction action, int value = 0, string? key = null)
    {
        if (_snapshot == null || _shutdown) return;
        _host.Execute(action, key ?? _snapshot.SelectedKey, _snapshot.Generation, value);
        RefreshState();
    }
    /// <summary>
    /// While a hand is moving, only the newest wish is kept and it leaves once a frame. The last one
    /// always leaves, and a wish that is already in force is not sent again.
    /// </summary>
    private void Ask(MaterialAction action, int value, bool live, string? key = null, int? generation = null)
    {
        if (_snapshot == null || _shutdown) return;
        var wish = (action, key ?? _snapshot.SelectedKey, generation ?? _snapshot.Generation);
        if (!live) { _wishes.Remove(wish); Grant(wish, value); return; }
        _wishes[wish] = value;
        if (_flushing) return;
        _flushing = true; CompositionTarget.Rendering += Flush;
    }
    /// <summary>A slider belongs to the screen it was taken for until the hand lets go, even if another one is selected meanwhile.</summary>
    private void Hold(LevelRow row, MaterialAction action)
    {
        (string? Key, int? Generation) held = default;
        row.Slider.GotMouseCapture += (_, _) => held = (_snapshot?.SelectedKey, _snapshot?.Generation);
        row.Asked = (value, live) =>
        {
            var (key, generation) = held; if (!live) held = default;
            if (action == MaterialAction.Warmth) _warming = live ? key ?? Selected?.Key : null;
            Ask(action, value, live, key, generation);
        };
    }
    private void Flush(object? sender, EventArgs e)
    {
        StopFlushing();
        foreach (var (wish, value) in _wishes.ToArray()) { _wishes.Remove(wish); Grant(wish, value); }
    }
    private void StopFlushing() { if (!_flushing) return; _flushing = false; CompositionTarget.Rendering -= Flush; }
    private void Grant((MaterialAction Action, string Key, int Generation) wish, int value)
    {
        if (_snapshot is not { } s || s.Generation != wish.Generation) return;
        var d = s.Displays.FirstOrDefault(d => d.Key == wish.Key);
        bool same = wish.Action switch
        {
            MaterialAction.Brightness => d != null && d.Brightness == value && d.Answer != MaterialAnswer.Unanswered,
            MaterialAction.Contrast => d != null && d.Contrast == value && !d.Unsure.Contains("contrast"),
            MaterialAction.Warmth => d != null && d.Kelvin == value && !d.Unsure.Contains("warmth"),
            _ => false,
        };
        if (!same) Send(wish.Action, value, wish.Key); else PaintGlass();
    }

    // ------------------------------------------------------------- one snapshot in

    public void RefreshState()
    {
        if (_shutdown) return;
        var state = _host.Capture(); var previous = _snapshot;
        // During a scan the host has nothing to show. The desk keeps its known shape, dark, until the answers arrive.
        if (state.Displays.Count > 0) _known = state.Displays; else if (state.Reading) state = state with { Displays = _known };
        bool late = Late(state);
        if (previous != null && !late && Same(previous, state)) { Pace(state); return; }
        _snapshot = state;
        if (state.Language != _words.Language) Speak();
        if (previous == null || previous.SelectedKey != state.SelectedKey || previous.Generation != state.Generation) { _brightness.Close(false); _warmth.Close(false); }
        if (previous != null && _sheet != null && !Keeps(_sheet) && (previous.Generation != state.Generation || _sheet == "more" && previous.SelectedKey != state.SelectedKey)) { _dirty = null; CloseSheet(); }
        if (_promise is { } p)
        {
            // Said once the saved state shows it, and dropped when the host refused.
            if (p.Kept(state)) { _promise = null; Say(p.Words); } else if (state.Warning && !state.SavePending || state.Generation != p.Generation) _promise = null;
        }
        if (_wasNight && !state.NightActive && !state.Warning) Say(_words["ended"]);
        _wasNight = state.NightActive;
        // The host speaks English and reports every request. Only its warnings are worth interrupting for, and only
        // when the picture is not already saying the same thing in the reader's own language.
        var quiet = state.Displays.FirstOrDefault(d => d.Answer == MaterialAnswer.Unanswered && d.Key != state.SelectedKey);
        string warning = !state.Warning ? "" : state.Note.Length > 0 ? Told(state) : quiet != null ? quiet.Name + ": " + Unanswered(quiet) : "";
        if (warning != _hostWarning) { _hostWarning = warning; if (!_sayTimer.IsEnabled) Message.Text = warning; }
        Rebuild(); _room.Show(Scene(state)); Paint(); Pace(state);
        if (previous != null && (previous.SelectedKey != state.SelectedKey || previous.Generation != state.Generation) && (_brightness.Slider.IsMouseCaptureWithin || _warmth.Slider.IsMouseCaptureWithin))
        {
            // Another screen is under the sliders now. The hand ends where it was, for the screen it was moving.
            Mouse.Capture(null); PaintLevels();
        }
    }
    /// <summary>The host's warning in the reader's language. A value that is itself a word starts with @.</summary>
    private string Told(MaterialSnapshot s) => !Words.All.ContainsKey(s.Note) ? s.Status : _words.Say(s.Note, [.. s.NoteValues.Split('\n').Select(v => v.StartsWith('@') ? _words[v[1..]] : v)]);
    private void Pace(MaterialSnapshot s)
    {
        bool busy = s.Reading || s.SavePending || _sheet != null || s.Displays.Any(Open);
        var wanted = TimeSpan.FromMilliseconds(busy ? Active : Resting);
        if (_timer.Interval != wanted) _timer.Interval = wanted;
    }
    private static bool Same(MaterialSnapshot a, MaterialSnapshot b) => a.Displays.SequenceEqual(b.Displays) && a.Schedule.SequenceEqual(b.Schedule) && a.LevelNits.SequenceEqual(b.LevelNits) &&
        (a with { Displays = b.Displays, Schedule = b.Schedule, LevelNits = b.LevelNits }) == b;

    /// <summary>Asked for something, and nobody has heard the end of it yet.</summary>
    private static bool Open(MaterialDisplay d) => d.Answer is MaterialAnswer.Queued or MaterialAnswer.Asked or MaterialAnswer.Unconfirmed;
    private string Wait(MaterialDisplay d) => d.Answer == MaterialAnswer.Queued ? _words.Say("turn", d.AskedPercent, d.BehindName) : _words.Say("waiting", d.AskedPercent);
    private readonly HashSet<string> _waiting = [];
    /// <summary>A screen that has kept us waiting for a while is drawn as waiting. One that waits for its turn only says so. True when that changed.</summary>
    private bool Late(MaterialSnapshot s)
    {
        bool changed = false; long now = Stopwatch.GetTimestamp();
        foreach (var d in s.Displays)
        {
            bool open = Open(d), queued = d.Answer == MaterialAnswer.Queued;
            if (!open) _asked.Remove(d.Key);
            else if (!_asked.TryGetValue(d.Key, out var was) || was.Asked != d.AskedPercent || was.Queued != queued) _asked[d.Key] = (d.AskedPercent, queued, now);
            bool waiting = open && Stopwatch.GetElapsedTime(_asked[d.Key].Since, now).TotalSeconds > 1.2;
            changed |= waiting ? _waiting.Add(d.Key) : _waiting.Remove(d.Key);
        }
        return changed;
    }

    internal static double? NitsOf(MaterialDisplay d) => d.BrightnessSupported ? d.NitsAt(d.ShownPercent) : null;
    private RoomScene Scene(MaterialSnapshot s) => new([.. s.Displays.Select(d => new RoomScreen(d.Key, d.Bounds, NitsOf(d), d.Kelvin, d.Blanked, _waiting.Contains(d.Key) && d.Answer != MaterialAnswer.Queued, d.Answer == MaterialAnswer.Unanswered))],
        s.Moment, s.Reading, s.NightActive, s.NightActive ? s.WorkKey : null, s.NightActive ? s.WorkKey : s.SelectedKey, _pulling ? null : s.Glare?.Key, s.Glare?.Ratio ?? 0, s.Moths, s.Room);

    private void Rebuild()
    {
        var displays = _snapshot!.Displays;
        if (displays.Select(d => d.Key).SequenceEqual(_panes.Keys)) return;
        string? focused = _panes.FirstOrDefault(p => p.Value.IsKeyboardFocused).Key;
        _glasses.Children.Clear(); _panes.Clear();
        foreach (var d in displays)
        {
            var pane = new GlassPane { Key = d.Key, Cursor = Cursors.SizeAll, Head = (FontFamily)Resources["Head"], Body = FontFamily };
            WirePane(pane); _panes[d.Key] = pane; _glasses.Children.Add(pane);
        }
        if (focused != null && _panes.TryGetValue(focused, out var back)) back.Focus();
    }

    // ------------------------------------------------------------- a hand on the glass

    private MaterialDisplay? Find(string key) => _snapshot?.Displays.FirstOrDefault(d => d.Key == key);
    private bool Ready => _snapshot is { Reading: false };
    private static int Raw(MaterialDisplay d, double percent) => (int)Math.Round(d.BrightnessMin + (d.BrightnessMax - d.BrightnessMin) * Ink.Clamp(percent, 0, 100) / 100);
    private void WirePane(GlassPane pane)
    {
        double kelvin = 6500; bool sideways = false;
        pane.Taken = p =>
        {
            if (!Ready) return;
            if (_snapshot!.SelectedKey != p.Key) Send(MaterialAction.SelectDisplay, key: p.Key);
            if (Find(p.Key) is { } d) { _paneFrom = d.AskedPercent; kelvin = d.Kelvin; }
            sideways = false;
        };
        pane.Dragged = (p, axis, by) =>
        {
            if (!Ready || Find(p.Key) is not { Blanked: false } d) return;
            if (axis == 'y') { if (d.BrightnessSupported) Ask(MaterialAction.Brightness, Raw(d, _paneFrom + by / 2.1), true, p.Key); }
            else { sideways = true; _warming = p.Key; Ask(MaterialAction.Warmth, (int)Math.Clamp(Math.Round((kelvin - by * 14) / 50) * 50, 3000, 6500), true, p.Key); }
        };
        pane.Released = (p, moved) =>
        {
            foreach (var (wish, value) in _wishes.Where(w => w.Key.Key == p.Key).ToArray()) { _wishes.Remove(wish); Grant(wish, value); }
            if (sideways) { _warming = null; PaintGlass(); }
            if (!moved && Ready && Find(p.Key) is { Blanked: true } && !_snapshot!.NightActive) Send(MaterialAction.Blank, key: p.Key);
        };
        pane.Moved = v => { if (Find(pane.Key) is { BrightnessSupported: true, Blanked: false } d) Ask(MaterialAction.Brightness, Raw(d, v), false, pane.Key); };
        pane.Pressed = () => { if (!Ready) return; Send(MaterialAction.SelectDisplay, key: pane.Key); };
        pane.GotKeyboardFocus += (_, _) => { if (Ready && _snapshot!.SelectedKey != pane.Key) Send(MaterialAction.SelectDisplay, key: pane.Key); PaintGlass(); };
        pane.KeyDown += (_, e) =>
        {
            if (!Ready || Find(pane.Key) is not { } d || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;
            int n = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
            if (d.Blanked)
            {
                if (e.Key is Key.Enter or Key.Space && !_snapshot!.NightActive) { Send(MaterialAction.Blank, key: pane.Key); e.Handled = true; }
                return;
            }
            int step = Math.Max(1, (int)Math.Round((d.BrightnessMax - d.BrightnessMin) * n / 100.0));
            switch (e.Key)
            {
                case Key.Up or Key.Down: if (d.BrightnessSupported) Ask(MaterialAction.Brightness, Math.Clamp(d.Brightness + (e.Key == Key.Up ? step : -step), d.BrightnessMin, d.BrightnessMax), false, pane.Key); break;
                case Key.Left or Key.Right: Ask(MaterialAction.Warmth, Math.Clamp(d.Kelvin + (e.Key == Key.Left ? 50 : -50) * n, 3000, 6500), false, pane.Key); break;
                case Key.Enter or Key.F2: Send(MaterialAction.SelectDisplay, key: pane.Key); (d.BrightnessSupported ? _brightness : _warmth).Open(); break;
                default: return;
            }
            e.Handled = true;
        };
    }

    // ------------------------------------------------------------- a hand on the cord

    private static double Snap(double late) { foreach (double stop in new[] { 0, 0.5, 1 }) if (Math.Abs(late - stop) < 0.035) return stop; return late; }
    private bool Armed => _pulling && _snapshot is { NightActive: false, NightAvailable: true } && _cordY > _room.Layout.CordArmed;
    private bool PastNight => _cordY > _room.Layout.CordNight + 0.5;
    private void WireCord()
    {
        _cord.Cursor = Cursors.SizeNS;
        _cord.Taken = at =>
        {
            if (!Ready || _snapshot!.Displays.Count == 0) return;
            _pulling = true; _lastMoment = -1; _cordY = _snapshot.NightActive ? _room.Layout.CordSaver : _room.Layout.CordAt(_snapshot.Moment);
            _grabY = at.Y - _cordY; _room.Hold(_cordY); Send(MaterialAction.CordTaken); Paint();
        };
        _cord.Pulled = at =>
        {
            if (!_pulling || !Ready) return;
            var c = _room.Layout; double y = at.Y - _grabY;
            // Past Night the cord gives more reluctantly: that stretch does something else.
            if (y > c.CordNight) y = c.CordNight + (y - c.CordNight) * 0.62;
            _cordY = Ink.Clamp(y, c.CordDay, c.CordSaver);
            _room.Hold(_cordY, at.X - c.CordX);
            if (_snapshot!.NightActive) { if (_cordY < c.CordSaver - 24) { Send(MaterialAction.NightSaver); Send(MaterialAction.CordTaken); } else return; }
            // The stretch past Night asks nothing of the screens. What it means is decided when the hand lets go.
            if (!PastNight) Pull(Snap((_cordY - c.CordDay) / (c.CordNight - c.CordDay)), true);
            PaintTags();
        };
        _cord.LetGo = () =>
        {
            if (!_pulling) return;
            bool saver = Armed, night = !saver && PastNight && _snapshot is { NightActive: false }; _pulling = false;
            foreach (var (wish, value) in _wishes.Where(w => w.Key.Action == MaterialAction.Moment).ToArray()) { _wishes.Remove(wish); _lastMoment = -1; if (!saver && !night) Grant(wish, value); }
            if (night && _lastMoment != 1000) Pull(1, false);
            _room.Hold(null);
            // 1: reached by a pull, so the way back is the light from before it.
            if (saver) Send(MaterialAction.NightSaver, 1); else RefreshState();
            _room.Show(Scene(_snapshot!)); Paint();
        };
        _cord.Moved = v => { LeaveNight(); Pull(Ink.Clamp(v / 100), false); };
        _cord.IsKeyboardFocusedChanged += (_, _) => { _room.CordFocused = _cord.IsKeyboardFocused; _room.Touch(); };
        _cord.KeyDown += (_, e) =>
        {
            if (!Ready || _snapshot!.Displays.Count == 0 || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;
            double late = _snapshot.Moment, step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.02; double[] stops = [0, 0.5, 1];
            double? to = e.Key switch
            {
                Key.Down or Key.Right => late + step, Key.Up or Key.Left => late - step, Key.Home => 0, Key.End => 1,
                Key.PageDown => stops.Where(s => s > late + 0.01).DefaultIfEmpty(1).First(), Key.PageUp => stops.Where(s => s < late - 0.01).DefaultIfEmpty(0).Last(), _ => null,
            };
            if (to == null) return;
            e.Handled = true; LeaveNight(); Pull(Ink.Clamp(to.Value), false);
        };
    }
    private void LeaveNight() { if (_snapshot is { NightActive: true }) Send(MaterialAction.NightSaver); }
    private void Pull(double late, bool live)
    {
        int moment = (int)Math.Round(late * 1000);
        if (live && moment == _lastMoment) return;
        _lastMoment = moment; Ask(MaterialAction.Moment, moment, live, "");
    }

    // ------------------------------------------------------------- painting

    private void Skin()
    {
        var p = _room.Palette;
        // Styles freeze their brushes, so a new colour is a new resource. These change over once or twice in a pull, not every frame.
        void Set(string name, Color colour) { if (_inks[name].Color != colour) Resources[name] = _inks[name] = Ink.Brush(colour); }
        if (ContrastTheme.On)
        {
            foreach (string name in new[] { "Ink", "DeskInk", "WellInk", "BezelInk", "Rim" }) Set(name, ContrastTheme.Now.Text);
            foreach (string name in new[] { "Desk", "Well", "Bezel" }) Set(name, ContrastTheme.Now.Ground);
            Set("Sun", ContrastTheme.Now.Mark); Set("SunInk", ContrastTheme.Now.MarkInk);
        }
        else
        {
            Set("Ink", p.Text); Set("DeskInk", p.DeskInk); Set("Desk", p.Desk); Set("Well", p.Paper); Set("WellInk", p.PaperInk);
            Set("Bezel", p.Dark > 0.5 ? p.PaperInk : Ink.Hex("#2B1238")); Set("BezelInk", Ink.Hex("#FFF1DC"));
            Set("Sun", Ink.Hex("#FFC23D")); Set("SunInk", Ink.Hex("#2B1238")); Set("Rim", Colors.Transparent);
        }
        var rim = new Thickness(ContrastTheme.On ? 2 : 0);
        if (!Equals(Resources["RimWidth"], rim)) Resources["RimWidth"] = rim;
        if (_source != null) DeskFrame.Colour(_source.Handle, ContrastTheme.On ? null : p.Wall, p.Text);
        if (_snapshot != null) { PaintLevels(); PaintClock(); }
    }

    private void Paint()
    {
        if (_snapshot == null) return;
        PaintGlass(); PaintTags(); PaintClock(); PaintDesk(); PaintSheet();
        if (_text > 1) Fit();
    }

    private void PaintGlass()
    {
        if (_snapshot is not { } s) return;
        bool plain = _room.Plain;
        foreach (var d in s.Displays)
        {
            if (!_panes.TryGetValue(d.Key, out var pane)) continue;
            var glass = _room.GlassOf(d.Key);
            // The numeral uses whichever ink reads better on this exact light.
            Color dark = Ink.Hex("#2B1238"), light = Ink.Hex("#FFF1DC"), ink = plain ? ContrastTheme.Now.Text : Ink.Contrast(glass, dark) >= Ink.Contrast(glass, light) ? dark : light;
            bool unknown = !d.BrightnessSupported && !d.Blanked, asked = Open(d);
            string big = "", unit = "", small = d.Name; bool words = false;
            if (s.Reading) small = "";
            else if (_naming) { big = d.Name; small = ""; words = true; }
            else if (d.Blanked) { }
            else if (_warming == d.Key) { big = _words.Kelvin(d.Kelvin); words = true; }
            else if (!unknown) { big = d.ShownPercent.ToString(System.Globalization.CultureInfo.InvariantCulture); unit = "%"; }
            pane.Face = new(big, unit, small, asked && !words, words, (unknown || plain && d.Blanked) && !words && !s.Reading, unknown && !plain ? (words ? dark : ink) : ink, plain ? ink : light, plain ? ContrastTheme.Now.Ground : _room.Palette.Dark > 0.5 ? dark : _room.Palette.Bezel);
            pane.IsEnabled = !s.Reading; pane.TextScale = _text;
            string said = d.Blanked ? _words["dark"] : !d.BrightnessSupported ? _words["unknown"] : d.Answer == MaterialAnswer.Unanswered ? Unanswered(d)
                : asked ? Wait(d) : $"{d.ShownPercent}%, {_words["warmth"]} {_words.Kelvin(d.Kelvin)}";
            pane.Tell($"{d.Name}, {_words["brightness"]}", said, 0, 100, d.ShownPercent);
            pane.Help = _words.Where(d, s.Displays) + (d.Blanked ? "" : (_words.Language == "en" ? ". " : "。") + _words[d.BrightnessSupported ? "pane.help" : "pane.help.warmth"]);
        }
    }
    /// <summary>A display that answered with another value is quoted. One that said nothing is not.</summary>
    private string Unanswered(MaterialDisplay d) => d.HeardPercent is not int heard || heard == d.AskedPercent ? _words.Say("silent", d.AskedPercent)
        : d.Disagrees ? _words.Say("stubborn", d.AskedPercent, heard) : _words.Say("silent", d.AskedPercent) + " " + _words.Say("heard", heard);

    private string Mood(double late)
    {
        string day = _words["Day"], evening = _words["Evening"], night = _words["Night"];
        return late < 0.01 ? day : Math.Abs(late - 0.5) < 0.01 ? evening : late > 0.99 ? night : late < 0.5 ? _words.Say("between", day, evening) : _words.Say("between", evening, night);
    }
    private void PaintTags()
    {
        if (_snapshot is not { } s) return;
        bool ready = !s.Reading && s.Displays.Count > 0, armed = Armed;
        _cord.IsEnabled = ready; _cord.Visibility = s.Displays.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _cord.Tell(_words["cord"], s.NightActive ? _words["saver"] : _words.Say("cord.value", Mood(s.Moment), s.MomentNits), 0, 100, Math.Round(s.Moment * 100));
        Canvas.SetTop(_cord, (_pulling ? _cordY : s.NightActive ? _room.Layout.CordSaver : _room.Layout.CordAt(s.Moment)) - 38);
        void Tag(Button tag, bool on, bool hot = false)
        {
            tag.Visibility = s.Displays.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            tag.SetResourceReference(BackgroundProperty, hot ? "Sun" : on ? _room.Plain ? "Sun" : "Well" : "Bezel");
            tag.SetResourceReference(ForegroundProperty, hot ? "SunInk" : on ? _room.Plain ? "SunInk" : "WellInk" : "BezelInk");
            AutomationProperties.SetItemStatus(tag, on ? _words["on"] : "");
        }
        Tag(DayButton, !s.NightActive && s.Moment == 0); Tag(EveningButton, !s.NightActive && s.Moment == 0.5); Tag(ReadingButton, !s.NightActive && s.Moment == 1); Tag(NightButton, s.NightActive, armed);
        DayButton.IsEnabled = EveningButton.IsEnabled = ReadingButton.IsEnabled = ready;
        NightButton.IsEnabled = s.NightAvailable;
        for (int i = 0; i < 3; i++)
            Help(new[] { DayButton, EveningButton, ReadingButton }[i], _words.Language == "en" ? new[] { s.DayHelp, s.EveningHelp, s.NightHelp }[i]
                : s.LevelNits.Count == 3 ? _words.Say("cord.value", _words[new[] { "Day", "Evening", "Night" }[i]], s.LevelNits[i]) : "");
        string keep = s.Displays.FirstOrDefault(d => d.Key == s.WorkKey)?.Name ?? "";
        Help(NightButton, _words["cord.help"] + (keep.Length > 0 ? "\n" + _words.Say("lit", keep) + $" {s.NightBrightnessPercent}%. " + _words["saver.minimum"] : ""));
        if (armed) Say(_words.Say("arm", keep)); else if (_pulling && Message.Text == _words.Say("arm", keep)) Say("");

        var glare = _pulling || !ready || s.NightActive ? null : s.Glare;
        Tell.Visibility = glare == null ? Visibility.Collapsed : Visibility.Visible;
        if (glare == null) return;
        TellText.Text = _words[glare.Guess ? "glare.guess" : "glare"]; ShooButton.Content = _words[glare.Guess ? "shoo.try" : s.Moths ? "shoo" : "even"];
        PlaceTell(glare.Key);
    }
    private static void Help(Button button, string text)
    {
        if (AutomationProperties.GetHelpText(button) == text) return;
        button.ToolTip = text.Length == 0 ? null : new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 * TextSize.Read(), FontSize = TextSize.Of(14, TextSize.Read()) };
        AutomationProperties.SetHelpText(button, text);
    }

    private void PaintClock()
    {
        if (_snapshot is not { } s) return;
        ClockText.Text = s.ScheduleOn ? _words.Say("until", _words[s.NextMode.Length > 0 ? s.NextMode : "Day"], Words.Clock(s.NextMinute)) : _words["unscheduled"];
        AutomationProperties.SetName(ClockButton, _words["schedule"] + ", " + ClockText.Text);
        _dial.Show(s.Schedule, s.NowMinute, _inks["Ink"].Color);
        MineButton.Visibility = s.AwayFromOwnLevels && !s.NightActive && !s.Reading && s.Displays.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        IdentifyButton.IsEnabled = !s.Reading && s.Displays.Count > 0;
        ClockButton.IsEnabled = s.Displays.Count > 0 || !s.Reading;
        FitHeader();
    }

    private void PaintDesk()
    {
        var s = _snapshot!; var d = Selected;
        string? title = null, text = "", first = null, second = null, third = _words["more"]; bool sun = true;
        if (s.Reading) { title = _words["busy"]; text = _words["busy.why"]; third = null; }
        else if (d == null) { title = _words[s.Moths ? "empty" : "empty.plain"]; text = _words["empty.why"]; first = _words["look"]; sun = false; second = _words["check"]; third = null; }
        else if (s.NightActive)
        {
            var kept = s.Displays.FirstOrDefault(m => m.Key == s.WorkKey); var gone = s.Displays.Where(m => m.Blanked && m.Key != s.WorkKey).Select(m => m.Name).ToArray();
            title = _words.Say("lit", kept?.Name ?? d.Name); text = gone.Length > 0 ? _words.Say("lit.why", _words.List(gone)) : _words["lit.alone"]; first = _words["end"]; third = null;
        }
        else if (d.Blanked) { title = d.Name; text = _words["dark"] + " " + _words["dark.why"]; first = _words["wake"]; }
        else
        {
            bool away = d.Remembered && (d.RememberedPercent is int p && p != d.ShownPercent || d.RememberedKelvin != d.Kelvin);
            first = d.BeforeShooPercent is int was ? _words.Say("shoo.undo", was) : d.BeforeShooKelvin != null ? _words["shoo.undo.warm"] : away ? _words.Say("back", d.RememberedPercent is int q ? q + "%" : _words.Kelvin(d.RememberedKelvin)) : _words["remember"]; sun = away || d.BeforeShooPercent != null || d.BeforeShooKelvin != null; second = _words["black"];
        }
        Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        Wide.Visibility = Show(title != null); Who.Visibility = Levels.Visibility = Show(title == null);
        if (WideTitle.Text != (title ?? "")) { WideTitle.Text = title ?? ""; if (title != null) UIElementAutomationPeer.FromElement(WideTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged); }
         WideText.Text = text;
        void Set(Button button, string? label) { button.Visibility = Show(label != null); if (label != null && !Equals((button.Content as TextBlock)?.Text, label)) button.Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }; if (label != null) AutomationProperties.SetName(button, label); }
        Set(FirstButton, first); Set(BlankButton, second); Set(MoreButton, third);
        FirstButton.SetResourceReference(StyleProperty, sun ? "SunFill" : "Fill");
        if (d == null || title != null) { DisplayName.Text = d?.Name ?? ""; return; }
        DisplayName.Text = d.Name; DisplayName.ToolTip = d.Name;
        if (!_room.Layout.Compact) DisplayName.FontSize = d.Name.Sum(c => c > 0x2E7F ? 2 : 1) > 26 ? F(21) : F(32); DisplayInfo.Text = _words.Where(d, s.Displays);
        _brightness.Visibility = Show(d.BrightnessSupported); Unknown.Visibility = Show(!d.BrightnessSupported); Unknown.Text = _words["unknown"];
        PaintLevels();
        // Exactly one thing below the sliders: a problem if there is one, otherwise the plain fact about warmth.
        bool silent = d.Answer == MaterialAnswer.Unanswered, waiting = _waiting.Contains(d.Key);
        string notice = silent ? Unanswered(d)
            : waiting ? Wait(d) : d.Unsure.Length > 0 ? _words.Say("unsure", string.Join(_words["comma"], d.Unsure.Split(',').Select(w => _words[w]))) : "";
        Notice.Visibility = Show(notice.Length > 0); WarmthNote.Visibility = Show(notice.Length == 0);
        if (NoticeText.Text != notice) { NoticeText.Text = notice; if (notice.Length > 0) UIElementAutomationPeer.FromElement(NoticeText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged); }
        RetryButton.Visibility = CheckButton.Visibility = Show(!waiting || silent);
        RetryButton.Content = _words[silent ? "retry" : "dismiss"]; CheckButton.Content = _words["check"];
    }

    private void PaintLevels()
    {
        if (_snapshot is not { } s || Selected is not { } d) return;
        bool plain = _room.Plain, ready = !s.Reading; var p = _room.Palette;
        Brush well = _inks["Well"], thumb = well;
        Brush track = plain ? well : _brightness.Slider.Background;
        string drawn = $"{p.Wall}{p.Exposure}{d.FloorNits}{d.PeakNits}{d.Kelvin}{plain}";
        if (!plain && _trackDrawn != drawn)
        {
            // Under the thumb lies the light this screen would give, on this wall.
            _trackDrawn = drawn; double warm = RoomPalette.Warmth(d.Kelvin);
            var stops = new GradientStopCollection { new(p.Wall, 0) };
            foreach (int at in new[] { 8, 16, 28, 42, 58, 75, 100 }) stops.Add(new(p.Glass(p.Strength(d.NitsAt(at)), warm), at / 100.0));
            track = new LinearGradientBrush(stops, 0); track.Freeze();
        }
        if (!plain) thumb = Ink.Brush(_room.GlassOf(d.Key));
        _brightness.Sync(d.BrightnessMin, d.BrightnessMax, Raw(d, d.ShownPercent), d.BrightnessSupported ? d.ShownPercent + "%" : "", ready && d.BrightnessSupported && !d.Blanked, track, thumb);
        _warmth.Sync(0, 3500, 6500 - d.Kelvin, _words.Kelvin(d.Kelvin), ready, plain ? well : WarmTrack, plain ? well : Ink.Brush(Ink.Mix(Colors.White, Ink.Hex("#FFA24D"), (6500 - d.Kelvin) / 3500.0)));
    }
    private static readonly Brush WarmTrack = Frozen(new LinearGradientBrush([new(Colors.White, 0), new(Ink.Hex("#FFF0D6"), 0.25), new(Ink.Hex("#FFDCA6"), 0.5), new(Ink.Hex("#FFC277"), 0.75), new(Ink.Hex("#FFA24D"), 1)], 0));
    private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }

    // ------------------------------------------------------------- the size of the words

    private double _text = 1;
    /// <summary>A size from the drawing, at the text size this person set in Windows.</summary>
    private double F(double size) => TextSize.Of(size, _text);
    internal void ReadText()
    {
        double text = TextSize.Read();
        if (text == _text && Resources.Contains("T15")) return;
        _text = text; FontSize = F(16); _brightness.Hint.FontSize = _warmth.Hint.FontSize = F(15);
        foreach (int size in new[] { 15, 17, 18, 22, 25, 32 }) Resources["T" + size] = F(size);
        DialHost.Width = DialHost.Height = 36 * Math.Min(text, 1.4);
        if (_snapshot == null) return;
        Place(); if (_sheet != null && !_working) Compose(); Paint();
    }

    /// <summary>
    /// At the ordinary size the desk is drawn as designed. With larger words, the words are measured first and
    /// the picture takes what is left; when nothing is left, the window scrolls.
    /// </summary>
    private void Fit()
    {
        var l = _room.Layout;
        if (_text <= 1) { Desk.Height = 198; Desk.Margin = Desk.Margin with { Bottom = 0 }; Desktop.MinHeight = 0; _room.Fit(1, 208, 56, 0, 0); return; }
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity); double widest = 0;
        foreach (var tag in new[] { DayButton, EveningButton, ReadingButton, NightButton }) { tag.MaxWidth = double.PositiveInfinity; tag.Measure(free); widest = Math.Max(widest, tag.DesiredSize.Width); }
        double side = Math.Min(l.Width * 0.46, Math.Ceiling(widest) + 42), head = Math.Max(56, Math.Ceiling(Header.Margin.Top + HeaderActions.DesiredSize.Height + 8));
        Message.Measure(new(Math.Max(100, l.Width), double.PositiveInfinity));
        double said = Math.Ceiling(Math.Max(F(22) + Message.Margin.Bottom, Message.DesiredSize.Height)) + 4;
        Desk.Height = double.NaN; Desk.Margin = Desk.Margin with { Bottom = said };
        Desk.Measure(new(Math.Max(200, l.Width), double.PositiveInfinity));
        _room.Fit(_text, Math.Ceiling(Desk.DesiredSize.Height) + 10, head, side, Tell.Visibility == Visibility.Visible ? Math.Ceiling(Tell.DesiredSize.Height) - 8 : 0);
        Desktop.MinHeight = _room.Layout.Least;
    }

    // ------------------------------------------------------------- where everything stands

    private void Place()
    {
        var l = _room.Layout; bool compact = l.Compact, stacked = l.Stacked; double edge = compact ? 30 : 48;
        foreach (var (key, pane) in _panes)
        {
            if (_room.RectOf(key) is not { } r) continue;
            double frame = Math.Min(7, Math.Min(r.Width, r.Height) * 0.05); r.Inflate(-frame, -frame);
            Canvas.SetLeft(pane, r.X); Canvas.SetTop(pane, r.Y); pane.Width = r.Width; pane.Height = r.Height;
        }
        Canvas.SetLeft(_cord, l.CordX - 28);
        double left = l.CordX + 30, room = l.Width - left - 6;
        foreach (var (tag, y) in new[] { (DayButton, l.CordDay), (EveningButton, l.CordAt(0.5)), (ReadingButton, l.CordNight), (NightButton, l.CordSaver) })
        {
            tag.MaxWidth = room; tag.FontSize = F(compact ? 15 : 16); tag.MinHeight = 36 * _text; tag.Padding = compact ? new(10, 0, 9, 0) : new(15, 0, 13, 0); tag.MinWidth = compact ? 66 : 78;
            Canvas.SetLeft(tag, left); Canvas.SetTop(tag, y - 18 * _text);
        }
        Header.Margin = new(compact ? 30 : 44, compact ? 6 : 24, l.Width - l.CordX + (compact ? 16 : 32), 0);
        Desk.Margin = new(edge, 0, edge, 0); Message.Margin = new(edge, 0, edge, compact ? 5 : 9);
        // Narrow: the name moves above the sliders instead of beside them.
        // Very large words in a small window: the buttons move below the sliders too.
        WhoColumn.Width = new(compact ? 0 : 252 * _text); SideColumn.Width = new(stacked ? 0 : (compact ? 184 : 210) * _text);
        Grid.SetColumnSpan(Who, compact ? 2 : 1); Grid.SetRowSpan(Who, compact ? 1 : 2); Grid.SetRow(Levels, compact ? 1 : 0); Grid.SetRowSpan(Levels, compact ? 1 : 2);
        Grid.SetRow(Side, stacked ? 2 : 0); Grid.SetColumn(Side, stacked ? 0 : 2); Grid.SetColumnSpan(Side, stacked ? 3 : 1); Grid.SetRowSpan(Side, stacked ? 1 : 2); Side.Margin = new(0, stacked ? 10 : 0, 0, 0);
        LevelsRow.Height = stacked ? GridLength.Auto : new(1, GridUnitType.Star);
        DisplayName.FontSize = F(compact ? 22 : 32); DisplayName.MaxHeight = Math.Max(92, F(32) * 2.9); WideTitle.MaxHeight = Math.Max(80, F(32) * 2.6); WideText.MaxWidth = 620 * _text;
        DisplayName.TextWrapping = compact && _text <= 1 ? TextWrapping.NoWrap : TextWrapping.Wrap; Message.TextWrapping = _text > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap; DisplayInfo.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Who.Margin = new(0, 0, compact ? 20 : 24, 0); Levels.Margin = Wide.Margin = new(0, 0, stacked ? 0 : compact ? 18 : 30, 0);
        WideTitle.FontSize = F(compact ? 25 : 32); WideText.FontSize = F(compact ? 16 : 18);
        foreach (var row in new[] { _brightness, _warmth }) { row.ColumnDefinitions[0].Width = new((compact ? 88 : 96) * _text); row.ColumnDefinitions[2].Width = new((compact ? 88 : 104) * (1 + (_text - 1) * 0.7)); }
        foreach (var button in new[] { FirstButton, BlankButton, MoreButton }) { button.Margin = new(0, 0, 0, compact ? 5 : 7); button.FontSize = F(compact ? 15 : 16); button.Padding = new(compact ? 4 : 13, 4, compact ? 4 : 13, 4); }
        FitSheet();
        FitHeader(); Fit(); PaintGlass(); PaintTags();
    }
    private void PlaceTell(string key)
    {
        if (_room.RectOf(key) is not { } r) return;
        var l = _room.Layout; double most = l.CordX - 40;
        bool under = _text > 1.2;
        TellBody.Orientation = under ? Orientation.Vertical : Orientation.Horizontal; Tell.Padding = under ? new(16, 8, 16, 6) : new(16, 3, 4, 3); ShooButton.Margin = new(under ? 0 : 12, 0, 2, 0);
        TellText.MaxWidth = TellActions.MaxWidth = under ? Math.Max(120, Math.Min(430 * _text, most - 34)) : Math.Max(120, Math.Min(430, most - 230));
        if (!under) TellActions.MaxWidth = double.PositiveInfinity;
        Tell.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        double w = Tell.DesiredSize.Width, h = Tell.DesiredSize.Height;
        double x = Ink.Clamp(r.X + r.Width / 2 - w / 2, 14, Math.Max(14, most - w + 14));
        // Above every screen it would otherwise lie across, so no numeral disappears behind it.
        double top = _snapshot!.Displays.Select(d => _room.RectOf(d.Key)).OfType<Rect>().Where(o => o.Right > x && o.Left < x + w && o.Top < r.Bottom && o.Bottom > r.Y - h - 16).Select(o => o.Y).Append(r.Y).Min();
        Canvas.SetLeft(Tell, x); Canvas.SetTop(Tell, Math.Max(_text > 1 ? l.Head : l.Compact ? 54 : 74, top - h - 16));
    }
    /// <summary>When the row gets tight the app's name leaves first, then the words beside the dial. The buttons stay.</summary>
    private void FitHeader()
    {
        double room = _room.Layout.CordX - Header.Margin.Left - 16; if (room <= 0) return;
        foreach (var button in HeaderActions.Children.OfType<Button>()) { button.Padding = new(_room.Layout.Compact ? 8 : 13, 4, _room.Layout.Compact ? 8 : 13, 4); button.FontSize = F(_room.Layout.Compact ? 15 : 16); }
        HeaderActions.MaxWidth = double.PositiveInfinity;
        ClockText.Visibility = Visibility.Visible;
        double Wide() { HeaderActions.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); return HeaderActions.DesiredSize.Width; }
        double actions = Wide();
        BrandName.Visibility = actions + 160 * _text <= room ? Visibility.Visible : Visibility.Collapsed;
        if (actions > room) ClockText.Visibility = Visibility.Collapsed;
        if (_text > 1) { HeaderActions.MaxWidth = room; HeaderActions.Measure(new(room, double.PositiveInfinity)); }
    }

    // ------------------------------------------------------------- words

    private void Speak()
    {
        _words = new(_snapshot?.Language ?? "en");
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(_words.Language);
        Resources["Head"] = DeskType.Head(_words.Language); Resources["Body"] = FontFamily = DeskType.Body(_words.Language);
        foreach (var pane in _panes.Values) { pane.Head = (FontFamily)Resources["Head"]; pane.Body = FontFamily; pane.InvalidateVisual(); }
        IdentifyButton.Content = _words["which"]; SettingsButton.Content = _words["settings"]; MineButton.Content = _words["mine"];
        DayButton.Content = _words["Day"]; EveningButton.Content = _words["Evening"]; ReadingButton.Content = _words["Night"]; NightButton.Content = _words["saver"];
        KeepButton.Content = _words["keep"]; WarmthNote.Text = _words["warmth.note"]; _cord.Help = _words["cord.help"];
        foreach (var (row, word) in new[] { (_brightness, "brightness"), (_warmth, "warmth") })
        {
            row.Label.Text = _words[word]; row.Value.ToolTip = _words["exact"];
            AutomationProperties.SetName(row.Slider, _words[word]); AutomationProperties.SetName(row.Value, _words[word] + ", " + _words["exact"]); AutomationProperties.SetName(row.Input, _words[word] + ", " + _words["exact"]);
        }
        AutomationProperties.SetName(SheetClose, _words["close"]); SheetClose.ToolTip = _words["close"];
    }
    private (Func<MaterialSnapshot, bool> Kept, string Words, int Generation)? _promise;
    private void Promise(Func<MaterialSnapshot, bool> kept, string words) => _promise = (kept, words, _snapshot!.Generation);
    private void Say(string text)
    {
        _sayTimer.Stop();
        if (text.Length > 0) _sayTimer.Start(); else text = _hostWarning;
        if (Message.Text == text) return;
        Message.Text = text; if (_text > 1) Fit();
        if (text.Length > 0) UIElementAutomationPeer.FromElement(Message)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    // ------------------------------------------------------------- buttons

    private void Preset(MaterialAction action) { LeaveNight(); Send(action); }
    private void DayClick(object sender, RoutedEventArgs e) => Preset(MaterialAction.AllDay);
    private void EveningClick(object sender, RoutedEventArgs e) => Preset(MaterialAction.AllEvening);
    private void ReadingClick(object sender, RoutedEventArgs e) => Preset(MaterialAction.AllNight);
    private void NightClick(object sender, RoutedEventArgs e) => Send(MaterialAction.NightSaver);
    private void MineClick(object sender, RoutedEventArgs e) => Send(MaterialAction.AllCustom);
    private void ClockClick(object sender, RoutedEventArgs e) => OpenSheet("schedule");
    private void SettingsClick(object sender, RoutedEventArgs e) => OpenSheet("settings");
    private void MoreClick(object sender, RoutedEventArgs e) => OpenSheet("more");
    private void CheckClick(object sender, RoutedEventArgs e) => OpenSheet("help");
    private void IdentifyClick(object sender, RoutedEventArgs e) { _naming = true; _nameTimer.Stop(); _nameTimer.Start(); PaintGlass(); Send(MaterialAction.Identify); }
    private void ShooClick(object sender, RoutedEventArgs e)
    {
        if (_snapshot?.Glare is not { } glare || Find(glare.Key) is not { } before) return;
        _room.Startle(glare.Key); Send(MaterialAction.Shoo, key: glare.Key);
        if (Find(glare.Key) is { } after && after.AskedPercent != before.ShownPercent) Say(_words.Say(glare.Guess ? "shooed.guess" : "shooed", after.Name, before.ShownPercent, after.AskedPercent));
        if (_panes.TryGetValue(glare.Key, out var pane)) pane.Focus();
    }
    private void KeepClick(object sender, RoutedEventArgs e)
    {
        if (_snapshot?.Glare is not { } glare || Find(glare.Key) is not { } d) return;
        Promise(s => s.Displays.Any(m => m.Key == d.Key && m.BrightIsFine), _words.Say("kept", d.Name)); Send(MaterialAction.BrightIsFine, 1, glare.Key);
        if (_panes.TryGetValue(glare.Key, out var pane)) pane.Focus();
    }
    private void FirstClick(object sender, RoutedEventArgs e)
    {
        if (_snapshot is not { } s) return;
        if (Selected is not { } d) { Send(MaterialAction.Refresh); return; }
        if (s.NightActive) { Send(MaterialAction.NightSaver); return; }
        if (d.Blanked) { Send(MaterialAction.Blank); return; }
        if (d.BeforeShooPercent != null || d.BeforeShooKelvin != null) { Send(MaterialAction.UndoShoo); return; }
        // A picture mode of the monitor has to be verified step by step, and only that sheet does it.
        if (d.RememberedInEditorOnly) { OpenSheet("comfort"); return; }
        bool away = d.Remembered && (d.RememberedPercent is int p && p != d.ShownPercent || d.RememberedKelvin != d.Kelvin);
        // The host says no in its own words. Success is only announced once the light is in the saved state.
        if (!away) Promise(s => s.Displays.FirstOrDefault(m => m.Key == d.Key) is { Remembered: true } m && m.RememberedPercent == d.HeardPercent && m.RememberedKelvin == d.Kelvin && !s.SavePending, _words.Say("remembered", d.Name));
        Send(away ? MaterialAction.BackToRemembered : MaterialAction.Remember);
    }
    private void BlankClick(object sender, RoutedEventArgs e) { if (Selected == null) OpenSheet("help"); else Send(MaterialAction.Blank); }
    private void RetryClick(object sender, RoutedEventArgs e) => Send(Selected?.Answer == MaterialAnswer.Unanswered ? MaterialAction.AskAgain : MaterialAction.DismissWarning);

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        bool bare = Keyboard.Modifiers == ModifierKeys.None;
        if (e.Key == Key.Escape && _sheet != null && _contrast?.Editing != true && !_rows.Any(r => r.Editing)) { CloseSheet(); e.Handled = true; }
        else if (e.Key == Key.F1 && bare) { OpenSheet("keys"); e.Handled = true; }
        else if (e.Key == Key.F5 && bare) { if (!Keeps(_sheet)) CloseSheet(); if (_sheet == null || Keeps(_sheet)) Send(MaterialAction.Refresh); e.Handled = true; }
        else if (e.Key == Key.F2 && bare && _sheet == null && Keyboard.FocusedElement is not (GlassPane or Slider)) { (Selected?.BrightnessSupported == false ? _warmth : _brightness).Open(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.PageUp or Key.PageDown && _snapshot is { Displays.Count: > 0, Reading: false } s && _sheet == null)
        {
            int index = s.Displays.ToList().FindIndex(d => d.Key == s.SelectedKey), n = s.Displays.Count;
            string next = s.Displays[(index + (e.Key == Key.PageUp ? n - 1 : 1) + n) % n].Key;
            Send(MaterialAction.SelectDisplay, key: next);
            if (_panes.TryGetValue(next, out var pane)) pane.Focus();
            e.Handled = true;
        }
    }

    /// <summary>The whole client area as a picture, with every movement finished.</summary>
    public void RenderReference(string path) => RenderReference(path, 1.5);
    internal void RenderReference(string path, double scale)
    {
        _room.Settle(); UpdateLayout(); _room.Settle(); PaintGlass(); UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth * scale), (int)Math.Ceiling(Root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(Root); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
}
