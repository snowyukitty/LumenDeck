using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>Typefaces that travel with the app, with Windows fonts behind them for Japanese, Chinese and monitor names.</summary>
internal static class DeskType
{
    private const string Folder = "/LumenDeck.Material;component/fonts/#";
    private static readonly Uri Base = new("pack://application:,,,/");
    internal static FontFamily Head(string language) => new(Base, language == "ja"
        ? Folder + "Bricolage Grotesque, BIZ UDPGothic, Yu Gothic UI, Segoe UI"
        : Folder + "Bricolage Grotesque, " + Folder + "LXGW Marker Gothic, Microsoft JhengHei UI, Yu Gothic UI, Segoe UI");
    internal static FontFamily Body(string language) => new(Base, language == "zh-Hant"
        ? Folder + "Atkinson Hyperlegible Next, Microsoft JhengHei UI, Yu Gothic UI, Segoe UI"
        : Folder + "Atkinson Hyperlegible Next, BIZ UDPGothic, Yu Gothic UI, Microsoft JhengHei UI, Segoe UI");
}

/// <summary>Something in the picture that a hand, the keyboard or a screen reader can move along a range.</summary>
internal abstract class DeskHandle : FrameworkElement
{
    internal string Label = "", Said = "", Help = "";
    internal double Low, High = 100, Now;
    internal Action<double>? Moved;
    internal Action? Pressed;
    protected DeskHandle()
    {
        Focusable = true; FocusVisualStyle = null;
        Stylus.SetIsPressAndHoldEnabled(this, false); Stylus.SetIsFlicksEnabled(this, false);
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    internal void Tell(string label, string said, double low, double high, double now)
    {
        bool moved = now != Now; double old = Now;
        (Label, Said, Low, High, Now) = (label, said, low, high, now);
        if (moved && UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, old, now);
    }
    private sealed class Peer(DeskHandle owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider, IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => owner.GetType().Name;
        protected override string GetNameCore() => owner.Label;
        protected override string GetHelpTextCore() => owner.Help;
        protected override string GetItemStatusCore() => owner.Said;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        public override object GetPattern(PatternInterface pattern) => pattern is PatternInterface.RangeValue || pattern == PatternInterface.Invoke && owner.Pressed != null ? this : base.GetPattern(pattern);
        public bool IsReadOnly => !owner.IsEnabled || owner.Moved == null;
        public double LargeChange => 10;
        public double SmallChange => 1;
        public double Maximum => owner.High;
        public double Minimum => owner.Low;
        public double Value => owner.Now;
        public void SetValue(double value) { if (!owner.IsEnabled) throw new ElementNotEnabledException(); owner.Moved?.Invoke(Math.Clamp(value, owner.Low, owner.High)); }
        public void Invoke() { if (!owner.IsEnabled) throw new ElementNotEnabledException(); owner.Pressed?.Invoke(); }
    }
}

/// <summary>What stands on one glass. The numeral is hollow until the screen has said it back.</summary>
internal sealed record GlassFace(string Big, string Unit, string Small, bool Hollow, bool Words, bool Plate, Color Ink, Color PlateInk, Color PlateFill);

/// <summary>One screen, as a thing to take hold of: up and down is brightness, sideways is warmth.</summary>
internal sealed class GlassPane : DeskHandle
{
    internal required string Key { get; init; }
    internal FontFamily Head = new("Segoe UI"), Body = new("Segoe UI");
    private GlassFace? _face;
    internal GlassFace? Face { get => _face; set { if (_face == value) return; _face = value; InvalidateVisual(); } }
    /// <summary>Drag from where it was taken: up is positive. The axis is decided by the first few pixels.</summary>
    internal Action<GlassPane>? Taken; internal Action<GlassPane, char, double>? Dragged; internal Action<GlassPane, bool>? Released;
    private Point _from; private char _axis; private double _textScale = 1;
    internal double TextScale { get => _textScale; set { if (_textScale == value) return; _textScale = value; InvalidateVisual(); } }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus(); Taken?.Invoke(this); _from = e.GetPosition((IInputElement)Parent); _axis = ' ';
        CaptureMouse(); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured) return;
        var d = e.GetPosition((IInputElement)Parent) - _from;
        if (_axis == ' ') { if (d.Length < 7) return; _axis = Math.Abs(d.Y) >= Math.Abs(d.X) ? 'y' : 'x'; }
        Dragged?.Invoke(this, _axis, _axis == 'y' ? -d.Y : d.X);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs e) { bool moved = _axis is 'x' or 'y'; _axis = '\0'; Released?.Invoke(this, moved); }

    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Brushes.Transparent, null, area);
        if (_face is not { } f || area.Width < 12 || area.Height < 12) return;
        var ink = Ink.Brush(f.Ink); double pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip, wide = Math.Max(10, area.Width - 14);
        FormattedText Text(string words, FontFamily family, FontWeight weight, double size, Brush brush, int lines = 1) => new(words, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, brush, pixels)
            { MaxTextWidth = wide, MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
        double numeral = Ink.Clamp(Math.Min(area.Width * 0.36, area.Height * 0.52), 26, 120), small = Ink.Clamp(area.Height * 0.09, 13, 17);
        // Larger words where the glass has room for them. The full name also stands on the desk, at full size.
        if (TextScale > 1) { numeral = Math.Max(numeral, Math.Min(26 * TextScale, Math.Min(area.Width * 0.4, area.Height * 0.56))); small = Math.Max(small, Math.Min(small * TextScale, Math.Min(area.Width * 0.16, area.Height * 0.2))); }
        double plate = f.Plate ? 14 : 0;
        var name = f.Small.Length > 0 ? Text(f.Small, Body, FontWeights.Bold, small, f.Plate ? Ink.Brush(f.PlateInk) : ink, area.Height > 90 ? 2 : 1) : null;
        if (name != null && f.Plate) name.MaxTextWidth = Math.Max(10, wide - 20);
        FormattedText? big = null;
        if (f.Big.Length > 0)
        {
            // Words shrink until they fit; a number is short enough by design.
            double size = f.Words ? numeral * 0.44 : numeral;
            // A number is never cut short. On a very narrow glass it gets smaller instead.
            if (!f.Words) size = Math.Min(size, size * wide / Math.Max(1, new FormattedText(f.Big, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Head, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, ink, pixels).Width + size * 0.52));
            big = Text(f.Big + f.Unit, Head, FontWeights.Bold, size, ink, f.Words ? 2 : 1);
            if (f.Unit.Length > 0) big.SetFontSize(size * 0.52, f.Big.Length, f.Unit.Length);
            big.LineHeight = size * 1.04;
        }
        double height = (big?.Height ?? 0) + (name == null ? 0 : name.Height + plate + (big == null ? 0 : 2));
        if (big != null && name != null && height > area.Height - 6) { name = null; height = big.Height; }
        double y = area.Height / 2 - height / 2;
        if (big != null)
        {
            var at = new Point(7, y);
            if (f.Hollow)
            {
                var shape = big.BuildGeometry(at);
                dc.DrawGeometry(null, new Pen(ink, Math.Max(1.6, numeral * 0.035)) { LineJoin = PenLineJoin.Round }, shape);
            }
            else dc.DrawText(big, at);
            y += big.Height + 2;
        }
        if (name != null)
        {
            double inset = 7 + (wide - name.MaxTextWidth) / 2;
            if (f.Plate) dc.DrawRoundedRectangle(Ink.Brush(f.PlateFill), null, new Rect(area.Width / 2 - name.Width / 2 - 12, y, name.Width + 24, name.Height + plate), 15, 15);
            dc.DrawText(name, new Point(inset, y + plate / 2));
        }
        // Drawn inside the frame in the ink of this light, so it is visible on every glass.
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen(ink, 3), Rect.Inflate(area, -3, -3), 5, 5);
    }
}

/// <summary>Where the hand meets the cord. The room draws the cord itself.</summary>
internal sealed class CordHandle : DeskHandle
{
    internal Action<Point>? Taken, Pulled; internal Action? LetGo;
    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); if (CaptureMouse()) Taken?.Invoke(e.GetPosition((IInputElement)Parent)); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Pulled?.Invoke(e.GetPosition((IInputElement)Parent)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs e) => LetGo?.Invoke();
}

/// <summary>The day of the desk as a ring: midnight below, noon above, one hand for now. On its sheet the starts can be moved.</summary>
internal sealed class DayDial : FrameworkElement
{
    private IReadOnlyList<MaterialSlot> _slots = []; private int _now; private Color _ink;
    internal void Show(IReadOnlyList<MaterialSlot> slots, int now, Color ink)
    {
        if (now == _now && ink == _ink && slots.SequenceEqual(_slots)) return;
        (_slots, _now, _ink) = (slots, now, ink); InvalidateVisual();
    }
    /// <summary>A start was dragged somewhere else. Set only on the sheet; beside the clock the ring is just read.</summary>
    internal Action<string, int>? Moved;
    private string? _held;
    private double Ring => Math.Min(ActualWidth, ActualHeight) / 2 * 0.76;
    internal Point At(double minute, double far) { double a = minute / 1440 * Math.PI * 2 + Math.PI / 2; return new(ActualWidth / 2 + Math.Cos(a) * far, ActualHeight / 2 + Math.Sin(a) * far); }
    internal Point Dot(int minute) => At(minute, Ring);
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Moved == null) return;
        var at = e.GetPosition(this); var near = _slots.OrderBy(s => (Dot(s.StartMinute) - at).Length).FirstOrDefault();
        if (near == null || (Dot(near.StartMinute) - at).Length > 34) return;
        _held = near.Mode; CaptureMouse(); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (_held != null) Drag(_held, e.GetPosition(this), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 5 : 15); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); }
    protected override void OnLostMouseCapture(MouseEventArgs e) => _held = null;
    internal void Drag(string mode, Point at, int step)
    {
        double a = Math.Atan2(at.Y - ActualHeight / 2, at.X - ActualWidth / 2) - Math.PI / 2;
        Moved?.Invoke(mode, ((int)Math.Round(a / Math.PI / 2 * 1440 / step) * step % 1440 + 1440) % 1440);
    }
    internal static string Number(string mode) => mode switch { "Day" => "1", "Evening" => "2", "Night" => "3", _ => "4" };
    internal static Color Hue(string mode) => Ink.Hex(mode switch { "Day" => "#62C3AE", "Evening" => "#F0745C", "Night" => "#1B3F7D", _ => "#FFC23D" });
    protected override void OnRender(DrawingContext dc)
    {
        double o = Math.Min(ActualWidth, ActualHeight) / 2, r = o * 0.76, thick = o * 0.34; var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(Ink.Brush(_ink), thick + 4), centre, r, r);
        bool plain = ContrastTheme.On;
        if (plain)
        {
            // Four colours of its own mean nothing in a contrast theme. The ring is plain, cut where a mode starts, and the starts are numbered.
            dc.DrawEllipse(null, new Pen(Ink.Brush(ContrastTheme.Now.Ground), thick), centre, r, r);
            foreach (var s in _slots) dc.DrawLine(new Pen(Ink.Brush(_ink), 3), At(s.StartMinute, r - thick / 2), At(s.StartMinute, r + thick / 2));
        }
        else if (_slots.Count == 0) dc.DrawEllipse(null, new Pen(Ink.Brush("#FFF1DC"), thick), centre, r, r);
        for (int i = 0; i < _slots.Count && !plain; i++)
        {
            double from = _slots[i].StartMinute, to = _slots[(i + 1) % _slots.Count].StartMinute, span = _slots.Count == 1 ? 1440 : (to - from + 1440) % 1440;
            var pen = new Pen(Ink.Brush(Hue(_slots[i].Mode)), thick);
            if (span >= 1439) { dc.DrawEllipse(null, pen, centre, r, r); continue; }
            var arc = new StreamGeometry();
            using (var c = arc.Open()) { c.BeginFigure(At(from, r), false, false); c.ArcTo(At(from + span, r), new(r, r), 0, span > 720, SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, pen, arc);
        }
        if (Moved != null && plain) foreach (var s in _slots)
        {
            dc.DrawEllipse(Ink.Brush(ContrastTheme.Now.Ground), new Pen(Ink.Brush(_ink), 3), Dot(s.StartMinute), 16, 16);
            var digit = new FormattedText(Number(s.Mode), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(DeskType.Head("en"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 17, Ink.Brush(_ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var at = Dot(s.StartMinute); dc.DrawText(digit, new(at.X - digit.Width / 2, at.Y - digit.Height / 2));
        }
        else if (Moved != null) foreach (var s in _slots) { dc.DrawEllipse(Brushes.Transparent, null, Dot(s.StartMinute), 24, 24); dc.DrawEllipse(Ink.Brush(Hue(s.Mode)), new Pen(Ink.Brush(_ink), 5), Dot(s.StartMinute), 15, 15); dc.DrawEllipse(null, new Pen(Ink.Brush("#FFF3DF"), 2.5), Dot(s.StartMinute), 11.5, 11.5); }
        dc.DrawLine(new Pen(Ink.Brush(_ink), Math.Max(3, o * 0.06)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, centre, At(_now, r * 0.72));
    }
}

/// <summary>A name, a slider and the value as a button that turns into a field. Shared by brightness, warmth and contrast.</summary>
internal sealed class LevelRow : Grid
{
    internal readonly TextBlock Label = new() { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    internal readonly Slider Slider = new() { VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, SmallChange = 1, LargeChange = 10 };
    internal readonly Button Value = new();
    internal readonly TextBox Input = new() { Visibility = Visibility.Collapsed, MaxLength = 6 };
    internal readonly TextBlock Hint = new() { Visibility = Visibility.Collapsed, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 4) };
    /// <summary>The new value, and whether the hand is still on the slider.</summary>
    internal Action<int, bool>? Asked;
    internal Func<(int Low, int High, int Now, string Hint)?>? Range;
    /// <summary>Converts between the slider and the number people type. Warmth runs the other way.</summary>
    internal Func<int, int> Convert = v => v;
    private bool _sync;

    internal LevelRow()
    {
        ColumnDefinitions.Add(new() { Width = new(96) }); ColumnDefinitions.Add(new()); ColumnDefinitions.Add(new() { Width = new(104) });
        RowDefinitions.Add(new() { MinHeight = 46 }); RowDefinitions.Add(new() { Height = GridLength.Auto });
        Slider.Margin = new(14, 0, 10, 0);
        SetColumn(Slider, 1); SetColumn(Value, 2); SetColumn(Input, 2); SetRow(Hint, 1); SetColumn(Hint, 1); SetColumnSpan(Hint, 2);
        foreach (UIElement part in new UIElement[] { Label, Slider, Value, Input, Hint }) Children.Add(part);
        AutomationProperties.SetLiveSetting(Hint, AutomationLiveSetting.Polite);
        Slider.ValueChanged += (_, e) => { if (!_sync) Asked?.Invoke(Convert((int)Math.Round(e.NewValue)), Slider.IsMouseCaptureWithin); };
        Slider.PreviewKeyDown += SliderKey;
        Slider.LostMouseCapture += (_, _) => Asked?.Invoke(Convert((int)Math.Round(Slider.Value)), false);
        Value.Click += (_, _) => Open();
        Input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Apply(); e.Handled = true; }
            else if (e.Key == Key.Escape) { Close(true); e.Handled = true; }
        };
        Input.LostFocus += (_, _) => Close(false);
    }
    internal bool Editing => Input.Visibility == Visibility.Visible;

    internal void Sync(int low, int high, int value, string said, bool enabled, Brush track, Brush thumb)
    {
        Slider.IsEnabled = Value.IsEnabled = enabled;
        Slider.Background = track; Slider.Foreground = thumb;
        if (!Equals(Value.Content, said)) Value.Content = said;
        AutomationProperties.SetItemStatus(Slider, said);
        // Never pull the slider out of the hand with a late readback.
        if (Slider.IsMouseCaptureWithin) return;
        _sync = true;
        try { Slider.Minimum = low; Slider.Maximum = Math.Max(low + 1, high); Slider.Value = Math.Clamp(value, low, Math.Max(low + 1, high)); }
        finally { _sync = false; }
    }

    internal void Open()
    {
        if (!Slider.IsEnabled || Range?.Invoke() is not { } range) return;
        Input.Text = range.Now.ToString(CultureInfo.InvariantCulture); Hint.Text = range.Hint;
        Value.Visibility = Visibility.Collapsed; Input.Visibility = Hint.Visibility = Visibility.Visible;
        Input.Focus(); Input.SelectAll();
    }
    internal void Apply()
    {
        if (!Editing || Range?.Invoke() is not { } range) return;
        if (!int.TryParse(Input.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < range.Low || value > range.High)
        {
            Hint.FontWeight = FontWeights.Bold; Hint.Text = range.Hint; Input.SelectAll();
            UIElementAutomationPeer.FromElement(Hint)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            return;
        }
        Close(true);
        Asked?.Invoke(value, false);
    }
    internal void Close(bool focus)
    {
        if (!Editing) return;
        Input.Visibility = Hint.Visibility = Visibility.Collapsed; Value.Visibility = Visibility.Visible; Hint.FontWeight = FontWeights.Medium;
        if (focus) Slider.Focus();
    }

    private void SliderKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Enter or Key.F2)) return;
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;
        e.Handled = true;
        if (e.Key is Key.Enter or Key.F2) { Open(); return; }
        double step = Slider.SmallChange * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1);
        Slider.Value = Math.Clamp(e.Key switch
        {
            Key.Home => Slider.Minimum, Key.End => Slider.Maximum,
            Key.PageUp => Slider.Value + Slider.LargeChange, Key.PageDown => Slider.Value - Slider.LargeChange,
            Key.Right or Key.Up => Slider.Value + step, _ => Slider.Value - step,
        }, Slider.Minimum, Slider.Maximum);
    }
}
