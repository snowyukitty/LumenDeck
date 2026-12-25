using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LumenDeck;
using LumenDeck.Material;
using Application = System.Windows.Forms.Application;
using Border = System.Windows.Controls.Border;
using Color = System.Windows.Media.Color;
using DependencyObject = System.Windows.DependencyObject;
using Slider = System.Windows.Controls.Slider;
using UIElement = System.Windows.UIElement;

internal static partial class Program
{
    /// <summary>What a screen reader is offered, in its order: the control view of the automation tree. No reader runs here.</summary>
    private static List<(AutomationPeer Peer, string Name, string Id)> Spoken(MaterialWindow window)
    {
        window.UpdateLayout(); Application.DoEvents(); window.UpdateLayout();
        var found = new List<(AutomationPeer, string, string)>();
        void Walk(AutomationPeer peer)
        {
            peer.ResetChildrenCache();
            foreach (var child in peer.GetChildren() ?? [])
            {
                if (child.IsOffscreen() && child is not ScrollViewerAutomationPeer && child.GetAutomationControlType() != AutomationControlType.Text && !child.IsKeyboardFocusable()) { Walk(child); continue; }
                if (child.IsControlElement()) found.Add((child, child.GetName() ?? "", child.GetAutomationId() ?? ""));
                Walk(child);
            }
        }
        Walk(UIElementAutomationPeer.CreatePeerForElement(window)); return found;
    }
    private static string Unnamed(MaterialWindow window)
    {
        foreach (var (peer, name, id) in Spoken(window))
            if (peer.IsKeyboardFocusable() && peer.IsEnabled() && (name.Trim().Length == 0 || name.StartsWith("System.") || name.StartsWith("LumenDeck.Material."))) return $"{peer.GetClassName()} '{id}' is called '{name}'";
        return "";
    }
    /// <summary>The names of what Tab stops at, from the first stop round to it again.</summary>
    private static List<string> TabOrder(MaterialWindow window, UIElement first)
    {
        var stops = new List<string>(); var seen = new HashSet<object>(); first.Focus();
        for (int i = 0; i < 80 && FocusManager.GetFocusedElement(window) is UIElement at && seen.Add(at); i++)
        {
            stops.Add(UIElementAutomationPeer.CreatePeerForElement(at)?.GetName() ?? at.GetType().Name);
            at.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        }
        return stops;
    }

    private static void CheckDeskAccess(string directory, string renderDirectory)
    {
        const string main = "desk-fixture-0", tall = "desk-fixture-1";
        PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile> { ["Studio 27"] = new(300, 45), ["Reading 24"] = new(300, 45), ["Laptop"] = new(300, 45) });
        MoodyTransport Cable() { var c = new MoodyTransport(); c.Values[main] = 40; c.Values[tall] = 95; c.Values["desk-fixture-2"] = 40; return c; }
        Fixture Desk(MoodyTransport cable, string language = "en") => DeskFixture(directory, cable, prepare: s => s.DeskLanguage = language, comfort: (key, _) => new DeskComfort(key), features: m =>
        {
            m.Features.Clear(); m.FeaturesLoaded = true;
            foreach (var d in VcpCatalog.All) m.Features.Add(new VcpFeature { Definition = d, Current = d.Values?.Keys.First() ?? 40, Max = 100, AllowedValues = [.. d.Values?.Keys ?? []] });
        });
        void Filled(MaterialWindow window, string language)
        {
            int spoken = Array.IndexOf(Words.Languages, language);
            PumpUntil(() => !new[] { "comfort.reading", "offers.wait" }.Any(w => SheetText(window).Contains(Words.All[w][spoken])), "sheet filled");
        }
        try
        {
            foreach (string language in Words.Languages)
            {
                using var fixture = Desk(Cable(), language); var window = OpenDesk(fixture); int spoken = Array.IndexOf(Words.Languages, language);
                string wrong = Unnamed(window); Assert(wrong.Length == 0, language + ": everything on the desk that takes the keyboard has a name " + wrong);
                foreach (string sheet in DeskSheetNames)
                {
                    window.OpenSheet(sheet); Filled(window, language); wrong = Unnamed(window);
                    Assert(wrong.Length == 0, $"{language}, sheet {sheet}: every control has a name {wrong}");
                    var close = (UIElement)window.FindName("SheetClose");
                    var stops = TabOrder(window, close);
                    Assert(!stops.Contains(Words.All["settings"][spoken]) || sheet == "settings", $"{language}, sheet {sheet}: Tab stays in the sheet");
                    window.CloseSheet(); if (SheetOpen(window)) window.CloseSheet();
                }
            }
            using (var fixture = Desk(Cable()))
            {
                var window = OpenDesk(fixture); PumpUntil(() => { window.RefreshState(); return ((UIElement)window.FindName("Tell")).IsVisible; }, "the moths' sentence");
                var names = Spoken(window).Select(s => s.Name).ToList(); Console.WriteLine("READ: " + string.Join(" | ", names.Where(n => n.Length > 0)));
                int At(string part) { int at = names.FindIndex(n => n.StartsWith(part)); return at >= 0 ? at : throw new InvalidOperationException("FAIL: not read at all: " + part); }
                int[] order = [At("LumenDeck"), At(Words.All["settings"][0]), At("Studio 27"), At("Laptop"), At("Reading 24"), At(Words.All["shoo"][0]), At(Words.All["Evening"][0]), At(Words.All["brightness"][0]), At(Words.All["more"][0])];
                Assert(order.SequenceEqual(order.Order()), "a screen reader goes through title row, screens from left to right and top to bottom, the moths, the cord, then the chosen screen: " + string.Join(",", order));
                var stops = TabOrder(window, (UIElement)window.FindName("ClockButton")); Console.WriteLine("TAB: " + string.Join(" | ", stops));
                var both = stops.Where(names.Contains).Select(n => names.IndexOf(n)).ToList(); int turn = both.IndexOf(both.Min()); var round = both.Skip(turn).Concat(both.Take(turn)).ToList();
                Assert(both.Count > 8 && round.SequenceEqual(round.Order()), "Tab goes through the desk in the order it is read: " + string.Join(",", round));
                var pane = Panes(window).Single(p => p.Key == tall); var read = UIElementAutomationPeer.CreatePeerForElement(pane);
                Assert(read.GetHelpText().Contains(Words.All["pane.help"][0]) && read.GetItemStatus().Length > 0, "a screen says where it stands, what it shows and which keys move it");
            }
            CheckDeskStill(directory, Desk, Cable, main, tall);
            CheckDeskContrast(Desk, Cable, Filled, renderDirectory, main);
        }
        finally { ContrastTheme.Pretend = null; RoomView.PretendStill = null; PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }

    /// <summary>Windows asked not to animate, pretended here. Everything still changes, and nothing travels.</summary>
    private static void CheckDeskStill(string directory, Func<MoodyTransport, string, Fixture> desk, Func<MoodyTransport> cable, string main, string tall)
    {
        // A frame moves the room at most 34 ms on, so a PC that draws in software needs far longer than the moths' few seconds.
        const int drawnSlowly = 120000;
        foreach (bool still in new[] { false, true })
        {
            RoomView.PretendStill = still; var wire = cable(); using var fixture = desk(wire, "en"); var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
            PumpUntil(() => !window.Room.Running, "the room settles", drawnSlowly); Checkpoint(fixture);
            var before = window.Room.Palette.Wall; int frames = window.Room.Frames; ClickMaterial(window, "EveningButton");
            PumpUntil(() => fixture.Worker.Idle && wire.Written.Count >= 3, "Evening"); window.RefreshState(); PumpUntil(() => !window.Room.Running, "the room settles again", drawnSlowly);
            int drawn = window.Room.Frames - frames; Console.WriteLine($"FRAMES: still={still}, {drawn} for a change of mode");
            var after = window.Room.Palette.Wall; window.Room.Settle();
            Assert(after != before && window.Room.Palette.Wall == after, $"reduced motion {still}: the room takes the colour of the new light, and is there when it stops");
            if (still) Assert(window.Room.Still && drawn < 60, "with reduced motion the change is there at once instead of travelling: " + drawn + " frames");
            else Assert(!window.Room.Still && drawn > 0, "without it the light travels");
            if (!still) continue;
            // Someone changes the setting while the window is open.
            RoomView.PretendStill = false; window.Room.SettingsChanged(); Assert(!window.Room.Still, "the setting is followed while the window is open");
        }
        RoomView.PretendStill = null;
    }

    /// <summary>Two contrast themes, pretended here because a real one belongs to the whole session of whoever sits at this computer.</summary>
    private static void CheckDeskContrast(Func<MoodyTransport, string, Fixture> desk, Func<MoodyTransport> cable, Action<MaterialWindow, string> filled, string renderDirectory, string main)
    {
        foreach (var (name, theme) in new[] { ("night", ContrastTheme.NightSky), ("desert", ContrastTheme.Desert) })
        {
            ContrastTheme.Pretend = theme; using var fixture = desk(cable(), "ja"); var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
            Color[] own = [theme.Ground, theme.Text, theme.Mark, theme.MarkInk];
            Assert(Ink.Contrast(theme.Text, theme.Ground) >= 7 && Ink.Contrast(theme.MarkInk, theme.Mark) >= 4.5, name + ": the pretended theme is itself readable");
            string Strange(DependencyObject under)
            {
                window.UpdateLayout();
                foreach (var part in Descend(under))
                {
                    if (part is UIElement { IsVisible: false }) continue;
                    if (part is TextBlock { Text.Length: > 0 } text)
                    {
                        Color ink = ((SolidColorBrush)text.Foreground).Color, ground = theme.Ground;
                        for (var up = VisualTreeHelper.GetParent(text); up != null; up = VisualTreeHelper.GetParent(up))
                        {
                            // A button's fill stands beside its words, not around them.
                            var fill = up as Border ?? (up as System.Windows.Controls.Control)?.Template?.FindName("Shape", (System.Windows.Controls.Control)up) as Border;
                            if (fill?.Background is SolidColorBrush { Color.A: 255 } solid) { ground = solid.Color; break; }
                        }
                        if (Ink.Contrast(ink, ground) < 4.5 || !own.Contains(ink) || !own.Contains(ground)) return $"'{text.Text}' is {ink} on {ground}";
                    }
                    if (part is Border { Background: SolidColorBrush { Color.A: 255 } surface } && !own.Contains(surface.Color)) return $"a surface is {surface.Color}";
                    if (part is Slider { Background: SolidColorBrush rail } && rail.Color.A == 255 && !own.Contains(rail.Color)) return $"a slider is {rail.Color}";
                    if (part is Slider { Background: GradientBrush }) return "a slider keeps its own colours";
                    if (part is GlassPane { Face: { } face } && !own.Contains(face.Ink)) return $"a numeral is {face.Ink}";
                }
                return "";
            }
            void Look(string state, DependencyObject under)
            {
                string wrong = Strange(under); if (wrong.Length > 0 && renderDirectory != null) window.RenderReference(Path.Combine(renderDirectory, $"contrast-{name}.png"), 1);
                Assert(wrong.Length == 0, $"contrast theme {name}, {state}: only the theme's colours, all of them readable {wrong}");
            }
            var whole = (DependencyObject)window.FindName("Desktop"); Look("desk", whole);
            Checkpoint(fixture); host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle && host.Capture().NightActive, "Night saver"); window.RefreshState(); Look("Night saver", whole);
            Checkpoint(fixture); host.Execute(MaterialAction.NightSaver, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle && !host.Capture().NightActive, "Night saver ends"); window.RefreshState();
            foreach (string sheet in DeskSheetNames) { window.OpenSheet(sheet); filled(window, "ja"); Look("sheet " + sheet, SheetOf(window)); window.CloseSheet(); if (SheetOpen(window)) window.CloseSheet(); }
            ContrastTheme.Pretend = null; window.Room.SettingsChanged();
        }
    }
}
