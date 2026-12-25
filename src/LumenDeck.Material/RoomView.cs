using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumenDeck.Material;

/// <summary>
/// The room: a wall lit only by your screens. Every ring is a fixed step of
/// estimated light, so a brighter screen has more rings and two matched screens
/// have the same number. One scene in, one picture out, and no timer at all once
/// everything has landed.
/// </summary>
internal sealed class RoomView : FrameworkElement
{
    private sealed class Lamp { public double Strength, Warmth, Sure; }
    private sealed class Flier
    {
        public int Kind; public double Size, X, Y, SpeedX, SpeedY, Turn, Fold = 1, Open = 1, Phase, Since;
        public Spot To; public bool Landed; public string Drawn = "";
        public readonly DrawingVisual Visual = new();
    }
    private readonly record struct Spot(double X, double Y, double Turn, bool Lit = false, bool Roam = false, bool First = false);

    /// <summary>The residents and the cord, for a layer above the glass text.</summary>
    internal sealed class FrontLayer : FrameworkElement
    {
        internal readonly ContainerVisual Root = new();
        internal FrontLayer() { IsHitTestVisible = false; AddVisualChild(Root); }
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => Root;
    }

    private readonly DrawingVisual _light = new(), _things = new(), _cat = new(), _cord = new();
    private readonly VisualCollection _children;
    private readonly Dictionary<string, Lamp> _lamps = [];
    private readonly Flier[] _moths;
    private readonly DispatcherTimer _boredom;
    private RoomScene _scene = RoomScene.Empty;
    private Dictionary<string, Rect> _rects = [];
    private double? _room; private RoomPalette _palette = RoomPalette.Rooms[0];
    private double _time, _restAt, _cordY = double.NaN, _sway, _swaySpeed, _pupil = 0.5, _lookX = -0.6, _lookY = -0.3, _reach, _playUntil = -1, _stir = 1;
    private TimeSpan _last; private bool _running, _bored; private CatPose _pose;
    private string _lightDrawn = "", _thingsDrawn = "", _catDrawn = "", _cordDrawn = "";

    internal FrontLayer Front { get; } = new();
    internal RoomLayout Layout { get; private set; } = new(1080, 728);
    internal RoomPalette Palette => _palette;
    internal bool Running => _running;
    internal int Frames { get; private set; }
    /// <summary>True when the person asked Windows not to animate.</summary>
    internal bool Still { get; set; } = StillWanted;
    /// <summary>Set by tests and rehearsals only, so that nobody's session has to be changed.</summary>
    internal static bool? PretendStill { get; set; }
    private static bool StillWanted => PretendStill ?? !SystemParameters.ClientAreaAnimation;
    internal bool Plain { get; private set; } = ContrastTheme.On;
    /// <summary>The hand on the cord: where it holds it, and how far to the side.</summary>
    internal double? HeldY { get; private set; }
    private double _heldX;
    internal bool CordFocused { get; set; }
    /// <summary>The palette moved. Text and controls take their colours from it.</summary>
    internal event Action? PaletteChanged;
    internal event Action? Placed;
    /// <summary>The light on the glass changed, so words on it may need the other ink.</summary>
    internal event Action? Relit;

    internal RoomView()
    {
        _children = new VisualCollection(this) { _light, _things };
        Front.Root.Children.Add(_cat); Front.Root.Children.Add(_cord);
        _moths = [.. Enumerable.Range(0, Moth.Kinds).Select(i => new Flier { Kind = i, Size = 60 - i % 3 * 5, Phase = i * 1.7, X = 220 + 90 * i, Y = 80 + 20 * (i % 3) })];
        foreach (var moth in _moths) Front.Root.Children.Add(moth.Visual);
        // The cat loses interest once, long after everything else has settled. One wake-up, then nothing.
        _boredom = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(9) };
        _boredom.Tick += (_, _) => { _boredom.Stop(); if (!IsVisible || Still) return; _bored = true; Wake(false); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Wake(); else Rest(); };
        ClipToBounds = true;
    }
    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];
    protected override Size MeasureOverride(Size available) => new(0, 0);
    protected override Size ArrangeOverride(Size size)
    {
        if (size.Width != Layout.Width || size.Height != Layout.Height)
        {
            Layout = Layout with { Width = Math.Max(1, size.Width), Height = Math.Max(1, size.Height) };
            _cordY = double.NaN;
            Arrange();
            foreach (var moth in _moths) { moth.X = moth.To.X; moth.Y = moth.To.Y; }
            Paint(); Wake();
        }
        return size;
    }

    /// <summary>The words changed size: make room for them. The picture gives way, never the words.</summary>
    internal void Fit(double text, double front, double head, double side, double told)
    {
        var now = Layout with { Text = text, Front = front, Head = head, Side = side, Told = told };
        if (now == Layout) return;
        Layout = now; _cordY = double.NaN; Arrange(); Paint(); Wake();
    }

    internal Rect? RectOf(string key) => _rects.TryGetValue(key, out var rect) ? rect : null;

    internal void Show(RoomScene scene)
    {
        if (scene == _scene || SameScene(scene, _scene)) return;
        _scene = scene;
        foreach (string gone in _lamps.Keys.Except(scene.Screens.Select(s => s.Key)).ToArray()) _lamps.Remove(gone);
        Arrange(); Wake();
    }
    private static bool SameScene(RoomScene a, RoomScene b) => a.Screens.SequenceEqual(b.Screens) && (a with { Screens = b.Screens }) == b;

    /// <summary>Something outside the scene changed, such as keyboard focus on the cord.</summary>
    internal void Touch() => Wake();

    /// <summary>The hand moves the cord. Null lets go of it.</summary>
    internal void Hold(double? y, double sideways = 0) { HeldY = y; _heldX = sideways; Wake(); }

    /// <summary>Send the moths off this screen; the cat goes for one of them.</summary>
    internal void Startle(string key)
    {
        if (!_rects.TryGetValue(key, out var r) || Still || !_scene.Moths) return;
        foreach (var m in _moths.Where(m => m.To.Lit))
        {
            double dx = m.X - (r.X + r.Width / 2), dy = m.Y - (r.Y + r.Height / 2), l = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            m.SpeedX += dx / l * 420; m.SpeedY += dy / l * 320 - 160; m.Landed = false; m.Since = _time;
        }
        _playUntil = _time + 1.9;
        Wake();
    }
    internal void SettingsChanged() { Still = StillWanted; Plain = ContrastTheme.On; _lightDrawn = _thingsDrawn = _cordDrawn = ""; Wake(); }

    private void Arrange() { _rects = Layout.Place(_scene.Screens); FindSpots(); Placed?.Invoke(); }

    // ------------------------------------------------------------- where the moths go

    private static readonly (double X, double Y, double Turn)[] OnGlare =
        [(0.84, 0.185, 0.22), (-0.05, 0.62, -1.1), (0.84, 0.86, 2.5), (0.03, 0.2, -0.8), (0.26, 0.94, 3.4), (1, 0.6, 1.5), (0.6, 0.97, 3)];
    private static readonly (double X, double Y, double Turn)[] OnKept =
        [(0.5, -0.02, 0), (0.98, 0.3, 1.2), (0.03, 0.62, -1.1), (0.86, 0.9, 2.4), (0.16, 0.08, -0.6), (0.3, 0.95, 3.4), (0.93, 0.02, 0.6)];
    private static readonly (double X, double Y, double Turn)[] Perches =
        [(0.139, 0.29, -0.25), (0.815, 0.8, -0.4), (0.435, 0.2, 0.15), (0.08, 0.375, 0.3), (0.243, 0.226, 0.1), (0.556, 0.222, -0.1), (0.037, 0.84, 0.4)];
    /// <summary>Seven moths and a bare stand: the shape of a question.</summary>
    private static readonly (double X, double Y, double Turn)[] Question =
        [(-58, -240, -0.75), (-2, -290, -0.1), (60, -256, 0.7), (44, -192, 2.2), (0, -142, 0.1), (0, -44, 0), (506, -32, 0.05)];
    private Point EmptyStand => new(Layout.CordX * 0.5, Layout.DeskY - 90 * Layout.Unit);

    private void FindSpots()
    {
        if (!_scene.Moths) return;
        var spots = new List<Spot>();
        int count = _moths.Length; double w = Layout.Width, h = Layout.DeskY, unit = Layout.Unit;
        Rect? kept = _scene.Saver && _scene.KeepKey is { } k ? RectOf(k) : null;
        Rect? glare = !_scene.Busy && !_scene.Saver && _scene.GlareKey is { } g ? RectOf(g) : null;
        if (_scene.Screens.Count == 0 && !_scene.Busy)
            spots.AddRange(Question.Select(p => new Spot(Math.Min(w - 40, EmptyStand.X + p.X * unit), EmptyStand.Y + p.Y * unit * 0.92, p.Turn)));
        else if (_scene.Busy)
        {
            var screens = _rects.Values.ToArray();
            for (int i = 0; i < count && screens.Length > 0; i++)
            {
                var r = screens[i % screens.Length]; int j = i / screens.Length % 3;
                spots.Add(new(r.X + r.Width * (0.3 + 0.2 * (j == 1 ? 2 : j == 2 ? 1 : 0)), r.Y + r.Height * (0.32 + 0.23 * j), 0, Roam: true));
            }
        }
        else if ((kept ?? glare) is { } on)
        {
            int crowd = kept != null ? count : (int)Ink.Clamp(Math.Round(2 + (_scene.GlareRatio - 1.3) * 5), 3, count);
            var ring = kept != null ? OnKept : OnGlare;
            for (int i = 0; i < crowd; i++) spots.Add(new(on.X + on.Width * ring[i].X, on.Y + on.Height * ring[i].Y, ring[i].Turn, Lit: true, First: i == 0 && kept == null));
        }
        // The rest sit wherever a moth would: along the tops of quiet screens and on the wall.
        var rest = new List<Spot>();
        int n = 0;
        foreach (var r in _scene.Screens.Select(s => _rects[s.Key]).Where(r => r != kept && r != glare))
        {
            // A screen standing on another one has no free top edge to sit on.
            if (_rects.Values.Any(o => o != r && Math.Abs(o.Bottom - r.Top) < 14 && o.Left < r.Right - 8 && o.Right > r.Left + 8)) continue;
            rest.Add(new(r.X + r.Width * (0.24 + 0.1 * (n % 3)), r.Y - 9 * unit, 0.08)); rest.Add(new(r.X + r.Width * (n++ % 2 == 1 ? 0.86 : 0.9), r.Y - 8 * unit, -0.12));
        }
        foreach (var (x, y, turn) in Perches)
        {
            var p = new Point(w * x, Math.Max(Layout.Head + 26, h * y));
            if (!_rects.Values.Any(r => Rect.Inflate(r, 26, 26).Contains(p))) rest.Add(new(p.X, p.Y, turn));
        }
        if (rest.Count == 0) rest.Add(new(w * 0.06, h * 0.86, 0.3));
        for (int i = 0; spots.Count < count; i++) { var p = rest[i % rest.Count]; spots.Add(i < rest.Count ? p : p with { X = p.X + 30 * unit * (i / rest.Count) }); }
        // The nearest moth takes each spot, so they do not cross the room for nothing.
        var free = _moths.ToList();
        foreach (var spot in spots.Take(count))
        {
            var m = free.MinBy(m => (m.X - spot.X) * (m.X - spot.X) + (m.Y - spot.Y) * (m.Y - spot.Y))!;
            free.Remove(m);
            if (Math.Abs(m.To.X - spot.X) + Math.Abs(m.To.Y - spot.Y) > 6 || m.To.Roam != spot.Roam) { m.Landed = false; m.Since = _time; }
            m.To = spot;
        }
    }

    // ------------------------------------------------------------- one frame

    private void Wake(bool touched = true)
    {
        if (touched) { _bored = false; _boredom.Stop(); }
        _restAt = _time + 0.35;
        if (_running || !IsVisible) return;
        _running = true; _last = default; _pace = 1 / 60.0;
        CompositionTarget.Rendering += Frame;
    }
    private void Rest()
    {
        _boredom.Stop();
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= Frame;
        if (IsVisible && !_bored) _boredom.Start();
    }
    private void Frame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return; // WPF may raise this twice for one frame
        double gap = _last == default ? 1 / 60.0 : (now - _last).TotalSeconds, dt = Math.Min(0.034, gap);
        // A slow graphics card says so itself: below about 33 frames a second the dots wait for the hand to stop.
        _pace += (Math.Min(gap, 0.2) - _pace) * 0.08;
        _last = now; _time += dt; Frames++;
        bool moving = Step(dt);
        if (moving) _restAt = _time + 0.3;
        _moving = moving; _coarse = moving && (Weak || _pace > 0.03 || _coarse);
        Paint();
        if (_time >= _restAt) Rest();
    }
    /// <summary>Jump to the end of every movement. For still pictures and reduced motion.</summary>
    internal void Settle()
    {
        bool still = Still; Still = true;
        Step(1); Step(1); _coarse = _moving = false; Paint();
        Still = still;
    }

    private bool _live;
    /// <summary>Without a graphics card the printed edge waits until the picture stops moving.</summary>
    private bool _coarse, _moving;
    private double _pace = 1 / 60.0;
    internal static bool Weak { get; set; } = RenderCapability.Tier >> 16 == 0;
    private double Ease(double from, double to, double rate, double close, double dt)
    {
        if (Still || Math.Abs(to - from) < close) return to;
        _live = true;
        return from + (to - from) * (1 - Math.Exp(-rate * dt));
    }

    private bool Step(double dt)
    {
        _live = false;
        bool held = HeldY != null;
        double room = _scene.Room;
        double before = _room ?? -1;
        _room = _room == null ? room : Ease(_room.Value, room, held ? 14 : 7, 0.01, dt);
        if (_room != before) { _palette = RoomPalette.At(_room.Value); PaletteChanged?.Invoke(); }
        foreach (var s in _scene.Screens)
        {
            double nits = _scene.Busy || s.Dark ? 0 : s.Nits ?? 70;
            double strength = nits > 0 ? _palette.Strength(nits) : 0, warmth = RoomPalette.Warmth(s.Kelvin), sure = s.Waiting || s.Silent ? 0.3 : 1;
            if (!_lamps.TryGetValue(s.Key, out var lamp)) { _lamps[s.Key] = new() { Strength = strength, Warmth = warmth, Sure = sure }; continue; }
            lamp.Strength = Ease(lamp.Strength, strength, 11, 0.003, dt); lamp.Warmth = Ease(lamp.Warmth, warmth, 11, 0.004, dt); lamp.Sure = Ease(lamp.Sure, sure, 6, 0.01, dt);
        }
        double cord = HeldY ?? (_scene.Saver ? Layout.CordSaver : Layout.CordAt(_scene.Late));
        _cordY = double.IsNaN(_cordY) || held ? cord : Ease(_cordY, cord, 9, 0.2, dt);
        double lean = held ? Ink.Clamp(_heldX * 0.55, -34, 34) : 0;
        if (Still) _sway = 0;
        else
        {
            _swaySpeed += ((lean - _sway) * 90 - _swaySpeed * 5) * dt; _sway += _swaySpeed * dt;
            if (Math.Abs(_swaySpeed) > 2 || Math.Abs(_sway - lean) > 0.4) _live = true;
            else if (!held) _sway = _swaySpeed = 0;
        }
        StepCat(dt, held);
        if (_scene.Moths) foreach (var moth in _moths) StepMoth(moth, dt);
        return _live || _scene.Busy && !Still;
    }

    private void StepCat(double dt, bool held)
    {
        // Pupils answer the brightest screen it can see; eyes follow the hand, then whatever flies.
        double top = _scene.Screens.Where(s => s.Nits != null && !s.Dark).Select(s => s.Nits!.Value).DefaultIfEmpty(0).Max();
        _pupil = Ease(_pupil, 1 - Ink.Clamp((top - 60) / 200), 5, 0.01, dt);
        double eyeX = Layout.Cat.X, eyeY = Layout.Cat.Y - 98 * Layout.CatScale, toX = Layout.CordX + _sway, toY = _cordY;
        if (!held && _scene.Moths) { var m = _moths.FirstOrDefault(m => !m.Landed) ?? _moths.FirstOrDefault(m => m.To.Lit) ?? _moths[0]; toX = m.X; toY = m.Y; }
        else if (!held && _scene.GlareKey is { } key && RectOf(key) is { } r) { toX = r.X + r.Width / 2; toY = r.Y + r.Height / 2; }
        double dx = toX - eyeX, dy = toY - eyeY, l = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
        _lookX = Ease(_lookX, dx / l, 7, 0.02, dt); _lookY = Ease(_lookY, dy / l, 7, 0.02, dt);
        bool play = !Still && (_time < _playUntil || held && HeldY > Layout.CordNight + 8 && _scene.Screens.Count > 1);
        var pose = _scene.Saver && !held ? CatPose.Asleep : play ? CatPose.Reaching : _bored && _scene.GlareKey == null && !held ? CatPose.Bored : CatPose.Watching;
        if (pose != _pose) { _pose = pose; _stir = 0; _reach = 0; }
        _stir = Ease(_stir, 1, 11, 0.02, dt);
        _reach = Ease(_reach, pose == CatPose.Reaching ? 0.62 + 0.38 * Math.Sin(_time * 9) : 0, 14, 0.02, dt);
        if (pose == CatPose.Reaching) _live = true;
    }

    private void StepMoth(Flier m, double dt)
    {
        var p = m.To;
        if (Still) { m.X = p.X; m.Y = p.Y; m.Turn = p.Turn; m.Fold = m.Open = 1; m.Landed = !p.Roam; return; }
        double dx = p.X - m.X, dy = p.Y - m.Y, far = Math.Sqrt(dx * dx + dy * dy), age = _time - m.Since, speed = Math.Sqrt(m.SpeedX * m.SpeedX + m.SpeedY * m.SpeedY);
        bool hover = p.Roam || p.Lit && age < 2.4 + m.Kind * 0.35;
        if (!hover && far < 7 && speed < 120)
        {
            m.X += dx * 0.2; m.Y += dy * 0.2; m.SpeedX *= 0.6; m.SpeedY *= 0.6;
            m.Fold = Ease(m.Fold, 1, 9, 0.02, dt); m.Open = Ease(m.Open, 1, 9, 0.02, dt); m.Turn = Ease(m.Turn, p.Turn, 9, 0.02, dt);
            m.Landed = m.Fold == 1 && m.Open == 1 && m.Turn == p.Turn;
            if (m.Landed) { m.X = p.X; m.Y = p.Y; } else _live = true;
            return;
        }
        _live = true; m.Landed = false;
        double wobble = Ink.Clamp(far / 60, hover ? 0.55 : 0, 1), t = _time * 5 + m.Phase;
        double tx = p.X + Math.Cos(t * 0.9) * 44 * wobble * Layout.Unit, ty = p.Y + Math.Sin(t * 1.33) * 34 * wobble * Layout.Unit;
        m.SpeedX += ((tx - m.X) * 26 - m.SpeedX * 6.4) * dt; m.SpeedY += ((ty - m.Y) * 26 - m.SpeedY * 6.4) * dt;
        speed = Math.Sqrt(m.SpeedX * m.SpeedX + m.SpeedY * m.SpeedY);
        if (speed > 560) { m.SpeedX *= 560 / speed; m.SpeedY *= 560 / speed; }
        m.X += m.SpeedX * dt; m.Y += m.SpeedY * dt;
        m.Fold = Math.Max(0, m.Fold - dt * 6); m.Open = 0.62 + 0.38 * Math.Sin(_time * 34 + m.Phase * 3);
        m.Turn += (Ink.Clamp(m.SpeedX / 340, -0.9, 0.9) - m.Turn) * Math.Min(1, dt * 9);
    }

    // ------------------------------------------------------------- painting

    private Color Edge => Plain ? ContrastTheme.Now.Text : _palette.Dark > 0.5 ? Ink.Hex("#FFF1DC") : Ink.Hex("#FFFDF4");

    /// <summary>
    /// The light repaints the whole window, and WPF would tessellate every resident again with it.
    /// Whoever holds still is kept as a bitmap at screen resolution instead.
    /// </summary>
    private static void Keep(ContainerVisual visual, bool still, double scale)
    {
        if (!still) { if (visual.CacheMode != null) visual.CacheMode = null; return; }
        scale = Math.Round(scale, 2);
        if (visual.CacheMode is BitmapCache kept && kept.RenderAtScale == scale) return;
        var cache = new BitmapCache(scale) { SnapsToDevicePixels = false }; cache.Freeze();
        visual.CacheMode = cache;
    }
    /// <summary>Screen pixels per unit. Only a rehearsal that scales the room itself sets it.</summary>
    internal double? PixelScale { get; set; }
    private double Pixels => PixelScale ?? VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>Each layer is redrawn only when something in it changed. WPF keeps the rest.</summary>
    private void Paint()
    {
        string size = $"{Layout.Width:0.#},{Layout.Height:0.#},{Layout.DeskY:0.#},{Layout.CordX:0.#},{Layout.Head:0.#},{_room:0.###},{Plain},{_moving}";
        string lamps = string.Join("|", _scene.Screens.Select(s => _lamps.TryGetValue(s.Key, out var l) ? $"{s.Key},{_rects[s.Key]},{s.Nits == null},{s.Dark},{l.Strength:0.####},{l.Warmth:0.###},{l.Sure:0.##}" : ""));
        if (Changed(ref _lightDrawn, size + lamps)) { using (var dc = _light.RenderOpen()) PaintLight(dc); Relit?.Invoke(); }
        string sweep = _scene.Busy && !Still ? _time.ToString("0.000") : "";
        string marks = string.Join("|", _scene.Screens.Select(s => $"{s.Waiting}{s.Silent}"));
        string rays = _scene.Moths ? "" : _scene.GlareKey ?? "";
        if (Changed(ref _thingsDrawn, $"{size}{lamps}{marks}{rays}{sweep}{_scene.Busy}{_scene.Selected}{_scene.Screens.Count}")) using (var dc = _things.RenderOpen()) PaintThings(dc);
        if (Changed(ref _catDrawn, $"{size}{_pose}{Glance(_lookX):0.00}{Glance(_lookY):0.00}{_pupil:0.0}{_reach:0.00}{_stir:0.00}")) using (var dc = _cat.RenderOpen()) PaintCat(dc);
        Keep(_cat, _pose != CatPose.Reaching && _stir == 1, Pixels);
        if (Changed(ref _cordDrawn, $"{size}{_cordY:0.0},{_sway:0.0}{CordFocused}{_scene.Screens.Count == 0}")) using (var dc = _cord.RenderOpen()) PaintCord(dc);
        foreach (var moth in _moths) PaintMoth(moth);
    }
    /// <summary>Eyes move in small steps, so a long drag does not redraw the coat sixty times a second.</summary>
    private static double Glance(double look) => Math.Round(look * 8) / 8;
    private static bool Changed(ref string drawn, string now) { if (drawn == now) return false; drawn = now; return true; }

    private void PaintLight(DrawingContext dc)
    {
        double w = Layout.Width, desk = Layout.DeskY, reach = Reach;
        if (Plain)
        {
            dc.DrawRectangle(Ink.Brush(ContrastTheme.Now.Ground), null, new Rect(0, 0, w, Layout.Height));
            // High contrast keeps the meaning: the same rings as plain contour lines.
            dc.PushClip(new RectangleGeometry(new Rect(0, Layout.Head, w, Math.Max(0, desk - Layout.Head))));
            var line = Sketch.Pen(ContrastTheme.Now.Text, 1);
            foreach (var (s, r, lamp) in Lit())
                for (int k = 0; k < 7 && lamp.Strength > RoomPalette.Steps[k]; k++) dc.DrawGeometry(null, line, Contour(r, Distance(r, lamp, k, reach), k, 40));
            dc.Pop();
            dc.DrawRectangle(Ink.Brush(ContrastTheme.Now.Text), null, new Rect(0, desk, w, 2));
            return;
        }
        dc.DrawRectangle(Ink.Brush(_palette.Wall), null, new Rect(0, 0, w, desk + 1));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, desk)));
        for (int k = 0; k < 7; k++)
            foreach (var (s, r, lamp) in Lit())
            {
                if (lamp.Strength <= RoomPalette.Steps[k]) continue;
                var colour = _palette.Ring(k, lamp.Warmth); double d = Distance(r, lamp, k, reach);
                // The printed edge is a slightly larger patch of dots under the wash. Stroking the
                // contour looks the same and costs WPF most of a frame at 4K.
                if (!_coarse) dc.DrawGeometry(Grain.Brush(colour, _moving), null, Contour(r, d + 7.5, k, d));
                // Light nobody has confirmed is only sketched: the wash thins out and the grain remains.
                var wash = lamp.Sure >= 1 ? colour : Color.FromArgb((byte)(255 * lamp.Sure), colour.R, colour.G, colour.B);
                dc.DrawGeometry(Ink.Brush(wash), null, Contour(r, d, k, d));
            }
        dc.Pop();
        // The same light, lying on the desk top
        double depth = RoomLayout.DeskDepth;
        dc.DrawRectangle(Ink.Brush(_palette.DeskTop), null, new Rect(0, desk, w, depth));
        dc.PushClip(new RectangleGeometry(new Rect(0, desk, w, depth)));
        for (int k = 0; k < 7; k += 2)
            foreach (var (s, r, lamp) in Lit())
            {
                double over = lamp.Strength - RoomPalette.Steps[k];
                if (over <= 0) continue;
                double near = Ink.Clamp(1 - (desk - r.Bottom) / (330 * Layout.Unit), 0.25, 1);
                var colour = Ink.Mix(_palette.DeskTop, _palette.Ring(4, lamp.Warmth), (0.16 + k * 0.07 * near) * lamp.Sure);
                dc.DrawEllipse(Ink.Brush(colour), null, new Point(r.X + r.Width / 2, desk), r.Width * 0.5 + reach * 0.8 * over, (depth + 4) * near * (0.55 + 0.6 * over));
            }
        dc.Pop();
        dc.DrawRectangle(Ink.Brush(_palette.Desk), null, new Rect(0, desk + depth, w, Math.Max(0, Layout.Height - desk - depth)));
    }
    private double Reach => 236 * Layout.Unit * (_rects.Count == 0 ? 1 : Ink.Clamp(_rects.Values.Average(r => Math.Sqrt(r.Width * r.Height)) / (225 * Layout.Unit), 0.5, 1));
    private IEnumerable<(RoomScreen Screen, Rect Rect, Lamp Lamp)> Lit()
    {
        foreach (var s in _scene.Screens)
            if (s.Nits != null && _lamps.TryGetValue(s.Key, out var lamp)) yield return (s, _rects[s.Key], lamp);
    }
    /// <summary>Inner rings stay below the title row, so its words always sit on quiet outer light.</summary>
    private double Distance(Rect r, Lamp lamp, int k, double reach)
    {
        double d = reach * (lamp.Strength - RoomPalette.Steps[k]);
        return k < 2 ? d : Math.Max(3, Math.Min(d, (r.Y - Layout.Head) * (1 - (k - 2) * 0.17)));
    }
    /// <summary>A soft rounded contour with a hand's wander in it, steady from frame to frame.</summary>
    private static StreamGeometry Contour(Rect r, double d, int k, double wide)
    {
        double x = r.X - d, y = r.Y - d, w = r.Width + d * 2, h = r.Height + d * 2, round = Math.Min(12 + d * 0.95, Math.Min(w, h) / 2), wander = Math.Min(5, wide * 0.09);
        double W(int i) => Math.Sin(i * 2.4 + k * 1.9 + r.X * 0.013) * wander;
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            void To(double cx, double cy, double px, double py) => c.QuadraticBezierTo(new(cx, cy), new(px, py), true, true);
            c.BeginFigure(new(x + round, y + W(1)), true, true);
            To(x + w / 2, y + W(2) * 1.6, x + w - round, y + W(3)); To(x + w - round * 0.12, y + round * 0.12, x + w + W(4), y + round);
            To(x + w + W(5) * 1.6, y + h / 2, x + w + W(6), y + h - round); To(x + w - round * 0.12, y + h - round * 0.12, x + w - round, y + h + W(7));
            To(x + w / 2, y + h + W(8) * 1.6, x + round, y + h + W(9)); To(x + round * 0.12, y + h - round * 0.12, x + W(10), y + h - round);
            To(x + W(11) * 1.6, y + h / 2, x + W(12), y + round); To(x + round * 0.12, y + round * 0.12, x + round, y + W(1));
        }
        shape.Freeze();
        return shape;
    }

    private void PaintThings(DrawingContext dc)
    {
        double desk = Layout.DeskY, depth = RoomLayout.DeskDepth, unit = Layout.Unit;
        bool empty = _scene.Screens.Count == 0;
        if (empty && _scene.Busy) return;
        var post = Plain ? ContrastTheme.Now.Text : empty ? _palette.Neutral[1] : _palette.Pole;
        // Poles and feet, behind the glass. A lower screen hides the pole of the one above it.
        foreach (var at in empty ? [EmptyStand] : _rects.Values.Select(r => new Point(r.X + r.Width / 2, r.Y + r.Height / 2)))
        {
            dc.DrawLine(Sketch.Pen(post, 11 * unit), at, new(at.X, desk + depth * 0.4));
            dc.DrawRoundedRectangle(Ink.Brush(post), null, new Rect(at.X - 40 * unit, desk + depth * 0.28, 80 * unit, 11), 6, 6);
            if (empty) dc.DrawLine(Sketch.Pen(post, 9 * unit), new(at.X - 26 * unit, at.Y), new(at.X + 26 * unit, at.Y));
        }
        foreach (var s in _scene.Screens) if (_lamps.TryGetValue(s.Key, out var lamp)) PaintScreen(dc, s, _rects[s.Key], lamp);
    }

    internal Color GlassOf(string key) => _lamps.TryGetValue(key, out var lamp) ? _palette.Glass(lamp.Strength, lamp.Warmth) : _palette.Bezel;

    private void PaintScreen(DrawingContext dc, RoomScreen s, Rect r, Lamp lamp)
    {
        bool selected = _scene.Selected == s.Key && !_scene.Busy;
        double frame = Math.Min(7, Math.Min(r.Width, r.Height) * 0.05), round = Math.Min(11, Math.Min(r.Width, r.Height) * 0.12);
        var glass = Rect.Inflate(r, -frame, -frame);
        if (Plain)
        {
            dc.DrawRoundedRectangle(Ink.Brush(ContrastTheme.Now.Ground), Sketch.Pen(selected ? ContrastTheme.Now.Mark : ContrastTheme.Now.Text, selected ? 5 : 2), r, round, round);
            if (s.Dark || s.Nits == null && !_scene.Busy)
            {
                // Without colour, a dark screen is crossed with lines both ways and an unknown one with lines one way.
                dc.PushClip(new RectangleGeometry(glass, 5, 5)); var thread = Sketch.Pen(ContrastTheme.Now.Text, 1.5);
                for (double i = -glass.Height; i < glass.Width; i += 14)
                {
                    dc.DrawLine(thread, new(glass.X + i, glass.Bottom), new(glass.X + i + glass.Height, glass.Y));
                    if (s.Dark) dc.DrawLine(thread, new(glass.X + i, glass.Y), new(glass.X + i + glass.Height, glass.Bottom));
                }
                dc.Pop();
            }
        }
        else
        {
            if (selected) dc.DrawRoundedRectangle(Ink.Brush(Edge), null, Rect.Inflate(r, 5, 5), round + 4, round + 4);
            dc.DrawRoundedRectangle(Ink.Brush(_palette.Bezel), null, r, round, round);
            var clip = new RectangleGeometry(glass, 5, 5); clip.Freeze();
            if (s.Nits == null && !_scene.Busy && !s.Dark)
            {
                // Its light is unknown, so the picture does not pretend: woven glass, no rings.
                dc.DrawGeometry(Ink.Brush(Ink.Mix(_palette.Wall, _palette.Warm[4], 0.5)), null, clip);
                dc.PushClip(clip);
                var thread = Sketch.Pen(Ink.Mix(_palette.Wall, _palette.Warm[5], 0.72), 7);
                for (double i = -glass.Height; i < glass.Width; i += 20) dc.DrawLine(thread, new(glass.X + i, glass.Bottom), new(glass.X + i + glass.Height, glass.Y));
                dc.Pop();
            }
            else
            {
                dc.DrawGeometry(Ink.Brush(_palette.Glass(lamp.Strength, lamp.Warmth)), null, clip);
                if (_scene.Busy)
                {
                    double t = Still ? 0.4 : (_time * 0.55 + r.X * 0.0009) % 1.6 - 0.3, x = glass.X + glass.Width * t;
                    dc.PushClip(clip);
                    var sweep = new StreamGeometry();
                    using (var c = sweep.Open()) { c.BeginFigure(new(x, glass.Y), true, true); c.PolyLineTo([new(x + 34, glass.Y), new(x - 20, glass.Bottom), new(x - 54, glass.Bottom)], false, false); }
                    sweep.Freeze();
                    dc.DrawGeometry(Ink.Brush(_palette.Neutral[2]), null, sweep); dc.Pop();
                }
            }
        }
        var ink = Plain ? ContrastTheme.Now.Text : _palette.Dark > 0.5 ? Ink.Hex("#FFCB8C") : Ink.Hex("#2B1238");
        if ((s.Silent || s.Waiting) && !_scene.Busy)
        {
            // Asked and not answered: a broken outline. Still waiting: only dots.
            var dash = new Pen(Ink.Brush(ink), s.Silent ? 3 : 3.4) { DashStyle = new DashStyle(s.Silent ? [3, 3] : [0, 3.2], 0), DashCap = s.Silent ? PenLineCap.Flat : PenLineCap.Round };
            dash.Freeze();
            dc.DrawRoundedRectangle(null, dash, Rect.Inflate(r, 11, 11), round + 8, round + 8);
        }
        if (!_scene.Moths && _scene.GlareKey == s.Key)
        {
            // No moths wanted: the screen itself squints.
            var ray = Sketch.Pen(ink, 4 * Math.Max(0.8, Layout.Unit));
            for (int i = 0; i < 12; i++)
            {
                double a = (i + 0.5) / 12 * Math.PI * 2, cx = Math.Cos(a), cy = Math.Sin(a), half = r.Width / 2 + 13, high = r.Height / 2 + 13;
                double k = Math.Min(half / Math.Max(1e-6, Math.Abs(cx)), high / Math.Max(1e-6, Math.Abs(cy))); var from = new Point(r.X + r.Width / 2 + cx * k, r.Y + r.Height / 2 + cy * k);
                var to = new Point(from.X + cx * 11 * Layout.Unit, from.Y + cy * 11 * Layout.Unit);
                if (!_rects.Values.Any(o => o != r && (o.Contains(from) || o.Contains(to)))) dc.DrawLine(ray, from, to);
            }
        }
    }

    private void PaintCat(DrawingContext dc)
    {
        double scale = Layout.CatScale, squash = 0.88 + 0.12 * _stir;
        if (!Plain) dc.DrawEllipse(Ink.Brush(Ink.Mix(_palette.DeskTop, _palette.Bezel, 0.28)), null, new(Layout.Cat.X + 6 * scale, Layout.Cat.Y - 1), 66 * scale, 7 * scale);
        dc.PushTransform(new MatrixTransform(scale * (2 - squash), 0, 0, scale * squash, Layout.Cat.X, Layout.Cat.Y));
        Cat.Draw(dc, _pose, Glance(_lookX), Glance(_lookY), _pose == CatPose.Reaching ? Math.Max(0.85, _pupil) : _pupil, _reach);
        dc.Pop();
    }

    private void PaintCord(DrawingContext dc)
    {
        if (_scene.Screens.Count == 0) return;
        double x = Layout.CordX, y = _cordY;
        Color silk = Plain ? ContrastTheme.Now.Text : _palette.Dark > 0.5 ? Ink.Hex("#FFE6C2") : Ink.Hex("#FFF9EA"), edge = Plain ? ContrastTheme.Now.Text : _palette.Dark > 0.5 ? Ink.Hex("#0D1838") : Ink.Hex("#2B1238");
        dc.DrawRoundedRectangle(Ink.Brush(edge), null, new Rect(x - 15, -6, 30, 14), 6, 6);
        var line = new StreamGeometry();
        using (var c = line.Open()) { c.BeginFigure(new(x, 6), false, false); c.QuadraticBezierTo(new(x + _sway * 0.2, y * 0.55), new(x + _sway, y - 24), true, true); }
        line.Freeze();
        dc.DrawGeometry(null, Sketch.Pen(silk, 4), line);
        // The pull is a silk cocoon
        var turn = Matrix.Identity; turn.Rotate(-_sway * 0.69); turn.Translate(x + _sway, y);
        dc.PushTransform(new MatrixTransform(turn));
        dc.DrawEllipse(Plain ? Ink.Brush(ContrastTheme.Now.Ground) : Ink.Brush(silk), Sketch.Pen(edge, 2.6), new(0, 0), 15.5, 25);
        var cocoon = new EllipseGeometry(new(0, 0), 14, 23.5); cocoon.Freeze();
        dc.PushClip(cocoon);
        dc.DrawGeometry(null, Sketch.Pen(Plain ? edge : Ink.Hex("#EFA24A"), 2.4), Sketch.Path("M-17,-19 Q0,-30 17,-23 M-17,-11 Q0,-22 17,-15 M-17,-3 Q0,-14 17,-7 M-17,5 Q0,-6 17,1 M-17,13 Q0,2 17,9 M-17,21 Q0,10 17,17 M-17,29 Q0,18 17,25"));
        dc.Pop();
        if (CordFocused) dc.DrawEllipse(null, Sketch.Pen(Plain ? ContrastTheme.Now.Mark : _palette.Text, 3), new(0, 0), 23, 33);
        dc.Pop();
    }

    private void PaintMoth(Flier m)
    {
        if (!_scene.Moths) { if (Changed(ref m.Drawn, "none")) using (m.Visual.RenderOpen()) { } return; }
        // Someone always comes prepared.
        bool shades = m.To.First && _scene.GlareKey is { } key && _scene.Screens.FirstOrDefault(s => s.Key == key)?.Nits > 215, asleep = m.Landed && !m.To.Lit;
        var line = Plain ? ContrastTheme.Now.Text : _palette.Dark > 0.5 ? Ink.Hex("#F4D9C8") : (Color?)null;
        if (Changed(ref m.Drawn, $"{m.Open:0.00}{m.Fold:0.00}{asleep}{shades}{line}")) using (var dc = m.Visual.RenderOpen()) Moth.Draw(dc, m.Kind, m.Open, m.Fold, asleep, shades, line);
        double scale = m.Size / 90 * (shades ? 1.22 : 1) * Ink.Clamp(Layout.Unit, 0.68, 1.4) * Ink.Clamp(3.0 / Math.Max(3, _scene.Screens.Count) + 0.25, 0.7, 1);
        Keep(m.Visual, m.Landed, scale * Pixels * 1.4);
        var matrix = Matrix.Identity; matrix.Scale(scale, scale); matrix.Rotate(m.Turn * 180 / Math.PI); matrix.Translate(m.X, m.Y);
        if (m.Visual.Transform is MatrixTransform now && now.Matrix == matrix) return;
        var place = new MatrixTransform(matrix); place.Freeze();
        m.Visual.Transform = place;
    }
}
