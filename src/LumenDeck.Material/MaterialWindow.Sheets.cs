using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>One step behind the picture: everything that is not the light itself, on paper from the right.</summary>
public partial class MaterialWindow
{
    private string? _sheet;
    private IInputElement? _opener;
    /// <summary>What each line of the open sheet shows, brought up to date with every snapshot.</summary>
    private readonly List<Action<MaterialSnapshot>> _lines = [];
    private LevelRow? _contrast;

    internal void OpenSheet(string kind)
    {
        RefreshState();
        if (_snapshot == null || kind is "more" or "estimate" or "comfort" or "offers" or "shortcut" && Selected == null || _sheet != null && !MayLeave()) return;
        if (_sheet == null) _opener = Keyboard.FocusedElement; else if (_sheet == "comfort") _host.CloseComfort();
        ForgetDrafts(); _sheet = kind; _about = _snapshot.SelectedKey ?? ""; Compose();
    }
    /// <summary>Writes the open sheet. A draft that is already there is shown again.</summary>
    private void Compose()
    {
        if (_sheet is not { } kind || _snapshot == null) return;
        _opened++; _lines.Clear(); _rows.Clear(); SheetBody.Children.Clear(); SheetActions.Children.Clear(); _contrast = null; Foot("");
        FitSheet();
        if (NameScope.GetNameScope(this)?.FindName("Contrast") != null) foreach (string part in new[] { "", "Value", "Input", "Hint" }) UnregisterName("Contrast" + part);
        switch (kind) { case "settings": Settings(); break; case "more": More(); break; case "help": HelpSheet(); break; case "keys": Keys(); break;
            case "levels": LevelsSheet(); break; case "schedule": ScheduleSheet(); break; case "estimate": EstimateSheet(); break; case "comfort": ComfortSheet(); break; case "offers": OffersSheet(); break;
            case "shortcut": ShortcutSheet(); break; case "report": ReportSheet(); break; case "about": AboutSheet(); break; case "guide": GuideSheet(); break; default: throw new ArgumentException("No sheet called " + kind); }
        SheetActions.Visibility = SheetActions.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Sheet.Visibility = Scrim.Visibility = Visibility.Visible; Desktop.IsEnabled = false;
        SheetScroll.ScrollToTop(); PaintSheet(); Pace(_snapshot);
        var title = (TextBlock)SheetBody.Children[0]; title.Focusable = true; title.FocusVisualStyle = null; title.Focus();
    }
    internal void CloseSheet()
    {
        if (_sheet == null || !MayLeave()) return;
        if (_sheet == "comfort") _host.CloseComfort();
        ForgetDrafts(); _opened++; _sheet = null; _lines.Clear(); _rows.Clear(); Sheet.Visibility = Scrim.Visibility = Visibility.Collapsed; Desktop.IsEnabled = true;
        (_opener ?? SettingsButton).Focus(); _opener = null;
    }
    private void SheetCloseClick(object sender, RoutedEventArgs e) => CloseSheet();
    private void ScrimClick(object sender, MouseButtonEventArgs e) => CloseSheet();
    /// <summary>The day needs room for its ring beside the times; everything else reads better narrow.</summary>
    private void FitSheet() => Sheet.Width = Math.Min((_sheet == "schedule" ? 600 : 456) * _text, _room.Layout.Width - 20);
    private void PaintSheet() { if (_sheet != null && _snapshot is { } s) foreach (var line in _lines.ToArray()) line(s); }
    private static bool MaySave(MaterialSnapshot s) => !s.SavePending && !s.PreferencesLocked;

    // ------------------------------------------------------------- the parts of a sheet

    private T Put<T>(T element) where T : UIElement { SheetBody.Children.Add(element); return element; }
    private TextBlock Headline(string text)
    {
        var title = new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = F(28), TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 40, 6) };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "Head"); AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        return Put(title);
    }
    private void Heading(string word) => Section(_words[word]);
    private void Section(string text)
    {
        var head = new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = F(18), TextWrapping = TextWrapping.Wrap, Margin = new(0, 20, 0, 5) };
        head.SetResourceReference(TextBlock.FontFamilyProperty, "Head"); AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
        Put(head);
    }
    private TextBlock Prose(string text) => Put(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 6) });
    /// <summary>A line that leads somewhere. The value at its end is optional.</summary>
    private Button Go(string word, Action act, Func<MaterialSnapshot, string>? value = null, Func<MaterialSnapshot, bool>? may = null, bool leaves = true)
    {
        var small = new TextBlock { FontSize = F(15), VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 0, 0) };
        var arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L5,5 L0,10"), StrokeThickness = 2.5, Margin = new(11, 1, 2, 0), VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "WellInk"); DockPanel.SetDock(arrow, Dock.Right);
        var line = new DockPanel(); line.Children.Add(arrow); DockPanel.SetDock(small, Dock.Right); line.Children.Add(small);
        line.Children.Add(new TextBlock { Text = _words[word], TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var row = new Button { Content = line }; row.SetResourceReference(StyleProperty, "Row"); AutomationProperties.SetName(row, _words[word]);
        row.Click += (_, _) => { if (leaves) CloseSheet(); act(); };
        _lines.Add(s => { small.Text = value?.Invoke(s) ?? ""; row.IsEnabled = may?.Invoke(s) ?? true; AutomationProperties.SetItemStatus(row, small.Text); });
        return Put(row);
    }
    private void Switch(string word, Func<MaterialSnapshot, bool> on, Action<bool> set, Func<MaterialSnapshot, bool>? may = null)
    {
        var box = new CheckBox { Content = new TextBlock { Text = _words[word], TextWrapping = TextWrapping.Wrap } };
        box.SetResourceReference(StyleProperty, "Switch"); AutomationProperties.SetName(box, _words[word]);
        // The switch shows what is saved, so it goes back if the save is refused.
        box.Click += (_, _) => { bool wanted = box.IsChecked == true; set(wanted); PaintSheet(); };
        _lines.Add(s => { box.IsChecked = on(s); box.IsEnabled = (may ?? MaySave)(s); });
        Put(box);
    }
    private void Choice(string name, IEnumerable<(string Label, string Value)> options, Func<MaterialSnapshot, string> now, Action<string> set, Func<MaterialSnapshot, bool>? may = null)
    {
        var panel = Put(new WrapPanel { Margin = new(0, 2, 0, 0) }); AutomationProperties.SetName(panel, name);
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Once); KeyboardNavigation.SetDirectionalNavigation(panel, KeyboardNavigationMode.Cycle);
        foreach (var (label, value) in options)
        {
            var pick = new RadioButton { Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = Math.Max(120, Sheet.Width - 100) }, GroupName = name + SheetBody.Children.Count };
            pick.SetResourceReference(StyleProperty, "Pick"); AutomationProperties.SetName(pick, name + ", " + label);
            pick.Click += (_, _) => { set(value); PaintSheet(); };
            _lines.Add(s => { pick.IsChecked = now(s) == value; pick.IsEnabled = (may ?? MaySave)(s); });
            panel.Children.Add(pick);
        }
    }

    // ------------------------------------------------------------- settings

    private void Settings()
    {
        Headline(_words["settings"]);
        var trouble = Prose(""); trouble.FontWeight = FontWeights.Bold;
        _lines.Add(s => { trouble.Text = s.PreferencesLocked ? _words["save.locked"] : ""; trouble.Visibility = s.PreferencesLocked ? Visibility.Visible : Visibility.Collapsed; });
        Heading("room");
        Choice(_words["room"], [(_words["room.light"], "light"), (_words["room.day"], "day"), (_words["room.night"], "night")], s => s.Room, v => Send(MaterialAction.Room, v == "day" ? 1 : v == "night" ? 2 : 0));
        Switch("moths", s => s.Moths, on => Send(MaterialAction.Moths, on ? 1 : 0));
        Heading("language");
        Choice(_words["language"], [("English", "en"), ("日本語", "ja"), ("繁體中文", "zh-Hant")], s => s.Language, v =>
        {
            Send(MaterialAction.Language, v == "ja" ? 1 : v == "zh-Hant" ? 2 : 0); _reopen = true;
        });
        // The words of an open sheet are part of it, so a saved change of language opens it again.
        string spoken = _words.Language; _lines.Add(s => { if (s.Language == spoken || !_reopen) return; _reopen = false; Dispatcher.BeginInvoke(() => { if (_sheet == "settings") OpenSheet("settings"); }); });
        Heading("modes");
        Go("levels", () => OpenSheet("levels"), s => _words.Say("nits", string.Join(" · ", s.LevelNits)), leaves: false);
        Go("schedule", () => OpenSheet("schedule"), s => _words[s.ScheduleOn ? "on" : "off"], leaves: false);
        Go("warmth.off", () => Send(MaterialAction.WarmthOff), may: s => !s.Reading && s.Displays.Count > 0);
        Heading("saver"); Prose(_words["saver.keep"]);
        bool Free(MaterialSnapshot s) => MaySave(s) && !s.Reading && !s.NightActive;
        Choice(_words["saver.keep"], _snapshot!.Displays.Select(d => (d.Name, d.Key)), s => s.WorkKey, key => Send(MaterialAction.WorkDisplay, key: key), Free);
        Prose(_words["saver.level"]);
        Choice(_words["saver.level"], Enumerable.Range(0, 6).Select(p => (p + "%", p.ToString())), s => s.NightBrightnessPercent.ToString(), v => Send(MaterialAction.NightBrightness, int.Parse(v), _snapshot.WorkKey), s => Free(s) && s.WorkKey != null);
        Prose(_words["saver.minimum"]);
        Heading("starting");
        Switch(_snapshot.Startup.HasValue ? "startup" : "startup.unknown", s => s.Startup == true, on => Send(MaterialAction.Startup, on ? 1 : 0), s => MaySave(s) && s.Startup.HasValue);
        Switch("hidden", s => s.StartMinimised, on => Send(MaterialAction.StartMinimised, on ? 1 : 0));
        Switch("stay", s => s.KeepRunning, on => Send(MaterialAction.KeepRunning, on ? 1 : 0));
        Switch("reapply", s => s.ReapplyWarmth, on => Send(MaterialAction.ReapplyWarmth, on ? 1 : 0));
        Heading("help");
        Go("rescan", () => Send(MaterialAction.Refresh), _ => "F5", s => !s.Reading);
        Go("keyboard", () => OpenSheet("keys"), _ => "F1", leaves: false);
        Go("help.title", () => OpenSheet("help"), leaves: false);
        Go("comfort.guide", () => OpenSheet("guide"), leaves: false);
        Go("save.retry", () => Send(MaterialAction.RetrySave), may: MaySave);
        Go("about", () => OpenSheet("about"), leaves: false);
        Go("classic", () => Send(MaterialAction.Classic), may: MaySave);
        Go("exit", () => Send(MaterialAction.Exit), may: s => !s.SavePending);
    }
    private bool _reopen;

    // ------------------------------------------------------------- more for this screen

    private void More()
    {
        var d = Selected!; string key = d.Key; bool Here(MaterialSnapshot s) => !s.Reading;
        MaterialDisplay Now(MaterialSnapshot s) => s.Displays.FirstOrDefault(m => m.Key == key) ?? d;
        Headline(d.Name);
        Heading("only");
        var modes = Put(new WrapPanel());
        foreach (var (word, action) in new[] { ("Day", MaterialAction.PresetDay), ("Evening", MaterialAction.PresetEvening), ("Night", MaterialAction.PresetNight), ("Custom", MaterialAction.Custom) })
        {
            var button = new Button { Content = _words[word], Margin = new(0, 0, 6, 6) }; button.SetResourceReference(StyleProperty, "Line"); button.SetResourceReference(ForegroundProperty, "WellInk"); button.SetResourceReference(BorderBrushProperty, "WellInk");
            button.SetResourceReference(FocusVisualStyleProperty, "FocusOnWell");
            button.Click += (_, _) => { CloseSheet(); Send(action, key: key); }; modes.Children.Add(button);
        }
        if (d.ContrastSupported)
        {
            Heading("contrast");
            _contrast = Put(new LevelRow()); Register(_contrast, "Contrast"); _contrast.Hint.FontSize = F(15); _contrast.ColumnDefinitions[0].Width = new(0); _contrast.ColumnDefinitions[2].Width = new(104 * _text); _contrast.Slider.Margin = new(0, 0, 10, 0);
            _contrast.Slider.SetResourceReference(BorderBrushProperty, "WellInk"); _contrast.Slider.SetResourceReference(FocusVisualStyleProperty, "FocusOnWell");
            _contrast.Value.SetResourceReference(ForegroundProperty, "WellInk"); _contrast.Value.SetResourceReference(FocusVisualStyleProperty, "FocusOnWell");
            foreach (UIElement part in new UIElement[] { _contrast.Slider, _contrast.Value, _contrast.Input }) AutomationProperties.SetName(part, _words["contrast"]);
            _contrast.Asked = (v, live) => Ask(MaterialAction.Contrast, v, live, key);
            _contrast.Range = () => Find(key) is { ContrastSupported: true } m ? (m.ContrastMin, m.ContrastMax, m.Contrast, _words.Say("exact.range", m.ContrastMin, m.ContrastMax)) : null;
            Brush track = _room.Plain ? _inks["Well"] : Frozen(new LinearGradientBrush(Ink.Hex("#8D8290"), Colors.White, 0));
            var row = _contrast; _lines.Add(s => { var m = Now(s); row.Sync(m.ContrastMin, m.ContrastMax, m.Contrast, m.Contrast.ToString(System.Globalization.CultureInfo.InvariantCulture), Here(s) && m.ContrastSupported, track, _inks["Well"]); });
        }
        Heading("comfort");
        Go("comfort.open", () => OpenSheet("comfort"), s => Now(s).RememberedPercent is int p ? p + "%" : "", s => Here(s) && !s.NightActive, leaves: false);
        Heading("estimate");
        var light = Prose(""); _lines.Add(s => { var m = Now(s); light.Text = NitsOf(m) is double nits ? _words.Say(m.Guess ? "estimate.guess" : "estimate.own", Math.Round(m.Blanked ? 0 : nits)) : _words["estimate.none"]; });
        Go("estimate.edit", () => OpenSheet("estimate"), may: Here, leaves: false);
        Go("estimate.use", () => OpenSheet("levels"), may: Here, leaves: false);
        if (d.BrightnessSupported) Switch("mention", s => !Now(s).BrightIsFine, on => Send(MaterialAction.BrightIsFine, on ? 0 : 1, key));
        Heading("offers");
        Go("offers.open", () => OpenSheet("offers"), may: Here, leaves: false);
        Go("shortcut", () => OpenSheet("shortcut"), s => Now(s).Shortcut is { Length: > 0 } keys ? keys : _words["shortcut.none"], Here, leaves: false);
    }

    // ------------------------------------------------------------- help

    private void HelpSheet()
    {
        Headline(_words["help.title"]); Prose(_words["help.why"]);
        foreach (string word in new[] { "help.menu", "help.road", "help.moment", "help.tv" }) Prose(_words[word]).Margin = new(0, 8, 0, 6);
        Go("help.report", () => OpenSheet("report"), leaves: false).Margin = new(-10, 12, -10, 0);
    }
    private void Keys()
    {
        Headline(_words["keyboard"]);
        foreach (var (keys, word) in new[] { ("↑  ↓", "key.glass"), ("←  →", "key.warm"), ("F2", "key.exact"), ("Page Up  Page Down", "key.cord"), ("Ctrl + Page Down", "key.next"), ("F5", "key.rescan"), ("F1", "key.help") })
        {
            var cap = new Border { CornerRadius = new(7), Padding = new(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 12, 0, 3), Child = new TextBlock { Text = keys, FontWeight = FontWeights.Bold, FontSize = F(15) } };
            cap.SetResourceReference(Border.BackgroundProperty, "WellInk"); ((TextBlock)cap.Child).SetResourceReference(TextBlock.ForegroundProperty, "Well");
            Put(cap); Prose(_words[word]);
        }
    }
}
