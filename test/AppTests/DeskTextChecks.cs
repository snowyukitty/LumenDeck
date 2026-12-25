using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using LumenDeck;
using LumenDeck.Material;

internal static partial class Program
{
    private static readonly int[] TextSizes = [100, 150, 225];
    private static readonly (double W, double H)[] DeskSizes = [(644, 571), (1080, 728)];

    private static Rect Where(FrameworkElement part, Visual on) => part.TransformToAncestor(on).TransformBounds(new Rect(part.RenderSize));
    private static void ClientSize(MaterialWindow window, double width, double height)
    {
        window.UpdateLayout(); var root = (FrameworkElement)window.FindName("Root");
        window.Width = width + window.ActualWidth - root.ActualWidth; window.Height = height + window.ActualHeight - root.ActualHeight;
        for (int i = 0; i < 3; i++) { window.UpdateLayout(); System.Windows.Forms.Application.DoEvents(); }
    }
    /// <summary>Words that are cut: clipped by their place, or longer than a line that cannot wrap. Display names may end in dots.</summary>
    private static string CutWords(MaterialWindow window, DependencyObject under, string[] names)
    {
        foreach (var text in Descend(under).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0 && t.ActualWidth > 0))
        {
            if (names.Any(n => text.Text.Contains(n))) continue;
            var room = LayoutInformation.GetLayoutClip(text);
            if (room != null && (room.Bounds.Width < text.ActualWidth - 1 || room.Bounds.Height < text.ActualHeight - 1)) return "clipped: " + text.Text;
            var drawn = new FormattedText(text.Text, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, System.Windows.Media.Brushes.Black, VisualTreeHelper.GetDpi(text).PixelsPerDip);
            if (text.TextWrapping == TextWrapping.NoWrap && drawn.WidthIncludingTrailingWhitespace > text.ActualWidth + 1.5) return "shortened: " + text.Text;
            var place = Where(text, window); if (place.Left < -1 || place.Right > window.ActualWidth + 1) return "outside: " + text.Text;
        }
        return "";
    }
    /// <summary>Things that must not lie on each other, wherever the window and the text size put them.</summary>
    private static string Collisions(MaterialWindow window, bool tell)
    {
        var desktop = (FrameworkElement)window.FindName("Desktop");
        var parts = new List<(string Name, Rect At)>();
        foreach (string name in new[] { "DayButton", "EveningButton", "ReadingButton", "NightButton", "HeaderActions", "BrandName", "Tell", "Who", "LevelHost", "Notice", "WarmthNote", "Wide", "FirstButton", "BlankButton", "MoreButton", "Message" })
            if (window.FindName(name) is FrameworkElement { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 } part && (name != "Message" || Shown(window, name).Length > 0)) parts.Add((name, Where(part, desktop)));
        // At the ordinary size the sentence may lie over a corner of a neighbour, as drawn. With larger words it has a place of its own.
        if (tell) foreach (var pane in Panes(window)) parts.Add(("screen " + pane.Key, Where(pane, desktop)));
        for (int i = 0; i < parts.Count; i++)
        {
            var a = parts[i].At; a.Inflate(-Math.Min(1, a.Width / 2), -Math.Min(1, a.Height / 2));
            if (a.Left < 0 || a.Right > desktop.ActualWidth || a.Bottom > desktop.ActualHeight) return parts[i].Name + " leaves the desk";
            for (int j = i + 1; j < parts.Count; j++) { var b = Rect.Intersect(a, parts[j].At); if (!b.IsEmpty && b.Width > 1 && b.Height > 1) return parts[i].Name + " lies on " + parts[j].Name; }
        }
        return "";
    }

    /// <summary>Windows text size from 100 to 225 %, in the smallest and the ordinary window, in three languages.</summary>
    private static void CheckDeskText(string directory, string renderDirectory)
    {
        const string main = "desk-fixture-0", tall = "desk-fixture-1";
        PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile> { ["Studio 27"] = new(300, 45), ["Reading 24"] = new(300, 45), ["Laptop"] = new(300, 45) });
        try
        {
            foreach (string language in new[] { "en", "ja", "zh-Hant" })
            {
                var cable = new MoodyTransport(); cable.Values[main] = 40; cable.Values[tall] = 95; cable.Values["desk-fixture-2"] = 40;
                using var fixture = DeskFixture(directory, cable, prepare: s => s.DeskLanguage = language,
                    comfort: (key, _) => new DeskComfort(key), features: m =>
                    {
                        m.Features.Clear(); m.FeaturesLoaded = true;
                        foreach (var d in VcpCatalog.All) m.Features.Add(new VcpFeature { Definition = d, Current = d.Values?.Keys.First() ?? 40, Max = 100, AllowedValues = [.. d.Values?.Keys ?? []] });
                    });
                var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; string[] names = ["Studio 27", "Reading 24", "Laptop"];
                foreach (int text in TextSizes) foreach (var (w, h) in DeskSizes)
                {
                    string at = $"{language}, text {text} %, {w}x{h}";
                    TextSize.Pretend = text / 100.0; window.ReadText(); ClientSize(window, w, h);
                    void Look(string state)
                    {
                        window.RefreshState(); for (int i = 0; i < 3; i++) { window.UpdateLayout(); System.Windows.Forms.Application.DoEvents(); }
                        string wrong = CutWords(window, (DependencyObject)window.FindName("Desktop"), names); if (wrong.Length == 0) wrong = Collisions(window, text > 100);
                        if (renderDirectory != null && wrong.Length > 0) window.RenderReference(Path.Combine(renderDirectory, $"text-{language}-{text}-{w}.png"), 1);
                        if (wrong.Length > 0) throw new InvalidOperationException($"FAIL: {at}, {state}: {wrong}");
                    }
                    Look("one screen outshines the rest"); Assert(((UIElement)window.FindName("Tell")).IsVisible, at + ": the desk reads whole, with the moths' sentence on it");
                    var body = (TextBlock)window.FindName("WarmthNote"); Assert(Math.Abs(body.FontSize - 15 * text / 100.0) < 0.01, at + ": reading text has the size Windows asks for");
                    var scroll = (ScrollViewer)window.FindName("Scroller");
                    foreach (string name in new[] { "SettingsButton", "NightButton", "MoreButton" })
                    {
                        var button = (FrameworkElement)window.FindName(name); button.BringIntoView(); window.UpdateLayout(); System.Windows.Forms.Application.DoEvents(); window.UpdateLayout();
                        var seen = Where(button, (Visual)window.FindName("Root")); Assert(seen.Top >= -1 && seen.Bottom <= ((FrameworkElement)window.FindName("Root")).ActualHeight + 1, $"{at}: {name} can be reached ({seen.Top:0} to {seen.Bottom:0}, scrolled {scroll.VerticalOffset:0} of {scroll.ScrollableHeight:0})");
                    }
                    if (text == 100) Assert(scroll.ScrollableHeight < 0.5, at + ": nothing scrolls at the ordinary size");
                    scroll.ScrollToTop();
                    host.Execute(MaterialAction.Blank, main, host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle, "blackout"); Look("one screen dark");
                    host.Execute(MaterialAction.Blank, main, host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle, "blackout ends");
                    Checkpoint(fixture); host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle && host.Capture().NightActive, "Night saver"); Look("Night saver");
                    Checkpoint(fixture); host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle && !host.Capture().NightActive, "Night saver ends");
                    foreach (string sheet in DeskSheetNames)
                    {
                        window.OpenSheet(sheet); int spoken = Array.IndexOf(Words.Languages, language);
                        PumpUntil(() => !new[] { "comfort.reading", "offers.wait" }.Any(w => SheetText(window).Contains(Words.All[w][spoken])), at + ", " + sheet + " filled");
                        window.UpdateLayout(); System.Windows.Forms.Application.DoEvents(); window.UpdateLayout();
                        string wrong = CutWords(window, SheetOf(window), names);
                        if (renderDirectory != null && wrong.Length > 0) window.RenderReference(Path.Combine(renderDirectory, $"text-{language}-{text}-{w}-{sheet}.png"), 1);
                        if (wrong.Length > 0) throw new InvalidOperationException($"FAIL: {at}, sheet {sheet}: {wrong}");
                        window.CloseSheet();
                    }
                    Assert(true, at + ": blackout, Night saver and every sheet read whole");
                }
            }
        }
        finally { TextSize.Pretend = 1; PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }
    private static readonly string[] DeskSheetNames = ["settings", "more", "help", "keys", "levels", "schedule", "estimate", "comfort", "offers", "shortcut", "report", "about", "guide"];
}
