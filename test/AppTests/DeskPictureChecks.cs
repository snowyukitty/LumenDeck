using LumenDeck;
using LumenDeck.Material;
using WpfButton = System.Windows.Controls.Button;
using Key = System.Windows.Input.Key;

internal static partial class Program
{
    /// <summary>A cable that can be slow, say nothing, or answer with something else.</summary>
    private sealed class MoodyTransport : IDdcTransport
    {
        internal readonly Dictionary<string, int> Values = [];
        internal readonly List<(string Key, int Value)> Written = [];
        internal readonly List<(int Code, int Value)> Vcp = [];
        /// <summary>The values a display takes. Anything else it refuses and keeps what it has.</summary>
        internal Func<string, int, bool> Takes = (_, _) => true;
        /// <summary>The value a display ends up at when it takes a request.</summary>
        internal Func<string, int, int> Settles = (_, value) => value;
        internal string Slow = "", Silent = "", Stubborn = ""; internal int Delay;
        private void Wait(LumenDeck.Monitor m) { if (m.StableKey == Slow) Thread.Sleep(Delay); }
        public bool CanWrite(LumenDeck.Monitor m) => true;
        public bool Write(LumenDeck.Monitor m, DdcWorker.Feature f, byte code, int value)
        {
            if (f == DdcWorker.Feature.Brightness) lock (Written) Written.Add((m.StableKey, value));
            Wait(m); if (m.StableKey == Silent) return false;
            if (f == DdcWorker.Feature.Vcp) lock (Vcp) Vcp.Add((code, value));
            if (f == DdcWorker.Feature.Brightness && m.StableKey != Stubborn && Takes(m.StableKey, value)) Values[m.StableKey] = Settles(m.StableKey, value);
            return true;
        }
        public bool Read(LumenDeck.Monitor m, DdcWorker.Feature f, out int actual)
        { Wait(m); actual = 0; if (f == DdcWorker.Feature.Vcp) lock (Vcp) { actual = Vcp.LastOrDefault().Value; return Vcp.Count > 0; } return m.StableKey != Silent && f == DdcWorker.Feature.Brightness && Values.TryGetValue(m.StableKey, out actual); }
        public bool RestoreBrightness(LumenDeck.Monitor m, int value) { Values[m.StableKey] = value; return true; }
        internal int Count(string key) { lock (Written) return Written.Count(w => w.Key == key); }
    }

    private static void CheckDeskWords()
    {
        foreach (var (key, said) in Words.All)
        {
            static string Slots(string text) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(text, @"\{\d\}").Select(m => m.Value).Distinct().Order());
            if (said.Length != 3 || said.Any(string.IsNullOrWhiteSpace) || said.Any(s => Slots(s) != Slots(said[0]))) throw new InvalidOperationException("incomplete words: " + key);
        }
        Assert(Words.All.Count > 100, "every string exists in English, Japanese and Traditional Chinese with the same values in it");
        // No claim about health or sleep, in any language.
        Assert(!Words.All.Values.SelectMany(s => s).Any(s => new[] { "sleep", "health", "eye strain", "睡眠", "健康", "目の疲れ", "護眼", "眼睛疲勞" }.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase))),
            "the window makes no promise about health or sleep");
    }

    private static void CheckDeskSheets(Fixture fixture, MaterialWindow window, IMaterialHost host)
    {
        ClickMaterial(window, "SettingsButton");
        Assert(Switches(window).Length == 5 && Switches(window).Take(1).All(s => s.IsEnabled), "settings offer moths, startup, start hidden, keep running and warmth after a scan");
        string[] rows = [.. Descend(window).OfType<WpfButton>().Select(b => System.Windows.Automation.AutomationProperties.GetName(b))];
        foreach (string word in new[] { "levels", "schedule", "warmth.off", "rescan", "keyboard", "help.title", "comfort.guide", "save.retry", "about", "classic", "exit" })
            Assert(rows.Contains(Words.All[word][0]), "settings lead to: " + Words.All[word][0]);
        Assert(!((System.Windows.UIElement)window.FindName("Desktop")).IsEnabled, "the picture waits while a sheet is open");
        BoxKey(window, (System.Windows.UIElement)window.FindName("Root"), Key.Escape);
        Assert(((System.Windows.UIElement)window.FindName("Sheet")).Visibility == System.Windows.Visibility.Collapsed && ((System.Windows.UIElement)window.FindName("Desktop")).IsEnabled, "Escape puts the sheet away");
        ClickMaterial(window, "MoreButton"); window.UpdateLayout();
        rows = [.. Descend(window).OfType<WpfButton>().Select(b => System.Windows.Automation.AutomationProperties.GetName(b))];
        foreach (string word in new[] { "comfort.open", "estimate.edit", "estimate.use", "offers.open", "shortcut" }) Assert(rows.Contains(Words.All[word][0]), "one screen leads to: " + Words.All[word][0]);
        Assert(window.FindName("Contrast") is System.Windows.Controls.Slider { IsEnabled: true }, "a screen with contrast gets a contrast slider");
        ClickMaterial(window, "SheetClose"); window.RefreshState();
    }

    private static Fixture DeskFixture(string directory, MoodyTransport cable, int settle = 0, Action<AppSettings> prepare = null,
        Func<Func<SettingsSaveResult>, SettingsSaveResult> write = null, Func<DateTime> now = null, Func<string, int, IComfortHardware> comfort = null, Action<LumenDeck.Monitor> features = null, bool material = false)
    {
        var fixture = new Fixture(directory, enumerate: _ =>
        {
            var desk = DeskDisplays(3);
            foreach (var m in desk) if (cable.Values.TryGetValue(m.StableKey, out int v)) m.Brightness = v; else cable.Values[m.StableKey] = m.Brightness;
            return desk;
        }, allDisplays: false, onRestore: (_, _) => true, transport: cable, settleMs: settle,
            writeSettings: write, now: now, comfortHardware: comfort, loadFeatures: features, material: material);
        prepare?.Invoke(fixture.Settings);
        return fixture;
    }
    private static MaterialWindow OpenDesk(Fixture fixture)
    {
        var window = fixture.Form.OpenMaterialWindow(false);
        window.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual; window.Left = -30000; window.Top = -30000; window.ShowInTaskbar = false; window.ShowActivated = false;
        window.Show(); Application.DoEvents(); window.RefreshState();
        return window;
    }
    private static void Wait(int milliseconds) { var clock = System.Diagnostics.Stopwatch.StartNew(); while (clock.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(5); } }

    private static void CheckDeskPicture(string directory, string renderDirectory)
    {
        CheckDeskWords();
        const string main = "desk-fixture-0", tall = "desk-fixture-1", laptop = "desk-fixture-2";
        // A drag over a slow display.
        var cable = new MoodyTransport { Slow = tall, Delay = 200 };
        using (var fixture = DeskFixture(directory, cable))
        {
            var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
            MaterialDisplay At(string key) => host.Capture().Displays.Single(d => d.Key == key);
            Assert(At(tall).Answer == MaterialAnswer.Heard && At(tall).HeardPercent == 45, "a scan reports what the display said");
            var pane = Panes(window).Single(p => p.Key == tall); int before = cable.Count(tall);
            pane.Taken(pane); var drag = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 1; i <= 80; i++) { pane.Dragged(pane, 'y', -i); Wait(4); }
            Assert(At(tall) is { Answer: MaterialAnswer.Asked } asked && asked.AskedPercent < 45 && pane.Face.Hollow, "while the display has not answered, its number is hollow");
            pane.Released(pane, true); long most = drag.ElapsedMilliseconds / 200 + 2;
            PumpUntil(() => fixture.Worker.Idle, "slow display settles"); window.RefreshState();
            int sent = cable.Count(tall) - before;
            Assert(sent >= 2 && sent <= most, $"a drag of 80 steps never queues behind a slow display: {sent} newest values, at most {most} fit");
            Assert(cable.Written.Last(w => w.Key == tall).Value == At(tall).AskedPercent && cable.Values[tall] == 7, "the last value of the drag always arrives");
            Assert(At(tall).Answer == MaterialAnswer.Confirmed && !pane.Face.Hollow && pane.Face.Big == "7", "once the display says it back, the number is solid");
            int writes = cable.Written.Count; pane.Taken(pane); pane.Dragged(pane, 'y', 0.4); Wait(40); pane.Released(pane, true);
            Assert(cable.Written.Count == writes, "a hand that ends where it began sends nothing");

            // The cord: the whole desk, any moment, and the presets exactly.
            var levels = fixture.Settings.PresetLevels; host.Execute(MaterialAction.Moment, "", host.Capture().Generation, 250);
            PumpUntil(() => fixture.Worker.Idle, "cord"); window.RefreshState(); var at = DeskLight.At(levels, 0.25);
            Assert(host.Capture() is { Moment: 0.25, Mode: "" } moment && moment.MomentNits == at.Nits && moment.Displays.All(d => d.Kelvin == at.Kelvin) &&
                fixture.LastScan.All(m => m.Brightness == Presets.BrightnessFor(m, at.Nits)), "the cord asks every screen for the same estimated light and tint");
            Assert(fixture.Settings.Find(main)?.CustomBrightnessPercent is double own && own != Presets.RawToPercent(fixture.LastScan.Single(m => m.StableKey == main), At(main).Brightness),
                "the cord leaves the owner's own levels alone");
            Assert(host.Capture().AwayFromOwnLevels, "and the way back to them is offered");
            foreach (var (value, mode) in new[] { (0, "Day"), (500, "Evening"), (1000, "Night") })
            {
                host.Execute(MaterialAction.Moment, "", host.Capture().Generation, value);
                Assert(host.Capture().Mode == mode, "the cord at " + mode + " is the " + mode + " preset itself");
            }
            PumpUntil(() => fixture.Worker.Idle, "cord presets");
            host.Execute(MaterialAction.Moment, "", host.Capture().Generation - 1, 0); Assert(host.Capture().Mode == "Night", "a stale cord cannot move a newer desk");
            host.Execute(MaterialAction.AllCustom, "", host.Capture().Generation); PumpUntil(() => fixture.Worker.Idle, "custom");
            Assert(!host.Capture().AwayFromOwnLevels && At(tall).Brightness == 7, "one press brings every screen's own level back");

            // The laptop panel is asked afterwards, because the worker cannot verify it while writing.
            PumpUntil(() => { window.RefreshState(); return At(laptop).Answer is MaterialAnswer.Confirmed or MaterialAnswer.Heard; }, "laptop panel readback");
            Assert(At(laptop).HeardPercent == At(laptop).AskedPercent, "a laptop panel is confirmed by asking it, not by assuming");
        }

        // Slow enough to be shown as waiting.
        cable = new MoodyTransport { Slow = main, Delay = 900 };
        using (var fixture = DeskFixture(directory, cable))
        {
            var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; var pane = Panes(window).Single(p => p.Key == main);
            host.Execute(MaterialAction.SelectDisplay, main, host.Capture().Generation); host.Execute(MaterialAction.Brightness, main, host.Capture().Generation, 30); window.RefreshState();
            Assert(((System.Windows.UIElement)window.FindName("Notice")).Visibility != System.Windows.Visibility.Visible, "a moment of waiting is not worth a sentence");
            Wait(1450); window.RefreshState();
            Assert(host.Capture().Displays.Single(d => d.Key == main).Answer == MaterialAnswer.Asked && NoticeText(window) == new Words("en").Say("waiting", 30), "a long wait is said plainly");
            PumpUntil(() => fixture.Worker.Idle, "late answer"); window.RefreshState();
            Assert(!pane.Face.Hollow && ((System.Windows.UIElement)window.FindName("Notice")).Visibility != System.Windows.Visibility.Visible, "a late answer is still an answer");
        }

        // A healthy screen behind a slow one has done nothing wrong, and is not called silent.
        cable = new MoodyTransport { Slow = main, Delay = 1500 };
        using (var fixture = DeskFixture(directory, cable))
        {
            var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
            void Ask(string key, int value) => host.Execute(MaterialAction.Brightness, key, host.Capture().Generation, value);
            Ask(main, 30); PumpUntil(() => cable.Count(main) == 1, "slow write begins"); Ask(tall, 40); host.Execute(MaterialAction.SelectDisplay, tall, host.Capture().Generation);
            window.RefreshState(); var queued = host.Capture().Displays.Single(d => d.Key == tall); string slowName = host.Capture().Displays.Single(d => d.Key == main).Name;
            Assert(queued.Answer == MaterialAnswer.Queued && queued.BehindName == slowName && host.Capture().Displays.Single(d => d.Key == main).Answer == MaterialAnswer.Asked,
                "a request that has not left yet is waiting its turn, behind the screen being talked to");
            Assert(cable.Count(tall) == 0 && Panes(window).Single(p => p.Key == tall).Face.Hollow, "nothing was sent, so its number stays hollow");
            Wait(1350); window.RefreshState();
            Assert(NoticeText(window) == new Words("en").Say("turn", 40, slowName), "a long queue is explained, and the slow screen is named");
            PumpUntil(() => fixture.Worker.Idle, "queue drains"); window.RefreshState();
            Assert(host.Capture().Displays.All(d => d.Answer is MaterialAnswer.Confirmed or MaterialAnswer.Heard) && cable.Values[tall] == 40 && NoticeText(window) == "", "then its turn comes and it answers");
        }

        CheckGlareEvidence(directory);

        // Silence, contradiction, and trying again.
        foreach (bool stubborn in new[] { false, true })
        {
            cable = new MoodyTransport { Silent = stubborn ? "" : main, Stubborn = stubborn ? main : "" };
            using var fixture = DeskFixture(directory, cable);
            var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; var words = new Words("en"); var pane = Panes(window).Single(p => p.Key == main);
            MaterialDisplay At() => host.Capture().Displays.Single(d => d.Key == main);
            host.Execute(MaterialAction.SelectDisplay, main, host.Capture().Generation); host.Execute(MaterialAction.Brightness, main, host.Capture().Generation, 20);
            PumpUntil(() => fixture.Worker.Idle && At().Answer == MaterialAnswer.Unanswered, "failed request"); window.RefreshState();
            Assert(At() is { AskedPercent: 20, HeardPercent: 62, ShownPercent: 62 } d && d.Disagrees == stubborn && pane.Face.Big == "62", "a display that did not do it is shown at the last value it said, never at the wish");
            Assert(NoticeText(window) == (stubborn ? words.Say("stubborn", 20, 62) : words.Say("silent", 20) + " " + words.Say("heard", 62)), stubborn ? "a different answer is quoted" : "silence is called silence");
            cable.Silent = cable.Stubborn = ""; ClickMaterial(window, "RetryButton");
            PumpUntil(() => fixture.Worker.Idle, "asked again"); window.RefreshState();
            Assert(At() is { Answer: MaterialAnswer.Confirmed, ShownPercent: 20 } && cable.Values[main] == 20, "Ask again sends the same wish once more");
        }

        // The screen that outshines the rest.
        cable = new MoodyTransport();
        PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile> { ["Studio 27"] = new(300, 45), ["Reading 24"] = new(300, 45), ["Laptop"] = new(300, 45) });
        try
        {
            using var fixture = DeskFixture(directory, cable);
            var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
            void Send(MaterialAction action, int value = 0, string key = "") { Checkpoint(fixture); host.Execute(action, key, host.Capture().Generation, value); PumpUntil(() => fixture.Worker.Idle, action.ToString()); window.RefreshState(); }
            Send(MaterialAction.AllDay); Assert(host.Capture().Glare == null, "a matched desk accuses nobody");
            Send(MaterialAction.Brightness, 95, tall); double own = fixture.Settings.Find(tall).CustomBrightnessPercent.Value;
            Assert(host.Capture().Glare is { Key: tall, Guess: false } && ((System.Windows.UIElement)window.FindName("Tell")).Visibility == System.Windows.Visibility.Visible, "the brightest screen is named");
            Assert(Shown(window, "TellText") == new Words("en")["glare"] && ((WpfButton)window.FindName("ShooButton")).Content.Equals("Shoo"), "with moths, it is the moths that are shooed");
            Send(MaterialAction.Moths, 0); SettleSettings(fixture); window.RefreshState();
            Assert(host.Capture().Glare?.Key == tall && ((WpfButton)window.FindName("ShooButton")).Content.Equals("Even it out"), "without moths the same screen is still named, in plain words");
            // The laptop panel is read back a moment after it was asked. Until then nobody is matched to it.
            PumpUntil(() => { window.RefreshState(); return host.Capture().Displays.All(d => d.Answer is MaterialAnswer.Heard or MaterialAnswer.Confirmed); }, "every screen has answered");
            ClickMaterial(window, "ShooButton"); PumpUntil(() => fixture.Worker.Idle, "shoo"); window.RefreshState();
            Assert(host.Capture().Glare == null && Math.Abs(fixture.LastScan.Single(m => m.StableKey == tall).Brightness - fixture.LastScan.Single(m => m.StableKey == main).Brightness) <= 1, "one press makes it level with the others");
            Assert(fixture.Settings.Find(tall).CustomBrightnessPercent == own, "and its own level is still there to go back to");
            Send(MaterialAction.Brightness, 95, tall); ClickMaterial(window, "KeepButton"); SettleSettings(fixture); window.RefreshState();
            Assert(host.Capture().Glare == null && AppSettings.Load(fixture.SettingsPath).BrightIsFineFor(tall), "a screen its owner likes bright is left in peace, also tomorrow");
            // The way back is where the sentence said: More for this screen, "Say when it outshines the rest".
            Assert(host.Capture().SelectedKey == tall && Shown(window, "Message").Contains(new Words("en")["more"]), "the sentence says where to take it back, and that screen is the selected one");
            ClickMaterial(window, "MoreButton"); var mention = Switches(window).Single(s => System.Windows.Automation.AutomationProperties.GetName(s) == new Words("en")["mention"]);
            Assert(mention is { IsChecked: false, IsEnabled: true }, "the switch there shows the choice that was made");
            mention.IsChecked = true; mention.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); SettleSettings(fixture); window.RefreshState();
            Assert(mention.IsChecked == true && host.Capture().Glare?.Key == tall && !AppSettings.Load(fixture.SettingsPath).BrightIsFineFor(tall), "and one press takes it back, in the picture and in the file");
            ClickMaterial(window, "SheetClose");
            PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); Send(MaterialAction.Brightness, 75, tall);
            Assert(host.Capture().Glare == null, "generic estimates stay silent about a difference they cannot vouch for");
            Send(MaterialAction.Brightness, 100, tall);
            Assert(host.Capture().Glare is { Guess: true } && Shown(window, "TellText").Contains("guess"), "and call a large one a guess");

            // Comfort memory from the desk front.
            Send(MaterialAction.SelectDisplay, key: main); Send(MaterialAction.Brightness, 40, main); Send(MaterialAction.Warmth, 5200, main); int writes = cable.Written.Count;
            Send(MaterialAction.Remember, key: main); SettleSettings(fixture); window.RefreshState();
            Assert(host.Capture().Displays.Single(d => d.Key == main) is { Remembered: true, RememberedPercent: 40, RememberedKelvin: 5200 } && cable.Written.Count == writes, "remembering a light changes no display");
            Send(MaterialAction.AllNight); ClickMaterial(window, "FirstButton"); PumpUntil(() => fixture.Worker.Idle, "back to remembered"); window.RefreshState();
            Assert(host.Capture().Displays.Single(d => d.Key == main) is { Brightness: 40, Kelvin: 5200 }, "one press returns to the remembered light");

            // Nothing runs for nobody.
            Wait(600); window.Room.Settle(); Assert(window.Watching, "a visible window keeps listening");
            window.Hide(); Application.DoEvents(); int frames = window.Room.Frames; Wait(300);
            Assert(!window.Watching && !window.Room.Running && window.Room.Frames == frames, "a hidden window draws nothing and asks nothing");
            window.Show(); window.RefreshState(); Assert(window.Watching, "and wakes up when it is shown");
            CheckDeskKeyboard(fixture, window, host, cable);
            if (renderDirectory != null) window.RenderReference(Path.Combine(renderDirectory, "desk-picture.png"));
        }
        finally { PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }
    /// <summary>Only what a screen said about itself may name it, or be held against another one.</summary>
    private static void CheckGlareEvidence(string directory)
    {
        const string main = "desk-fixture-0", tall = "desk-fixture-1", laptop = "desk-fixture-2";
        PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile> { ["Studio 27"] = new(300, 45), ["Reading 24"] = new(300, 45), ["Laptop"] = new(300, 45) });
        try
        {
            foreach (string manner in new[] { "silent", "stubborn" })
            {
                // Everyone at 45 %, then the wish that would make it the brightest is never confirmed.
                var cable = new MoodyTransport { Silent = manner == "silent" ? tall : "", Stubborn = manner == "stubborn" ? tall : "" };
                foreach (string key in new[] { main, tall, laptop }) cable.Values[key] = 45;
                using var fixture = DeskFixture(directory, cable); OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
                void Ask(string key, int value) { host.Execute(MaterialAction.Brightness, key, host.Capture().Generation, value); }
                Assert(host.Capture().Glare == null, "an even desk accuses nobody");
                Ask(tall, 100); Assert(host.Capture().Glare == null, "a wish for full brightness is not glare");
                PumpUntil(() => fixture.Worker.Idle && host.Capture().Displays.Single(d => d.Key == tall).Answer == MaterialAnswer.Unanswered, manner + " screen fails");
                Assert(host.Capture().Glare == null, $"a {manner} screen is not accused of a light it never confirmed");
                // Silent since 45 %. Two answering screens agree with each other, so nobody stands out against the silent one.
                Ask(tall, 5); PumpUntil(() => fixture.Worker.Idle, manner + " screen fails again");
                Ask(main, 80); Ask(laptop, 80); PumpUntil(() => { var d = host.Capture().Displays; return fixture.Worker.Idle && d.Single(x => x.Key == main).Answer == MaterialAnswer.Confirmed && d.Single(x => x.Key == laptop).Answer == MaterialAnswer.Confirmed; }, "two answers");
                Assert(host.Capture().Glare == null, $"a {manner} screen is not the comparison for the others");
                Ask(main, 30); PumpUntil(() => fixture.Worker.Idle && host.Capture().Displays.Single(d => d.Key == main).Answer == MaterialAnswer.Confirmed, "one dims");
                Assert(host.Capture().Glare is { Key: laptop }, "the screens that did answer are still compared with each other");
            }
            // Two screens, one of them silent: nothing is left to compare with.
            var quiet = new MoodyTransport { Silent = tall }; quiet.Values[main] = 90; quiet.Values[tall] = 30; quiet.Values[laptop] = 90;
            using (var fixture = DeskFixture(directory, quiet))
            {
                OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
                host.Execute(MaterialAction.Brightness, tall, host.Capture().Generation, 20); host.Execute(MaterialAction.Blank, laptop, host.Capture().Generation);
                PumpUntil(() => fixture.Worker.Idle && host.Capture().Displays.Single(d => d.Key == tall).Answer == MaterialAnswer.Unanswered, "silent neighbour");
                Assert(host.Capture().Glare == null, "one answering screen beside a silent one is not called too bright");
            }
            // A verdict stays while a neighbour is on its way, and goes the moment the named screen is asked to change.
            var slow = new MoodyTransport { Slow = laptop, Delay = 250 }; slow.Values[main] = 45; slow.Values[tall] = 95; slow.Values[laptop] = 45;
            using (var fixture = DeskFixture(directory, slow))
            {
                OpenDesk(fixture); var host = (IMaterialHost)fixture.Form; Assert(host.Capture().Glare is { Key: tall }, "the scan alone is evidence enough");
                host.Execute(MaterialAction.Brightness, laptop, host.Capture().Generation, 44); Assert(host.Capture().Glare is { Key: tall }, "a neighbour's small step does not make the sentence blink");
                host.Execute(MaterialAction.Brightness, tall, host.Capture().Generation, 94); Assert(host.Capture().Glare == null, "the named screen is left alone while it is being asked");
                PumpUntil(() => fixture.Worker.Idle, "both settle");
            }
        }
        finally { PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }
    private static string Shown(MaterialWindow window, string name) => ((System.Windows.Controls.TextBlock)window.FindName(name)).Text;
    private static string NoticeText(MaterialWindow window) => ((System.Windows.UIElement)window.FindName("Notice")).Visibility == System.Windows.Visibility.Visible ? Shown(window, "NoticeText") : "";

    private static void CheckDeskKeyboard(Fixture fixture, MaterialWindow window, IMaterialHost host, MoodyTransport cable)
    {
        const string main = "desk-fixture-0"; var pane = Panes(window).Single(p => p.Key == main);
        MaterialDisplay At() => host.Capture().Displays.Single(d => d.Key == main);
        void Press(System.Windows.UIElement on, Key key) { BoxKey(window, on, key); PumpUntil(() => fixture.Worker.Idle, "key " + key); window.RefreshState(); }
        int bright = At().Brightness, kelvin = At().Kelvin;
        Press(pane, Key.Up); Assert(At().Brightness == bright + 1, "Up on a screen is one brighter");
        Press(pane, Key.Down); Assert(At().Brightness == bright, "Down is one dimmer");
        Press(pane, Key.Left); Assert(At().Kelvin == kelvin + 50, "Left is cooler");
        Press(pane, Key.Right); Assert(At().Kelvin == kelvin, "Right is warmer");
        var cord = Descend(window).OfType<CordHandle>().Single();
        Press(cord, Key.Home); Assert(host.Capture().Mode == "Day", "Home on the cord is Day");
        Press(cord, Key.PageDown); Assert(host.Capture().Mode == "Evening", "Page Down is the next mode");
        Press(cord, Key.Down); Assert(Math.Abs(host.Capture().Moment - 0.52) < 1e-6, "Down is a little darker");
        Press(cord, Key.End); Assert(host.Capture().Mode == "Night", "End is Night");
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(pane);
        var range = (System.Windows.Automation.Provider.IRangeValueProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.RangeValue);
        Assert(peer.GetName().Contains("Studio 27") && peer.GetItemStatus().Contains('%') && range.Value == At().ShownPercent, "a screen reader hears the screen, its light and its warmth");
        range.SetValue(33); PumpUntil(() => fixture.Worker.Idle, "automation value"); Assert(At().Brightness == 33, "and can set it");
        BoxKey(window, (System.Windows.UIElement)window.FindName("Root"), Key.F1);
        Assert(((System.Windows.UIElement)window.FindName("Sheet")).IsVisible, "F1 lists the keys"); ClickMaterial(window, "SheetClose");
        int scans = fixture.Scans; BoxKey(window, (System.Windows.UIElement)window.FindName("Root"), Key.F5);
        window.RefreshState(); Assert(Panes(window).Length == 3 && Panes(window).All(p => !p.IsEnabled || !host.Capture().Reading), "during a scan the desk keeps its shape and takes no orders");
        PumpUntil(() => fixture.Scans > scans && !host.Capture().Reading, "F5 scan"); PumpUntil(() => fixture.Worker.Idle, "F5 settle");
    }
}
