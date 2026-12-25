using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>One screen in a small picture: where it stands, how much light, and a word on its glass.</summary>
internal sealed record SmallScreen(DisplayBounds Bounds, double? Nits, int Kelvin, string Word);

/// <summary>The same desk, small, as it would look at another light. It shows a draft, so it never moves by itself.</summary>
internal sealed class DeskMiniature : FrameworkElement
{
    private RoomPalette _room = RoomPalette.Rooms[0]; private IReadOnlyList<SmallScreen> _screens = []; private double _text = 1; private string _said = "";
    internal string Said => _said;
    internal void Show(RoomPalette room, IReadOnlyList<SmallScreen> screens, double text, string said)
    {
        if (ReferenceEquals(room, _room) && text == _text && said == _said && screens.SequenceEqual(_screens)) return;
        (_room, _screens, _text, _said) = (room, screens, text, said); InvalidateVisual();
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    private sealed class Peer(DeskMiniature owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetNameCore() => owner._said;
        protected override bool IsControlElementCore() => true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        bool plain = ContrastTheme.On; var area = new Rect(RenderSize); if (area.Width < 40 || area.Height < 30) return;
        Brush ink = plain ? Ink.Brush(ContrastTheme.Now.Text) : Ink.Brush(_room.Bezel);
        dc.PushClip(new RectangleGeometry(area, 14, 14));
        dc.DrawRectangle(plain ? Ink.Brush(ContrastTheme.Now.Ground) : Ink.Brush(_room.Wall), null, area);
        if (_screens.Count > 0)
        {
            double left = _screens.Min(s => s.Bounds.Left), top = _screens.Min(s => s.Bounds.Top), wide = Math.Max(1, _screens.Max(s => s.Bounds.Left + s.Bounds.Width) - left), high = Math.Max(1, _screens.Max(s => s.Bounds.Top + s.Bounds.Height) - top);
            double scale = Math.Min((area.Width - 64) / wide, (area.Height - 30) / high), x = area.Width / 2 - wide * scale / 2, y = area.Height / 2 - high * scale / 2;
            var all = _screens.Select(s => (s, r: new Rect(x + (s.Bounds.Left - left) * scale + 2, y + (s.Bounds.Top - top) * scale + 2, Math.Max(8, s.Bounds.Width * scale - 4), Math.Max(8, s.Bounds.Height * scale - 4)))).ToArray();
            // The light on the wall comes from every screen before any screen is drawn, outermost ring first.
            if (!plain)
                for (int k = 0; k < RoomPalette.Steps.Length; k++)
                    foreach (var (s, r) in all)
                    {
                        double far = (_room.Strength(s.Nits ?? 0) - RoomPalette.Steps[k]) * 34; if (far <= 0) continue;
                        dc.DrawRoundedRectangle(Ink.Brush(_room.Ring(k, RoomPalette.Warmth(s.Kelvin))), null, Rect.Inflate(r, far, far), 8 + far, 8 + far);
                    }
            foreach (var (s, r) in all)
            {
                var glass = plain ? ContrastTheme.Now.Ground : _room.Glass(_room.Strength(s.Nits ?? 0), RoomPalette.Warmth(s.Kelvin));
                dc.DrawRoundedRectangle(Ink.Brush(glass), new Pen(ink, 3), r, 4, 4);
                if (s.Word.Length == 0) continue;
                Color dark = Ink.Hex("#2B1238"), light = Ink.Hex("#FFF1DC"), word = plain ? ContrastTheme.Now.Text : Ink.Contrast(glass, dark) >= Ink.Contrast(glass, light) ? dark : light;
                FormattedText Text(double size) => new(s.Word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(DeskType.Head("en"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Ink.Brush(word), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                var text = Text(Math.Min(17 * _text, r.Height * 0.6)); if (text.Width > r.Width - 8) text = Text(Math.Min(17 * _text, r.Height * 0.6) * (r.Width - 8) / text.Width);
                // Too small to be read is worse than absent; the sentence below says the same.
                if (text.Height > 11) dc.DrawText(text, new(r.X + r.Width / 2 - text.Width / 2, r.Y + r.Height / 2 - text.Height / 2));
            }
        }
        dc.Pop();
        if (plain) dc.DrawRoundedRectangle(null, new Pen(ink, 2), Rect.Inflate(area, -1, -1), 14, 14);
    }
}
