using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>
/// The sheets where something is written down: levels, the day, an estimate, a remembered light, the monitor's own
/// controls and a shortcut. A draft lives here until the host says it is saved. Nothing says "saved" before that.
/// </summary>
public partial class MaterialWindow
{
    private sealed class LevelDraft { internal required string Mode; internal int Nits, Kelvin; }
    private sealed class TimeDraft { internal required string Mode; internal bool Used; internal int Minute; }

    /// <summary>These keep a draft, so a new scan of the desk does not take the sheet away.</summary>
    private static bool Keeps(string? sheet) => sheet is "levels" or "schedule" or "estimate";
    private Func<bool>? _dirty; private bool _working, _warned; private int _opened;
    private MaterialLevels? _levels; private LevelDraft[]? _levelDrafts;
    private bool _follow; private TimeDraft[]? _times;
    private MaterialEstimate? _estimate; private string _peak = "", _floor = "", _origin = "", _about = ""; private bool _measured;
    private MaterialComfort? _comfort; private IReadOnlyList<MaterialOffer>? _offers; private readonly Dictionary<int, int> _offered = [];
    private string _keys = "";
    private readonly List<LevelRow> _rows = [];
    /// <summary>The wall this light belongs to, not whatever colour it is passing through just now.</summary>
    private RoomPalette Wall(MaterialSnapshot s) => RoomPalette.At(Scene(s).Room);
    private bool Locked => _snapshot?.PreferencesLocked == true;

    private void ForgetDrafts()
    {
        _dirty = null; _warned = false; _levels = null; _levelDrafts = null; _times = null; _estimate = null; _comfort = null; _offers = null; _offered.Clear(); _keys = "";
    }
    /// <summary>True when the open sheet may go. A draft asks once before it is thrown away, and nothing leaves in the middle of its work.</summary>
    private bool MayLeave()
    {
        if (_working) { Foot(_words["wait"]); return false; }
        if (_warned || _dirty?.Invoke() != true) return true;
        _warned = true; Foot(_words["draft.open"]); return false;
    }

    // ------------------------------------------------------------- the foot of a sheet

    private void Foot(string text)
    {
        SheetNote.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (SheetNote.Text == text) return;
        SheetNote.Text = text;
        if (text.Length > 0) UIElementAutomationPeer.CreatePeerForElement(SheetNote)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
    private Button Act(string word, Action act, bool sun = false, Func<bool>? may = null, Panel? into = null)
    {
        var button = new Button { Content = new TextBlock { Text = _words[word], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }, Margin = new(0, 0, 8, 8) };
        button.SetResourceReference(StyleProperty, sun ? "SunFill" : "Line"); if (sun) button.MinWidth = 116; button.SetResourceReference(FocusVisualStyleProperty, "FocusOnWell");
        if (!sun) { button.SetResourceReference(ForegroundProperty, "WellInk"); button.SetResourceReference(BorderBrushProperty, "WellInk"); }
        AutomationProperties.SetName(button, _words[word]); button.Click += (_, _) => act();
        _lines.Add(_ => button.IsEnabled = !_working && (may?.Invoke() ?? true));
        (into ?? SheetActions).Children.Add(button); return button;
    }
    private LevelRow Level(string word, Func<(int Low, int High, int Slide, int Now)> now, Action<int> set, Func<int, string> say, Brush track, bool backwards = false, Func<bool>? may = null)
    {
        var row = Put(new LevelRow()); _rows.Add(row);
        row.Label.Text = _words[word]; row.Hint.FontSize = F(15);
        row.ColumnDefinitions[0].Width = new(104 * _text); row.ColumnDefinitions[2].Width = new(104 * (1 + (_text - 1) * 0.7));
        row.Value.SetResourceReference(StyleProperty, "Value"); row.Input.SetResourceReference(StyleProperty, "Field");
        row.Slider.SetResourceReference(BorderBrushProperty, "WellInk"); row.Value.SetResourceReference(ForegroundProperty, "WellInk");
        foreach (Control part in new Control[] { row.Slider, row.Value }) part.SetResourceReference(FocusVisualStyleProperty, "FocusOnWell");
        AutomationProperties.SetName(row.Slider, _words[word]); AutomationProperties.SetName(row.Value, _words[word] + ", " + _words["exact"]); AutomationProperties.SetName(row.Input, _words[word] + ", " + _words["exact"]);
        if (backwards) { row.Convert = v => now().Low + now().Slide - v; row.Slider.SmallChange = 50; row.Slider.LargeChange = 500; row.Slider.TickFrequency = 50; row.Slider.IsSnapToTickEnabled = true; }
        row.Range = () => { var n = now(); return (n.Low, n.High, n.Now, _words.Say("exact.range", n.Low, n.High)); };
        row.Asked = (v, _) => { set(v); _warned = false; PaintSheet(); };
        _lines.Add(_ => { var n = now(); row.Sync(n.Low, n.Slide, backwards ? n.Low + n.Slide - n.Now : n.Now, say(n.Now), !_working && (may?.Invoke() ?? true), _room.Plain ? _inks["Well"] : track, _inks["Well"]); });
        return row;
    }
    private TextBox Box(string word, Func<string> now, Action<string> set, Panel into, double width = 0, string? name = null)
    {
        var box = new TextBox { Text = now() }; box.SetResourceReference(StyleProperty, "Field"); if (width > 0) box.Width = width * (1 + (_text - 1) * 0.8);
        AutomationProperties.SetName(box, name ?? _words[word]); box.TextChanged += (_, _) => { set(box.Text); _warned = false; PaintSheet(); };
        _lines.Add(_ => box.IsEnabled = !_working); into.Children.Add(box); return box;
    }
    private string Why(MaterialSave result, string invalid, string changed = "save.changed") => _words[result switch
    {
        MaterialSave.Busy => "save.busy", MaterialSave.Changed => changed, MaterialSave.Unavailable => "save.unavailable", MaterialSave.Invalid => invalid, _ => "save.failed",
    }];
    /// <summary>Asks the host to save. The sheet closes only when the file has it; otherwise the draft stays, with the reason under it.</summary>
    private async void Commit(Func<Task<MaterialSave>> save, Func<string> said, Func<MaterialSave, string> why)
    {
        if (_working) return;
        _working = true; Foot(_words["saving"]); PaintSheet();
        MaterialSave result;
        try { result = await save(); } finally { _working = false; }
        if (_shutdown || _sheet == null) return;
        if (result != MaterialSave.Saved) { Foot(why(result)); RefreshState(); PaintSheet(); return; }
        string words = said(); _dirty = null; CloseSheet(); RefreshState(); Say(words);
    }
    /// <summary>For what the host has to go and find out. The answer only counts while the same sheet is still open.</summary>
    private async void Fetch<T>(string sheet, Task<T> asked, Action<T> take)
    {
        int opened = _opened; T answer;
        try { answer = await asked; } finally { if (opened == _opened) _working = false; }
        if (_shutdown || opened != _opened || _sheet != sheet) return;
        take(answer); Compose();
        // Put away while the monitor was answering: nobody is comparing, so the screens are given back.
        if (!Seen && sheet == "comfort") CloseSheet();
    }

    // ------------------------------------------------------------- the light of the modes

    private void LevelsSheet()
    {
        if (_levels == null) { _levels = _host.OpenLevels(); _levelDrafts = [.. _levels.Current.Select(l => new LevelDraft { Mode = l.Mode, Nits = l.Nits, Kelvin = l.Kelvin })]; }
        var known = _levels; var drafts = _levelDrafts!;
        _dirty = () => !drafts.Select(d => new MaterialLevel(d.Mode, d.Nits, d.Kelvin)).SequenceEqual(known.Current);
        Headline(_words["levels"]); Prose(_words["levels.why"]);
        for (int i = 0; i < drafts.Length; i++)
        {
            var draft = drafts[i]; var room = RoomPalette.Rooms[i * 2]; var first = known.BuiltIn[i];
            Heading(draft.Mode);
            var desk = Put(new DeskMiniature { Height = 112 * Math.Min(1.4, _text), Margin = new(0, 2, 0, 6) });
            var limit = Prose(""); limit.FontSize = F(15);
            _lines.Add(s =>
            {
                double At(MaterialDisplay d) => d.PeakNits > d.FloorNits ? (draft.Nits - d.FloorNits) * 100.0 / (d.PeakNits - d.FloorNits) : d.AskedPercent;
                int Shown(MaterialDisplay d) => (int)Math.Round(Math.Clamp(At(d), 0, 100));
                var able = s.Displays.Where(d => d.BrightnessSupported).ToArray();
                desk.Show(room, [.. s.Displays.Select(d => new SmallScreen(d.Bounds, d.BrightnessSupported ? d.NitsAt(Shown(d)) : null, draft.Kelvin, d.BrightnessSupported ? Shown(d) + "%" : "?"))], _text, _words[draft.Mode] + ": " + string.Join(_words["comma"], able.Select(d => _words.Say("screen.at", d.Name, Shown(d)))));
                desk.Visibility = s.Displays.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                string low = _words.List([.. able.Where(d => At(d) < -0.5).Select(d => d.Name)]), high = _words.List([.. able.Where(d => At(d) > 100.5).Select(d => d.Name)]);
                limit.Text = string.Join("\n", new[] { low.Length > 0 ? _words.Say("levels.low", low) : "", high.Length > 0 ? _words.Say("levels.high", high) : "" }.Where(t => t.Length > 0));
                limit.Visibility = limit.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            });
            // Above 400 nits few desks can follow, so the slider ends there. Any allowed number can still be typed.
            Level("brightness", () => (known.LowNits, known.HighNits, Math.Max(400, draft.Nits), draft.Nits), v => draft.Nits = v, v => _words.Say("nits", v), Frozen(new LinearGradientBrush(room.Glass(0, 0), room.Glass(1, 0), 0)));
            Level("warmth", () => (known.LowKelvin, known.HighKelvin, known.HighKelvin, draft.Kelvin), v => draft.Kelvin = v, _words.Kelvin, WarmTrack, backwards: true);
            var actions = Put(new WrapPanel { Margin = new(0, 6, 0, 0) });
            string use = _words.Say("levels.here", known.HereName);
            if (known.HereName.Length > 0)
            {
                var button = Act("levels.back", () =>
                {
                    // Asked again at this moment: the sheet may have been open for a while.
                    var light = _host.OpenLevels();
                    if (!light.HereKnown) { Foot(_words.Say("levels.unknown", light.HereName)); return; }
                    (draft.Nits, draft.Kelvin) = (light.HereNits, light.HereKelvin); _warned = false; PaintSheet();
                }, into: actions);
                ((TextBlock)button.Content).Text = use; AutomationProperties.SetName(button, _words[draft.Mode] + ", " + use);
            }
            var back = Act("levels.back", () => { (draft.Nits, draft.Kelvin) = (first.Nits, first.Kelvin); _warned = false; PaintSheet(); }, may: () => draft.Nits != first.Nits || draft.Kelvin != first.Kelvin, into: actions);
            AutomationProperties.SetName(back, _words[draft.Mode] + ", " + _words["levels.back"]);
        }
        Act("save", () => Commit(() => _host.SaveLevels([.. drafts.Select(d => new MaterialLevel(d.Mode, d.Nits, d.Kelvin))]), () => _words["levels.saved"], r => Why(r, "save.failed")), true, () => !Locked && _dirty?.Invoke() == true);
    }

    // ------------------------------------------------------------- the day of the desk

    private static bool ReadTime(string text, out int minute)
    {
        minute = 0; text = text.Trim().Replace('：', ':').Replace('.', ':');
        var parts = text.Split(':');
        if (parts.Length == 1 && text.Length is 3 or 4) parts = [text[..^2], text[^2..]];
        if (parts.Length is < 1 or > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hour) || hour > 23) return false;
        int past = 0;
        if (parts.Length == 2 && (parts[1].Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out past) || past > 59)) return false;
        minute = hour * 60 + past; return true;
    }
    private void ScheduleSheet()
    {
        if (_times == null) { _follow = _snapshot!.ScheduleOn; _times = [.. _host.OpenSchedule().Select(t => new TimeDraft { Mode = t.Mode, Used = t.Used, Minute = t.Minute })]; _savedTimes = Times(); _savedFollow = _follow; }
        var times = _times; bool wrong = false; var broken = new HashSet<string>();
        MaterialTime[] Times() => [.. _times!.Select(t => new MaterialTime(t.Mode, t.Used, t.Minute))];
        _dirty = () => _follow != _savedFollow || broken.Count > 0 || !Times().SequenceEqual(_savedTimes);
        Headline(_words["schedule.title"]);

        double inner = Sheet.Width - 62, ring = Math.Min(230, inner); bool beside = inner - ring - 24 >= 284 * _text;
        var both = Put(new Grid { Margin = new(0, 6, 0, 4) }); both.ColumnDefinitions.Add(new() { Width = beside ? new(ring + 24) : new(1, GridUnitType.Star) }); if (beside) both.ColumnDefinitions.Add(new());
        both.RowDefinitions.Add(new() { Height = GridLength.Auto }); both.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var dial = new DayDial { Width = ring, Height = ring, HorizontalAlignment = beside ? HorizontalAlignment.Left : HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, Margin = new(0, 0, 0, beside ? 0 : 14) };
        var rows = new StackPanel(); if (beside) Grid.SetColumn(rows, 1); else Grid.SetRow(rows, 1);
        both.Children.Add(dial); both.Children.Add(rows);
        SheetBody.Children.Remove(both);
        // The switch and the rows belong beside the ring, so they are built into their own column.
        Switch("schedule.follow", _ => _follow, on => { _follow = on; _warned = false; }, _ => !_working); Move(rows);
        var boxes = new Dictionary<string, TextBox>();
        foreach (var time in times)
        {
            var line = new DockPanel(); string name = _words[time.Mode];
            var box = Box("schedule", () => Words.Clock(time.Minute), text =>
            {
                if (ReadTime(text, out int minute)) { time.Minute = minute; broken.Remove(time.Mode); } else broken.Add(time.Mode);
            }, line, 92, _words.Say("schedule.time", name));
            box.MaxLength = 5; box.TextAlignment = TextAlignment.Center; box.Margin = new(12, 2, 0, 2); DockPanel.SetDock(box, Dock.Right); boxes[time.Mode] = box;
            void Neat() { broken.Remove(time.Mode); box.Text = Words.Clock(time.Minute); }
            box.LostKeyboardFocus += (_, _) => { if (ReadTime(box.Text, out _)) Neat(); };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down) || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
                int step = Keyboard.Modifiers == ModifierKeys.Shift ? 60 : 15;
                time.Minute = ((e.Key == Key.Up ? (time.Minute / step + 1) * step : (int)Math.Ceiling(time.Minute / (double)step) * step - step) + 1440) % 1440;
                Neat(); box.SelectAll(); e.Handled = true;
            };
            var spot = new System.Windows.Shapes.Ellipse { Width = 16, Height = 16, Fill = Ink.Brush(DayDial.Hue(time.Mode)), StrokeThickness = 2.5, Margin = new(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; spot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "WellInk");
            UIElement mark = _room.Plain ? new TextBlock { Text = DayDial.Number(time.Mode), FontWeight = FontWeights.Bold, Margin = new(2, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center } : spot;
            var used = new CheckBox { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, new TextBlock { Text = name, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center } } } };
            used.SetResourceReference(StyleProperty, "Switch"); AutomationProperties.SetName(used, name);
            used.Click += (_, _) => { time.Used = used.IsChecked == true; _warned = false; PaintSheet(); };
            _lines.Add(_ => { used.IsChecked = time.Used; used.IsEnabled = !_working; box.Opacity = time.Used ? 1 : 0.6; });
            line.Children.Add(used); rows.Children.Add(line);
        }
        Put(both);
        dial.Moved = (mode, minute) => { var time = times.First(t => t.Mode == mode); if (_working || time.Minute == minute) return; time.Minute = minute; broken.Remove(mode); boxes[mode].Text = Words.Clock(minute); PaintSheet(); };
        var now = Prose(""); now.FontWeight = FontWeights.Bold; Prose(_words["schedule.drag"] + (_words.Language == "en" ? " " : "") + _words["schedule.note"]);
        AutomationProperties.SetLiveSetting(now, AutomationLiveSetting.Polite);
        _lines.Add(s =>
        {
            var used = times.Where(t => t.Used).OrderBy(t => t.Minute).ToArray(); var clash = used.GroupBy(t => t.Minute).FirstOrDefault(g => g.Count() > 1);
            wrong = _follow && (used.Length == 0 || clash != null) || broken.Count > 0;
            dial.Show([.. used.Select(t => new MaterialSlot(t.Mode, t.Minute))], s.NowMinute, _inks["WellInk"].Color); dial.Opacity = _follow ? 1 : 0.45;
            string text;
            if (broken.Count > 0) text = _words["schedule.write"];
            else if (!_follow) text = _words["schedule.off"];
            else if (used.Length == 0) text = _words["schedule.none"];
            else if (clash != null) text = _words.Say("schedule.clash", _words[clash.First().Mode], _words[clash.Last().Mode]);
            else if (_host.Outlook(Times()) is { } o)
            {
                text = used.Length == 1 ? _words.Say("schedule.single", _words[o.Mode], Words.Clock(o.Since)) : _words.Say("schedule.now", _words[o.Mode], Words.Clock(o.Since), _words[o.Next], Words.Clock(o.NextAt));
                if (_dirty!() && (o.RequestsNow || o.Deferred)) text += (_words.Language == "en" ? " " : "") + (s.NightActive ? _words.Say("schedule.night", _words[o.Next], Words.Clock(o.NextAt)) : _words.Say(o.RequestsNow ? "schedule.asks" : "schedule.later", _words[o.Mode]));
            }
            else text = "";
            now.Text = text;
        });
        Act("save", () => Commit(() => _host.SaveSchedule(_follow, Times()), () => _words[_follow ? "schedule.saved" : "schedule.off"], r => Why(r, "schedule.write")), true, () => !Locked && !wrong && _dirty?.Invoke() == true);
    }
    private MaterialTime[] _savedTimes = []; private bool _savedFollow;
    /// <summary>Takes the part that was put into the sheet last and stands it in a column of its own.</summary>
    private void Move(Panel into) { var last = SheetBody.Children[^1]; SheetBody.Children.Remove(last); into.Children.Add(last); }

    // ------------------------------------------------------------- an estimate

    private void EstimateSheet()
    {
        var d = Find(_about); string name = d?.Name ?? "";
        Headline(_words.Say("estimate.title", name));
        if (_estimate is not { } known)
        {
            Prose(_words["comfort.reading"]);
            Fetch("estimate", _host.OpenEstimate(_about, _snapshot!.Generation), found =>
            {
                if (found == null) { CloseSheet(); Say(_words["estimate.unreadable"]); return; }
                _estimate = found; (_peak, _floor, _measured, _origin) = (found.Peak.ToString(CultureInfo.InvariantCulture), found.Floor.ToString(CultureInfo.InvariantCulture), found.Measured, found.Note);
            });
            return;
        }
        static bool Whole(string text, out int value) => int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
        bool Fine(out int peak, out int floor) => Whole(_peak, out peak) & Whole(_floor, out floor) && peak > 0 && floor < peak;
        _dirty = () => !(Fine(out int p, out int f) && p == known.Peak && f == known.Floor && _measured == known.Measured && _origin == known.Note);
        Prose(_words.Say("estimate.why", known.Model.Length > 0 ? known.Model : name)); Prose(_words["estimate." + known.Source]);
        var shown = Put(new DeskMiniature { Height = 104 * Math.Min(1.4, _text), Margin = new(0, 6, 0, 8) });
        TextBox Number(string word, Func<string> now, Action<string> set)
        {
            var line = Put(new DockPanel { Margin = new(0, 3, 0, 3) });
            var box = Box(word, now, set, line, 116); box.MaxLength = 6; DockPanel.SetDock(box, Dock.Right); box.Margin = new(12, 0, 0, 0);
            line.Children.Add(new TextBlock { Text = _words[word], FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }); return box;
        }
        Number("estimate.floor", () => _floor, v => _floor = v); Number("estimate.peak", () => _peak, v => _peak = v);
        var bad = Prose(""); bad.FontWeight = FontWeights.Bold; bad.Text = _words["estimate.bad"]; AutomationProperties.SetLiveSetting(bad, AutomationLiveSetting.Polite);
        _lines.Add(s =>
        {
            bool fine = Fine(out int peak, out int floor); bad.Visibility = fine ? Visibility.Collapsed : Visibility.Visible;
            // The same glass three times: at 0, 50 and 100 percent.
            var parts = new[] { 0, 50, 100 }; double At(int p) => floor + ((double)peak - floor) * p / 100;
            shown.Show(Wall(s), [.. parts.Select((p, i) => new SmallScreen(new(i * 2300, 0, 1700, 1000), fine ? At(p) : null, 6500, p + "%"))], _text, fine ? string.Join(_words["comma"], parts.Select(p => p + "%: " + _words.Say("nits", Math.Round(At(p))))) : _words["estimate.bad"]);
        });
        Switch("estimate.measured", _ => _measured, on => { _measured = on; _warned = false; }, _ => !_working);
        Prose(_words["estimate.note"]).Margin = new(0, 10, 0, 4); var note = Box("estimate.note", () => _origin, v => _origin = v, SheetBody);
        note.TextAlignment = TextAlignment.Left; note.TextWrapping = TextWrapping.Wrap; note.AcceptsReturn = true; note.MinHeight = 76; note.VerticalContentAlignment = VerticalAlignment.Top; note.FontSize = F(16); note.FontWeight = FontWeights.Medium; note.SetResourceReference(FontFamilyProperty, "Body"); note.Padding = new(0, 6, 0, 6);
        if (known.Removable) Prose(_words.Say("estimate.then", known.FallbackPeak, known.FallbackFloor));
        void Save(bool remove) => Commit(() => { Fine(out int p, out int f); return _host.SaveEstimate(known, p, f, _measured, _origin, remove); }, () => _words.Say("estimate.saved", name), r => Why(r, "estimate.bad", "estimate.changed"));
        Act("save", () => Save(false), true, () => Fine(out _, out _) && _dirty?.Invoke() == true);
        if (known.Removable) Act("estimate.forget", () => Save(true));
    }

    // ------------------------------------------------------------- a remembered light

    private void ComfortSheet()
    {
        var d = Find(_about); Headline(_words["comfort.title"]);
        if (_comfort is not { } first)
        {
            Prose(_words["comfort.reading"]); _working = true;
            Fetch("comfort", _host.OpenComfort(_about, _snapshot!.Generation), found => _comfort = found);
            return;
        }
        Prose(_words["comfort.why"]);
        var small = d?.Bounds ?? new(0, 0, 1600, 1000);
        void Side(string word, Func<MaterialComfort, MaterialComfortLight?> which)
        {
            Heading(word); var line = Put(new DockPanel { Margin = new(0, 4, 0, 4) });
            var glass = new DeskMiniature { Width = 132 * Math.Min(1.3, _text), Height = 88 * Math.Min(1.3, _text), Margin = new(0, 0, 16, 0) };
            var facts = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(glass); line.Children.Add(facts);
            _lines.Add(s =>
            {
                var light = which(_comfort!); int percent = (int)Math.Round(light?.Brightness ?? 0);
                facts.Text = light == null ? _words["comfort.nothing"] : string.Join("\n", new[]
                {
                    light.Brightness is double b ? $"{_words["brightness"]} {b:0}%" : "", light.Contrast is double c ? $"{_words["contrast"]} {c:0}%" : "", $"{_words["warmth"]} {_words.Kelvin(light.Kelvin)}", light.Picture,
                }.Where(t => t.Length > 0));
                glass.Show(Wall(s), [new(small, light?.Brightness == null ? null : d?.NitsAt(percent), light?.Kelvin ?? 6500, light == null ? "" : light.Brightness == null ? "?" : percent + "%")], _text, _words[word] + ": " + facts.Text.Replace("\n", _words["comma"]));
            });
        }
        Side("comfort.now", c => c.Now); Side("comfort.mine", c => c.Remembered);
        void Step(MaterialComfortStep step, string picture = "")
        {
            if (_working) return;
            _working = true; Foot(_words["comfort.reading"]); PaintSheet(); int opened = _opened;
            Finish(_host.Comfort(step, picture), opened);
        }
        async void Finish(Task<MaterialComfort> asked, int opened)
        {
            MaterialComfort said;
            try { said = await asked; } finally { _working = false; }
            if (_shutdown || opened != _opened) return;
            _comfort = said; RefreshState(); PaintSheet(); Foot(said.Problem.Length + said.Done.Length > 0 ? _words[said.Problem + said.Done] : "");
            // The window was put away while the monitor was answering. The screens are not kept waiting for it.
            if (!Seen) CloseSheet();
        }
        // The way back stays open when the last reading failed; that is when it is needed.
        var ways = Put(new WrapPanel { Margin = new(0, 12, 0, 0) });
        Act("comfort.go", () => Step(MaterialComfortStep.Restore), may: () => _comfort?.Remembered != null, into: ways);
        Act("comfort.undo", () => Step(MaterialComfortStep.Previous), may: () => _comfort?.Before != null, into: ways);
        Act("comfort.again", () => { if (first.Now == null && _comfort?.Now == null && first.Problem == "comfort.later") { _comfort = null; Compose(); } else Step(MaterialComfortStep.Read); }, into: ways);
        if (first.Pictures.Count > 0)
        {
            Heading("comfort.picture");
            Choice(_words["comfort.picture"], first.Pictures.Select(p => (p, p)), _ => _comfort?.Now?.Picture ?? "", p => Step(MaterialComfortStep.Picture, p), _ => !_working && _comfort?.Now != null);
        }
        Act("remember", () => Step(MaterialComfortStep.Remember), true, () => _comfort?.MayRemember == true && !Locked);
        Foot(first.Problem.Length > 0 ? _words[first.Problem] : "");
    }

    // ------------------------------------------------------------- the monitor's own controls

    private string OfferName(MaterialOffer o) => Words.All.ContainsKey($"vcp.{o.Code:X2}") ? _words[$"vcp.{o.Code:X2}"] : o.Name;
    private string OfferValue(MaterialOffer o, int value, string name) => name.Length == 0 ? _words.Say("vcp.unlisted", value) : Words.All.ContainsKey($"vcp.{o.Code:X2}.{value:X2}") ? _words[$"vcp.{o.Code:X2}.{value:X2}"] : name;
    private void OffersSheet()
    {
        var d = Find(_about); Headline(_words.Say("offers.title", d?.Name ?? ""));
        if (_offers == null)
        {
            Prose(_words["offers.wait"]);
            // Only a question, so it may be walked away from.
            Fetch("offers", _host.LoadOffers(_about, _snapshot!.Generation), found => { if (found == null) { CloseSheet(); Say(_words["offers.gone"]); } else _offers = found; });
            return;
        }
        if (_offers.Count == 0) { Prose(_words["offers.none"]); return; }
        Prose(_words["offers.note"]);
        void Ask(MaterialOffer o, int value) { _host.SetOffer(_about, _snapshot!.Generation, o.Code, value); if (o.Kind != MaterialOfferKind.Press) _offered[o.Code] = value; RefreshState(); PaintSheet(); }
        foreach (var offer in _offers)
        {
            var o = offer; string name = OfferName(o); int Now() => _offered.GetValueOrDefault(o.Code, o.Now);
            if (o.Kind == MaterialOfferKind.Range)
            {
                var row = Level("brightness", () => (0, o.Max, o.Max, Now()), v => { if (v != Now() && !_rows.Any(r => r.Slider.IsMouseCaptureWithin)) Ask(o, v); }, v => v.ToString(CultureInfo.InvariantCulture), Frozen(new LinearGradientBrush(Ink.Hex("#E8D3BE"), Ink.Hex("#C77F6A"), 0)));
                row.Label.Text = name; AutomationProperties.SetName(row.Slider, name); AutomationProperties.SetName(row.Value, name + ", " + _words["exact"]); AutomationProperties.SetName(row.Input, name + ", " + _words["exact"]);
                continue;
            }
            // Something that cannot simply be undone asks once more, right where it was pressed.
            int wanted = 0; var sure = new StackPanel { Visibility = Visibility.Collapsed, Margin = new(0, 4, 0, 4) }; var question = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold, Margin = new(0, 0, 0, 8) };
            var answers = new WrapPanel(); IInputElement? from = null;
            void Close() { sure.Visibility = Visibility.Collapsed; PaintSheet(); from?.Focus(); }
            Act("offers.sure", () => { int v = wanted; Close(); Ask(o, v); }, into: answers); var leave = Act("offers.leave", Close, into: answers);
            sure.Children.Add(question); sure.Children.Add(answers);
            void Wish(int value, string said)
            {
                if (!o.Risky) { Ask(o, value); return; }
                wanted = value; from = Keyboard.FocusedElement; question.Text = Words.All.ContainsKey($"vcp.{o.Code:X2}.ask") ? _words.Say($"vcp.{o.Code:X2}.ask", said) : said; sure.Visibility = Visibility.Visible; PaintSheet(); leave.Focus(); sure.BringIntoView();
            }
            if (o.Kind == MaterialOfferKind.Choice)
            {
                Section(name);
                Choice(name, o.Values.Select(v => (OfferValue(o, v.Value, v.Name), v.Value.ToString(CultureInfo.InvariantCulture))), _ => Now().ToString(CultureInfo.InvariantCulture), v => { int value = int.Parse(v, CultureInfo.InvariantCulture); if (value != Now()) Wish(value, OfferValue(o, value, o.Values.First(x => x.Value == value).Name)); }, s => !s.Reading);
            }
            else { var press = Go("exact", () => Wish(1, name), leaves: false); ((DockPanel)press.Content).Children.OfType<TextBlock>().Last().Text = name; AutomationProperties.SetName(press, name); }
            Put(sure);
        }
    }

    // ------------------------------------------------------------- a shortcut

    private void ShortcutSheet()
    {
        var d = Find(_about); string name = d?.Name ?? "", saved = d?.Shortcut ?? ""; if (_keys.Length == 0) _keys = saved;
        Headline(_words.Say("shortcut.title", name)); Prose(_words["shortcut.why"]);
        var box = new TextBox { IsReadOnly = true, IsReadOnlyCaretVisible = false, Text = _keys.Length > 0 ? _keys : _words["shortcut.press"], TextAlignment = TextAlignment.Center, MinHeight = 76 * Math.Min(1.4, _text), Margin = new(0, 14, 0, 8), TextWrapping = TextWrapping.Wrap };
        box.SetResourceReference(StyleProperty, "Field"); InputMethod.SetIsInputMethodEnabled(box, false); AutomationProperties.SetName(box, _words["shortcut.press"]); AutomationProperties.SetLiveSetting(box, AutomationLiveSetting.Assertive);
        box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key }; var held = Keyboard.Modifiers;
            // Tab and Esc keep their meaning, and Alt+F4 closes windows everywhere.
            if (held is ModifierKeys.None or ModifierKeys.Shift && key is Key.Tab or Key.Escape || held == ModifierKeys.Alt && key == Key.F4) return;
            e.Handled = true; if (_working) return;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            string? text = _host.ShortcutText(KeyInterop.VirtualKeyFromKey(key), held.HasFlag(ModifierKeys.Control), held.HasFlag(ModifierKeys.Alt), held.HasFlag(ModifierKeys.Shift));
            if (text == null) { box.Text = _words["shortcut.need"]; _keys = saved; } else box.Text = _keys = text;
            _warned = false; Foot(""); PaintSheet();
        };
        Put(box);
        void Save(string keys) => Commit(() => _host.SaveShortcut(_about, _snapshot!.Generation, keys), () => keys.Length == 0 ? _words.Say("shortcut.cleared", name) : _words.Say("shortcut.saved", keys, name),
            r => r == MaterialSave.Taken ? _words.Say("shortcut.taken", keys) : r == MaterialSave.Unavailable && !Locked ? _words.Say("shortcut.held", keys, name) : Why(r, "shortcut.need"));
        _dirty = () => _keys != saved;
        Act("save", () => Save(_keys), true, () => _keys != saved && !Locked);
        if (saved.Length > 0) Act("shortcut.clear", () => Save(""), may: () => !Locked);
        Dispatcher.BeginInvoke(() => { if (_sheet == "shortcut") box.Focus(); });
    }

    // ------------------------------------------------------------- to read and to copy

    private void Copy(string text)
    {
        try { Clipboard.SetText(text); Foot(_words["copied"]); }
        // Another program may hold the clipboard. Its message can contain private paths, so only the fact is said.
        catch (System.Runtime.InteropServices.ExternalException) { Foot(_words["copy.failed"]); }
    }
    private void ReportSheet()
    {
        Headline(_words["help.report"]); Prose(_words["report.why"]);
        string report = _host.Report();
        var box = new TextBox { Text = report, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, TextAlignment = TextAlignment.Left, FontSize = F(15), FontWeight = FontWeights.Medium, Margin = new(0, 8, 0, 0), Padding = new(0, 8, 0, 8), Language = System.Windows.Markup.XmlLanguage.GetLanguage("en") };
        box.SetResourceReference(StyleProperty, "Field"); box.SetResourceReference(FontFamilyProperty, "Body"); AutomationProperties.SetName(box, _words["help.report"]); Put(box);
        Act("report.copy", () => Copy(report), true);
    }
    internal const string AuthorPage = "https://github.com/snowyukitty";
    internal static Action<string> OpenPage = page => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true })?.Dispose();
    private void AboutSheet()
    {
        Headline(_words["about"]);
        Section(_words.Say("about.version", _host.Version)); Prose(_words.Say("about.build", _host.Build)).FontSize = F(15);
        Prose(_words["about.made"]); Prose(_words["about.what"]); Prose(_words["about.files"]); Prose(_words["about.licence"]);
        Act("about.snowy", () =>
        {
            // The browser goes there, and only because this was pressed. LumenDeck itself never does.
            try { OpenPage(AuthorPage); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Foot(AuthorPage); }
        });
        Act("about.copy", () => Copy($"LumenDeck {_host.Version}{Environment.NewLine}Build: {_host.Build}"));
    }
    private void GuideSheet()
    {
        Headline(_words["comfort.guide"]); Prose(_words["guide.why"]);
        foreach (string part in new[] { "bright", "modes", "night", "rest", "number", "source" }) { Heading("guide." + part); Prose(_words["guide." + part + ".say"]); }
    }
}
