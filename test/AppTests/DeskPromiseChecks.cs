using System.Windows.Automation;
using LumenDeck;
using LumenDeck.Material;
using Display = LumenDeck.Monitor;
using Key = System.Windows.Input.Key;
using WpfText = System.Windows.Controls.TextBox;

internal static partial class Program
{
    private const string Studio = "desk-fixture-0", Reading = "desk-fixture-1", Laptop = "desk-fixture-2";

    /// <summary>
    /// What was asked for is what happens: on that screen, with those values, or not at all and said so.
    /// Every scenario here once did something else.
    /// </summary>
    private static void CheckDeskPromises(string directory)
    {
        CheckWaitingNight(directory); CheckWaitingLight(directory); CheckWaitingBlackout(directory);
        CheckEstimateOwner(directory); CheckCordToNightSaver(directory); CheckShooEvidence(directory); CheckGuessIsAQuestion(directory);
        CheckRepeatedWish(directory); CheckCordPosition(directory); CheckComfortReleased(directory); CheckSliderOwner(directory);
        CheckRefusedLightIsNotGivenBack(directory); CheckNothingBrightIsSent(directory); CheckNewerWishWins(directory); CheckReleaseBeforeAndAfterAFrame(directory);
        CheckShooUndoneByHalves(directory); CheckUnsavedNightAfterAPull(directory); CheckAskingAgainKeepsTheRecord(directory); CheckShooSettlesBeside(directory); CheckNightSurvivesTheProcess(directory);
    }

    /// <summary>A hand on the cord of the real window. The private desktop has no mouse, so the handle is told directly.</summary>
    private sealed class CordHand(BusyDesk desk)
    {
        private readonly CordHandle _cord = Descend(desk.Window).OfType<CordHandle>().Single(); private double _from;
        internal readonly RoomLayout L = desk.Window.Room.Layout;
        private System.Windows.Point P(double y) => new(L.CordX, y);
        internal void Take() { _from = L.CordAt(desk.Host.Capture().Moment); _cord.Taken(P(_from)); }
        internal void To(double y, bool frames)
        {
            if (!frames) { _cord.Pulled(P(y)); _from = y; return; }
            double start = _from; for (int i = 1; i <= 8; i++) { _cord.Pulled(P(start + (y - start) * i / 8)); Wait(12); }
            Wait(60); _from = y;
        }
        internal void Let() => _cord.LetGo();
        internal void IntoNightSaver(bool frames = true) { Take(); if (frames) To(L.CordNight, true); To(L.CordSaver + 60, frames); Let(); }
    }
    private static void NightHere(BusyDesk desk) { PumpUntil(() => desk.Fixture.Worker.Idle && desk.Host.Capture().NightActive, "Night saver"); desk.Window.RefreshState(); }
    private static void NightOver(BusyDesk desk) { SettleSettings(desk.Fixture); Checkpoint(desk.Fixture); desk.Send(MaterialAction.NightSaver); SettleSettings(desk.Fixture); desk.Settled(); }

    private static void CheckRefusedLightIsNotGivenBack(string directory)
    {
        foreach (string work in new[] { Studio, Reading }) foreach (string manner in new[] { "cord", "button", "alone" })
        {
            var cable = new MoodyTransport { Takes = (key, value) => key != Studio || value <= 40 }; cable.Values[Studio] = 40;
            using var desk = new BusyDesk(directory, cable, s => s.NightWorkMonitorKey = work); string about = $" ({manner}, {(work == Studio ? "work screen" : "dark screen")})";
            desk.Send(MaterialAction.Brightness, Studio, 80); PumpUntil(() => desk.At(Studio).Answer == MaterialAnswer.Unanswered, "80 is refused"); desk.Window.RefreshState();
            if (manner == "alone")
            {
                desk.Send(MaterialAction.Blank, Studio); desk.Settled(); Assert(desk.File.Find(Studio).ScreenBlankBrightnessRaw == 40, "a refused brightness is not written down as the way back" + about);
                desk.Send(MaterialAction.Blank, Studio); desk.Settled(); Assert(cable.Values[Studio] == 40, "nor asked for when the screen comes back" + about); continue;
            }
            if (manner == "cord") new CordHand(desk).IntoNightSaver(); else desk.Send(MaterialAction.NightSaver); NightHere(desk);
            Assert((work == Studio ? desk.File.Find(Studio).NightDimBrightnessRaw : desk.File.Find(Studio).ScreenBlankBrightnessRaw) == 40, "the way back is the light the screen reported, not the one it refused" + about);
            NightOver(desk); Assert(cable.Values[Studio] == 40, "and that is what comes back" + about);
        }
        // Refused only while the hand is already on the cord.
        var slow = new MoodyTransport { Takes = (key, value) => key != Studio || value <= 40, Slow = Studio, Delay = 60 }; slow.Values[Studio] = 40;
        using var held = new BusyDesk(directory, slow, s => s.NightWorkMonitorKey = Studio); held.Send(MaterialAction.Brightness, Studio, 80); var hand = new CordHand(held); hand.Take();
        PumpUntil(() => held.At(Studio).Answer == MaterialAnswer.Unanswered, "80 is refused late"); hand.To(hand.L.CordNight, true); hand.To(hand.L.CordSaver + 60, true); hand.Let(); NightHere(held);
        Assert(held.File.Find(Studio).NightDimBrightnessRaw == 40, "a request that fails while the cord is held is no way back either");
    }

    private static void CheckNothingBrightIsSent(string directory)
    {
        foreach (string slow in new[] { "", Studio, Reading })
        {
            // A slow display used to outlast the wait that was meant to hold the bright request back.
            var cable = new MoodyTransport { Slow = slow, Delay = 400 };
            using var desk = new BusyDesk(directory, cable, s => s.NightWorkMonitorKey = Studio);
            foreach (string key in new[] { Studio, Reading, Laptop }) desk.Send(MaterialAction.Brightness, key, 90); desk.Settled();
            var hand = new CordHand(desk); hand.Take(); hand.To(hand.L.CordNight, true); hand.To(hand.L.CordSaver + 60, true);
            int sent; lock (cable.Written) sent = cable.Written.Count; var levels = desk.Fixture.LastScan.ToDictionary(m => m.StableKey, m => m.Brightness);
            hand.Let(); NightHere(desk);
            // Requests of the way down may still be under way. Nothing above them is ever sent, so nothing gets brighter.
            lock (cable.Written) Assert(cable.Written.Skip(sent).All(w => w.Value <= levels[w.Key]) && cable.Written.Skip(sent).Where(w => w.Value != levels[w.Key]).All(w => w.Value <= (w.Key == Studio ? 5 : 0)),
                "entering Night saver sends nothing brighter than the dim request, " + (slow == "" ? "all quick" : slow + " slow"));
            Assert(cable.Values[Studio] == 5 && cable.Values[Reading] == 0 && desk.File.Find(Studio).NightDimBrightnessRaw == 90 && desk.File.Find(Reading).ScreenBlankBrightnessRaw == 90, "the earlier light is only in the record");
            cable.Slow = "";
        }
        // Letting go waits for no display at all, however long one keeps its line busy.
        using var stuck = new BusyDesk(directory, prepare: s => s.NightWorkMonitorKey = Studio); var pull = new CordHand(stuck); pull.Take(); pull.To(pull.L.CordNight, true); pull.To(pull.L.CordSaver + 60, true); stuck.Settled();
        using var busy = new ManualResetEventSlim(); using var free = new ManualResetEventSlim(); var line = Task.Run(() =>
        {
            var gates = stuck.Fixture.LastScan.Select(m => m.WriteGate).ToArray(); foreach (object gate in gates) System.Threading.Monitor.Enter(gate);
            try { busy.Set(); return free.Wait(8000); } finally { foreach (object gate in gates) System.Threading.Monitor.Exit(gate); }
        });
        busy.Wait(5000); pull.Let(); bool still = !line.IsCompleted, started = stuck.Host.Capture().NightActive; free.Set();
        PumpUntil(() => line.IsCompleted, "the busy line"); Assert(line.Result && still && started, "letting go starts Night saver at once while every display is still busy with something else"); NightHere(stuck);
    }

    private static void CheckNewerWishWins(string directory)
    {
        using var desk = new BusyDesk(directory, prepare: s => s.NightWorkMonitorKey = Laptop);
        desk.Send(MaterialAction.Brightness, Laptop, 70); desk.Send(MaterialAction.Brightness, Reading, 66); desk.Settled();
        PumpUntil(() => { desk.Window.RefreshState(); return desk.At(Laptop).Answer != MaterialAnswer.Unconfirmed; }, "panel");
        desk.Hold(); new CordHand(desk).IntoNightSaver(); int left = desk.At(Laptop).Brightness, chosen = left + 4; Assert(desk.Night.Count == 0 && left < 70, "the pull waits for the file");
        desk.Send(MaterialAction.Brightness, Laptop, chosen); desk.Free(); NightHere(desk);
        Assert(desk.File.Find(Laptop).NightDimBrightnessRaw == chosen, $"{chosen} chosen by hand while a pull to {left} waits is the light to come back to, however close it is");
        Assert(desk.File.Find(Reading).ScreenBlankBrightnessRaw == 66, "the other screens go back to before the pull");
        NightOver(desk); Assert(desk.At(Laptop).Brightness == chosen && desk.At(Reading).Brightness == 66, "and so it is");
        // The same value on purpose is a wish as well.
        desk.Hold(); new CordHand(desk).IntoNightSaver(); left = desk.At(Laptop).Brightness; desk.Send(MaterialAction.Brightness, Laptop, left); desk.Free(); NightHere(desk);
        Assert(desk.File.Find(Laptop).NightDimBrightnessRaw == left, "choosing by hand exactly what the pull asked for keeps it");
    }

    private static void CheckReleaseBeforeAndAfterAFrame(string directory)
    {
        var ends = new List<string>();
        foreach (bool saver in new[] { true, false }) foreach (bool frames in new[] { true, false })
        {
            using var desk = new BusyDesk(directory, prepare: s => s.NightWorkMonitorKey = Studio); desk.Send(MaterialAction.Brightness, Studio, 81); desk.Send(MaterialAction.Warmth, Studio, 6100); desk.Settled();
            var hand = new CordHand(desk); hand.Take(); int sent = desk.Cable.Written.Count; double past = saver ? hand.L.CordSaver + 60 : hand.L.CordNight + 8;
            hand.To(past, false); if (frames) Wait(120);
            lock (desk.Cable.Written) Assert(desk.Cable.Written.Count == sent && desk.At(Studio) is { Brightness: 81, Kelvin: 6100 }, "the stretch past Night asks nothing of the screens while the hand is on the cord");
            hand.Let(); if (saver) NightHere(desk); else desk.Settled(); var s = desk.Host.Capture();
            lock (desk.Cable.Written) ends.Add($"{saver}|{s.Mode}|{s.Moment}|{s.NightActive}|" + string.Join(";", s.Displays.Select(d => $"{d.Brightness},{d.Kelvin}")) + "|" + string.Join(";", desk.Cable.Written.Skip(sent).OrderBy(w => w.Key).Select(w => w.ToString())) + "|" + desk.File.Find(Studio)?.NightDimBrightnessRaw);
            if (saver) Assert(desk.File.KelvinFor(Studio) == 6100, "and Night is not left behind as a tint"); else Assert(s is { Mode: "Night", NightActive: false }, "let go just past Night is Night");
        }
        Assert(ends[0] == ends[1] && ends[2] == ends[3], "a pull ends the same whether or not a frame was drawn before the hand let go: " + string.Join("  /  ", ends));
    }

    private static void CheckShooUndoneByHalves(string directory) => KnownPanels(() =>
    {
        string First(BusyDesk desk) => ((System.Windows.Controls.Button)desk.Window.FindName("FirstButton")).Content is var c && c is System.Windows.Controls.TextBlock t ? t.Text : (string)c;
        BusyDesk Desk(out MoodyTransport cable)
        {
            cable = new MoodyTransport(); cable.Values[Studio] = cable.Values[Laptop] = 45; cable.Values[Reading] = 95; var desk = new BusyDesk(directory, cable);
            desk.Send(MaterialAction.Warmth, Studio, 4000); desk.Send(MaterialAction.Warmth, Laptop, 4000); desk.Settled(); Assert(desk.Host.Capture().Glare is { Key: Reading }, "one screen outshines two"); return desk;
        }
        using (var desk = Desk(out var cable))
        {
            cable.Stubborn = Reading; ClickMaterial(desk.Window, "ShooButton"); PumpUntil(() => desk.At(Reading).Answer == MaterialAnswer.Unanswered, "brightness is refused"); desk.Window.RefreshState();
            Assert(desk.At(Reading) is { BeforeShooPercent: null, BeforeShooKelvin: 6500, Kelvin: 4000 } && First(desk) == Words.All["shoo.undo.warm"][0], "a refused brightness leaves the way back for the warmth that did change");
            int asked = cable.Count(Reading); ClickMaterial(desk.Window, "FirstButton"); desk.Settled();
            Assert(desk.At(Reading) is { Kelvin: 6500, BeforeShooKelvin: null } && cable.Count(Reading) == asked, "one press brings the warmth back, and asks nothing of a brightness that never changed");
        }
        using (var desk = Desk(out _))
        {
            desk.Fixture.RefuseGamma = true; ClickMaterial(desk.Window, "ShooButton"); desk.Settled(); desk.Fixture.RefuseGamma = false;
            Assert(desk.At(Reading) is { BeforeShooPercent: 95, BeforeShooKelvin: null, Kelvin: 6500 }, "a refused warmth leaves the way back for the brightness");
        }
        using (var desk = Desk(out _))
        {
            ClickMaterial(desk.Window, "ShooButton"); desk.Settled(); int now = desk.At(Reading).Brightness; desk.Send(MaterialAction.Warmth, Reading, 5200);
            Assert(desk.At(Reading) is { BeforeShooPercent: 95, BeforeShooKelvin: null }, "a hand on the warmth ends the way back for the warmth only");
            ClickMaterial(desk.Window, "FirstButton"); desk.Settled(); Assert(now < 95 && desk.At(Reading) is { Brightness: 95, Kelvin: 5200 }, "and the undo leaves that hand alone");
        }
        using (var desk = Desk(out _))
        {
            ClickMaterial(desk.Window, "ShooButton"); desk.Settled(); desk.Send(MaterialAction.Brightness, Reading, desk.At(Reading).Brightness);
            Assert(desk.At(Reading) is { BeforeShooPercent: null, BeforeShooKelvin: 6500 }, "the same brightness chosen by hand is a newer wish");
        }
    });

    private static void CheckUnsavedNightAfterAPull(string directory)
    {
        // Somebody else changes the file after that many records, so the app must not write it any more.
        foreach (int saved in new[] { 0, 1, 2 }) foreach (bool hand in new[] { false, true })
        {
            using var desk = new BusyDesk(directory, prepare: s => s.NightWorkMonitorKey = Studio); string about = $" ({saved} of 3 records saved{(hand ? ", one screen moved by hand" : "")})";
            desk.Send(MaterialAction.AllDay); desk.Settled(); desk.Send(MaterialAction.Brightness, Laptop, desk.At(Laptop).Brightness);
            desk.Send(MaterialAction.AllDay); desk.Settled(); PumpUntil(() => { desk.Window.RefreshState(); return desk.At(Laptop).Answer != MaterialAnswer.Unconfirmed; }, "panel"); Checkpoint(desk.Fixture);
            var before = desk.Host.Capture(); int dimmed = 0; void Foreign() => File.AppendAllText(desk.Fixture.SettingsPath, " ");
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var told = typeof(ScreenBlanker).GetField("_stateChanged", inside); var tell = (Action<string, bool, bool>)told.GetValue(desk.Blanker);
            told.SetValue(desk.Blanker, new Action<string, bool, bool>((key, on, ok) => { tell(key, on, ok); if (on && ++dimmed == saved) Foreign(); }));
            var cord = new CordHand(desk); cord.Take(); cord.To(cord.L.CordNight, true); cord.To(cord.L.CordSaver + 60, true); desk.Settled(); Assert(desk.At(Studio).Brightness < before.Displays.Single(d => d.Key == Studio).Brightness, "the pull lowered the light");
            int chosen = desk.At(Studio).Brightness + 3; if (hand) { desk.Send(MaterialAction.Brightness, Studio, chosen); desk.Settled(); }
            Checkpoint(desk.Fixture); if (saved == 0) Foreign();
            cord.Let(); desk.Settled(); var after = desk.Host.Capture(); string[] dark = [.. after.Displays.Where(d => d.Blanked).Select(d => d.Key)];
            Assert(dark.Length == saved && desk.Night.WorkDim == NightWorkDim.NotSaved && after.Warning, "what could not be written down did not go dark, and the app says so" + about);
            foreach (var was in before.Displays.Where(d => !desk.Night.Owes(d.Key)))
                Assert(after.Displays.Single(d => d.Key == was.Key) is var now && now.Kelvin == was.Kelvin && (hand && was.Key == Studio ? now.Brightness == chosen : now.Brightness == was.Brightness) && desk.Cable.Values[was.Key] == now.Brightness,
                    $"{was.Name} gets back the light from before the pull" + about);
            Assert(hand ? after.Mode != "Day" : after.Mode == "Day" && after.Moment == before.Moment, "the sign says what is true" + about);
        }
    }

    private static void CheckAskingAgainKeepsTheRecord(string directory)
    {
        var cable = new MoodyTransport(); using var desk = new BusyDesk(directory, cable, s => s.NightWorkMonitorKey = Studio);
        desk.Send(MaterialAction.Brightness, Studio, 70); desk.Settled(); cable.Stubborn = Studio; desk.Send(MaterialAction.NightSaver); NightHere(desk);
        desk.Send(MaterialAction.SelectDisplay, Studio); PumpUntil(() => { desk.Window.RefreshState(); return desk.At(Studio).Answer == MaterialAnswer.Unanswered; }, "the dimming is refused");
        var again = (System.Windows.Controls.Button)desk.Window.FindName("RetryButton"); Assert(!again.IsVisible, "the window has no button to ask again while Night saver is on");
        cable.Stubborn = ""; desk.Send(MaterialAction.AskAgain, Studio); desk.Settled();
        Assert(cable.Values[Studio] == 5 && desk.Night.Owes(Studio) && desk.Fixture.Settings.Find(Studio) is { NightDimActive: true, NightDimBrightnessRaw: 70 }, "and the command itself, should it ever arrive, keeps the light to come back to");
        NightOver(desk); Assert(cable.Values[Studio] == 70 && !desk.File.NightDimActiveFor(Studio), "and ending Night saver brings it back");
        desk.Send(MaterialAction.NightSaver); NightHere(desk); desk.Send(MaterialAction.Brightness, Studio, 30); desk.Settled(); Assert(!desk.Night.Owes(Studio), "a hand on the screen still takes over");
        NightOver(desk); Assert(cable.Values[Studio] == 30, "and is what stays");
    }

    private static void CheckShooSettlesBeside(string directory) => KnownPanels(() =>
    {
        foreach (string way in new[] { "undo", "again", "scan", "hand", "hand and scan" })
        {
            var cable = new MoodyTransport { Settles = (key, value) => key == Reading && value < 60 ? value + 2 : value }; cable.Values[Studio] = cable.Values[Laptop] = 45; cable.Values[Reading] = 95;
            using var desk = new BusyDesk(directory, cable); ClickMaterial(desk.Window, "ShooButton"); PumpUntil(() => desk.At(Reading).Answer == MaterialAnswer.Unanswered, "it settles beside the request"); desk.Window.RefreshState();
            Assert(cable.Values[Reading] < 60 && desk.At(Reading).BeforeShooPercent == 95, "a screen that settled beside the request did change, so the way back stays");
            if (way == "again") { desk.Send(MaterialAction.AskAgain, Reading); PumpUntil(() => desk.At(Reading).Answer == MaterialAnswer.Unanswered, "the same answer"); }
            if (way == "scan") desk.Rescan();
            if (way.StartsWith("hand", StringComparison.Ordinal)) { desk.Send(MaterialAction.Brightness, Reading, 80); desk.Settled(); if (way != "hand") desk.Rescan(); Assert(desk.At(Reading).BeforeShooPercent == null, "a newer wish ends it, before and after a scan"); continue; }
            desk.Send(MaterialAction.SelectDisplay, Reading); ClickMaterial(desk.Window, "FirstButton"); desk.Settled(); Assert(cable.Values[Reading] == 95 && desk.At(Reading).BeforeShooPercent == null, "one press brings the earlier light back: " + way);
        }
    });

    private static void CheckNightSurvivesTheProcess(string directory)
    {
        // Everything the next start knows is what was in the file at the moment the process ended.
        string kept; var cable = new MoodyTransport();
        using (var desk = new BusyDesk(directory, cable, s => s.NightWorkMonitorKey = Studio))
        {
            desk.Send(MaterialAction.Brightness, Studio, 81); desk.Send(MaterialAction.Warmth, Studio, 6100); desk.Send(MaterialAction.Brightness, Reading, 66); desk.Settled(); Checkpoint(desk.Fixture);
            string first = null; var hand = new CordHand(desk); hand.Take(); hand.To(hand.L.CordNight, true); hand.To(hand.L.CordSaver + 60, true);
            cable.Takes = (key, value) => { if (key == Studio && value == 5) first ??= File.ReadAllText(desk.Fixture.SettingsPath); return true; };
            hand.Let(); NightHere(desk); kept = first; cable.Takes = (_, _) => true;
            Assert(kept != null && cable.Values[Studio] == 5 && cable.Values[Reading] == 0, "the file already knows the way back when the dim request reaches the display");
        }
        cable.Values[Studio] = 5; cable.Values[Reading] = 0; string path = Path.Combine(directory, "after-the-end.json"); File.WriteAllText(path, kept);
        var settings = AppSettings.Load(path); using var worker = new DdcWorker(cable, 0); using var blanker = new ScreenBlanker(settings, worker, (_, _, _) => { }); var night = new NightSaver(blanker, settings, worker);
        var screens = DeskDisplays(3); foreach (var m in screens) m.Brightness = cable.Values.GetValueOrDefault(m.StableKey, m.Brightness);
        foreach (var m in screens) { blanker.RecoverInterruptedBlank(m); night.RecoverInterruptedDim(m); }
        Assert(cable.Values[Studio] == 81 && cable.Values[Reading] == 66 && settings.KelvinFor(Studio) == 6100, "after a process that ended inside Night saver the next start gives back the light from before the pull");
        Assert(AppSettings.Load(path) is var file && !file.NightDimActiveFor(Studio) && !file.ScreenBlankActiveFor(Reading), "and closes the record");
    }

    /// <summary>A desk whose settings file can be kept busy, and whose cables can be pulled.</summary>
    private sealed class BusyDesk : IDisposable
    {
        private readonly ManualResetEventSlim _entered = new(), _release = new(true);
        internal readonly MoodyTransport Cable; internal readonly HashSet<string> Unplugged = [];
        internal readonly Fixture Fixture; internal readonly MaterialWindow Window; internal readonly IMaterialHost Host;
        internal BusyDesk(string directory, MoodyTransport cable = null, Action<AppSettings> prepare = null)
        {
            Cable = cable ?? new MoodyTransport();
            Fixture = new Fixture(directory, enumerate: _ =>
            {
                var desk = DeskDisplays(3).Where(m => !Unplugged.Contains(m.StableKey)).ToList();
                foreach (var m in desk) if (Cable.Values.TryGetValue(m.StableKey, out int v)) m.Brightness = v; else Cable.Values[m.StableKey] = m.Brightness;
                return desk;
            }, allDisplays: false, onRestore: (_, _) => true, transport: Cable, material: true,
                writeSettings: write => { _entered.Set(); return _release.Wait(15000) ? write() : throw new TimeoutException("isolated settings barrier"); },
                settingsFactory: path => { var s = new AppSettings(path) { UseMaterialInterface = true }; prepare?.Invoke(s); return s; });
            Window = OpenDesk(Fixture); Host = Fixture.Form; Checkpoint(Fixture);
        }
        internal void Hold() { Checkpoint(Fixture); _entered.Reset(); _release.Reset(); RequestSettings(Fixture); PumpUntil(() => _entered.IsSet, "a routine save is being written"); }
        internal void Free() { _release.Set(); SettleSettings(Fixture); PumpUntil(() => Fixture.Worker.Idle, "requests after the save"); Window.RefreshState(); }
        internal void Send(MaterialAction action, string key = "", int value = 0) { Host.Execute(action, key, Host.Capture().Generation, value); Window.RefreshState(); }
        internal void Settled() { PumpUntil(() => Fixture.Worker.Idle, "requests"); Window.RefreshState(); }
        internal void Rescan() { int scans = Fixture.Scans; Send(MaterialAction.Refresh); PumpUntil(() => Fixture.Scans > scans && !Host.Capture().Reading, "scan"); Settled(); }
        internal MaterialDisplay At(string key) => Host.Capture().Displays.Single(d => d.Key == key);
        internal NightSaver Night => Private<NightSaver>(Fixture.Form, "_nightSaver"); internal ScreenBlanker Blanker => Private<ScreenBlanker>(Fixture.Form, "_blanker");
        /// <summary>What is written down. A routine save may be replacing the file this very moment, and a read in the middle of that finds nothing.</summary>
        internal AppSettings File
        {
            get
            {
                if (_release.IsSet) SettleSettings(Fixture);
                // Another program on the computer may hold the file for a moment as well. That is said out loud; a file that stays unreadable is a failure.
                for (int tries = 0; ; tries++)
                {
                    string held = "";
                    try { if (System.IO.File.Exists(Fixture.SettingsPath)) System.IO.File.ReadAllBytes(Fixture.SettingsPath); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { held = $"{e.GetType().Name} 0x{e.HResult:X8}"; }
                    var read = AppSettings.Load(Fixture.SettingsPath);
                    if (held == "" && (read.Monitors.Count > 0 || Fixture.Settings.LastSaveResult != SettingsSaveResult.Saved)) return read;
                    string why = $"the settings file read empty: {(held == "" ? "nothing held it" : held)}, exists {System.IO.File.Exists(Fixture.SettingsPath)}, writing {!_release.IsSet || Fixture.Settings.IsSavePending}";
                    if (tries == 40) throw new InvalidOperationException("FAIL: " + why);
                    Console.WriteLine($"NOTE: {why}; reading again"); Thread.Sleep(50);
                }
            }
        }
        internal bool Says(string word) => Host.Capture() is { Warning: true } s && s.Note == word;
        public void Dispose() { _release.Set(); Fixture.Dispose(); _entered.Dispose(); _release.Dispose(); }
    }

    private static void CheckWaitingNight(string directory)
    {
        using (var desk = new BusyDesk(directory, prepare: s => s.NightWorkMonitorKey = Reading))
        {
            desk.Hold(); desk.Send(MaterialAction.NightSaver); desk.Unplugged.Add(Reading); desk.Rescan(); int writes = desk.Cable.Written.Count; desk.Free();
            Assert(desk.Night.Count == 0 && desk.Cable.Written.Count == writes && desk.Fixture.LastScan.All(m => !desk.Blanker.IsBlanked(m.StableKey)), "a waiting Night saver never moves to another work screen when its own is gone");
            Assert(desk.Says("warn.night.late"), "and it says that it did not start");
        }
        using (var desk = new BusyDesk(directory))
        {
            desk.Hold(); desk.Send(MaterialAction.WorkDisplay, Laptop); desk.Send(MaterialAction.NightSaver); desk.Free();
            Assert(desk.Night.Count == 3 && !desk.Blanker.IsBlanked(Laptop) && desk.Blanker.IsBlanked(Studio) && desk.Host.Capture().WorkKey == Laptop && desk.File.NightWorkMonitorKey == Laptop,
                "a work screen chosen just before is the one that stays on");
            desk.Hold(); desk.Send(MaterialAction.NightSaver); int back = desk.Fixture.LastScan.Single(m => m.StableKey == Laptop).Brightness;
            desk.Rescan(); Assert(back > 5 && desk.At(Laptop).Brightness == back, "a night that was ended does not dim its work screen again while the record waits");
            desk.Free(); Assert(desk.Night.Count == 0 && !desk.File.NightDimActiveFor(Laptop) && desk.At(Laptop).Brightness == back, "and the record is closed after the scan");
        }
        using (var desk = new BusyDesk(directory))
        {
            desk.Hold(); desk.Send(MaterialAction.NightSaver); desk.Send(MaterialAction.AllDay); desk.Free();
            Assert(desk.Night.Count == 0 && desk.Host.Capture().Mode == "Day", "asking for Day takes a waiting Night saver back");
            desk.Hold(); desk.Send(MaterialAction.NightSaver); desk.Send(MaterialAction.Moment, value: 300); desk.Free();
            Assert(desk.Night.Count == 0 && desk.Host.Capture().Moment == 0.3, "and so does the cord");
            desk.Hold(); desk.Send(MaterialAction.NightSaver); desk.Send(MaterialAction.Blank, Laptop); desk.Send(MaterialAction.Moths); desk.Fixture.Form.Close(); desk.Free();
            Assert(desk.Fixture.Form.IsDisposed && desk.Night.Count == 0 && !desk.Blanker.IsBlanked(Laptop) && !desk.File.DeskMoths, "and so does leaving, which still writes the waiting choice down and then closes by itself");
        }
    }

    private static void CheckWaitingLight(string directory)
    {
        using var desk = new BusyDesk(directory);
        desk.Send(MaterialAction.Brightness, Studio, 40); desk.Send(MaterialAction.Warmth, Studio, 5200); desk.Settled();
        desk.Hold(); desk.Send(MaterialAction.Remember, Studio); desk.Send(MaterialAction.Brightness, Studio, 70); desk.Send(MaterialAction.Warmth, Studio, 3400); desk.Settled(); desk.Free();
        Assert(desk.File.ComfortProfiles?.SingleOrDefault(p => p.Key == Studio) is { Brightness: 40, Kelvin: 5200 }, "the light that is remembered is the one from the moment of the press");
        Assert(desk.At(Studio) is { Brightness: 70, Kelvin: 3400 }, "and the display keeps what was asked for since");
        desk.Hold(); desk.Send(MaterialAction.BrightIsFine, Reading, 1); desk.Send(MaterialAction.Moths, value: 0); desk.Send(MaterialAction.KeepRunning, value: 1); desk.Window.Hide(); Application.DoEvents();
        desk.Free();
        Assert(desk.File is { DeskMoths: false, MinimiseToTray: true } file && file.BrightIsFineFor(Reading), "a choice made before the window was put away is written all the same");
        desk.Window.Show(); Application.DoEvents(); desk.Window.RefreshState();
        desk.Hold(); desk.Send(MaterialAction.Room, value: 1); desk.Send(MaterialAction.Room, value: 2); desk.Free(); Assert(desk.File.DeskRoom == "night", "of two answers to one question the later counts");
    }

    private static void CheckWaitingBlackout(string directory)
    {
        using var desk = new BusyDesk(directory);
        desk.Hold(); desk.Send(MaterialAction.Blank, Reading); var opened = desk.Host.OpenComfort(Studio, desk.Host.Capture().Generation);
        PumpUntil(() => opened.IsCompleted, "comfort answers"); Assert(opened.Result is { Problem: "comfort.later", Now: null }, "a comparison does not take the screens while a blackout is waiting for them");
        desk.Free(); Assert(desk.Blanker.IsBlanked(Reading) && desk.File.ScreenBlankActiveFor(Reading), "and the blackout happens"); desk.Send(MaterialAction.Blank, Reading); SettleSettings(desk.Fixture);
        desk.Hold(); desk.Send(MaterialAction.Blank, Reading); desk.Unplugged.Add(Reading); desk.Rescan(); desk.Free();
        Assert(desk.Says("warn.blank.late") && desk.Host.Capture().NoteValues == "Reading 24" && desk.Fixture.LastScan.All(m => !desk.Blanker.IsBlanked(m.StableKey)), "a blackout whose screen is gone says so");
    }

    private static void CheckEstimateOwner(string directory)
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(); string profiles = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json"); int opened = 0, done = 0;
        PanelProfileStore Read(ProfileEditorContext context)
        {
            if (Interlocked.Increment(ref opened) == 1) { entered.Set(); release.Wait(15000); }
            try { return PanelProfileStore.Open(profiles, context.ModelName, context.InternalPanel); } finally { Interlocked.Increment(ref done); }
        }
        using var fixture = new Fixture(directory, open: Read, enumerate: _ => DeskDisplays(3), allDisplays: false, onRestore: (_, _) => true);
        var window = OpenDesk(fixture); var host = (IMaterialHost)fixture.Form;
        void Select(string key) { host.Execute(MaterialAction.SelectDisplay, key, host.Capture().Generation); window.RefreshState(); }
        try
        {
            Select(Studio); window.OpenSheet("estimate"); PumpUntil(() => entered.IsSet, "a slow first read"); window.CloseSheet();
            Select(Reading); window.OpenSheet("estimate"); Until(() => Descend(SheetOf(window)).OfType<WpfText>().Any(), "the second screen's estimate");
            release.Set(); PumpUntil(() => Volatile.Read(ref done) == 2, "the first read ends late"); Wait(60);
            SheetField(window, Words.All["estimate.floor"][0]).Text = "21"; SheetField(window, Words.All["estimate.peak"][0]).Text = "333"; Press(SheetButton(window, "save")); Until(() => !SheetOpen(window), "estimate saved");
            var shown = host.Capture().Displays; Assert(shown.Single(d => d.Key == Reading) is { FloorNits: 21, PeakNits: 333, Guess: false }, "an estimate is saved for the screen whose sheet is open");
            Assert(shown.Single(d => d.Key == Studio).Guess && !File.ReadAllText(profiles).Contains("Studio"), "never for one that was closed before it was read");
        }
        finally { release.Set(); PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }

    private static void CheckCordToNightSaver(string directory)
    {
        // The way down passes through Night on every screen. Coming back must not stop there.
        foreach (bool busy in new[] { false, true })
        {
            using var desk = new BusyDesk(directory, prepare: s => s.NightWorkMonitorKey = Studio); var cord = Descend(desk.Window).OfType<CordHandle>().Single();
            desk.Send(MaterialAction.Brightness, Studio, 81); desk.Send(MaterialAction.Warmth, Studio, 6100); desk.Send(MaterialAction.Brightness, Reading, 66); desk.Settled();
            PumpUntil(() => { desk.Window.RefreshState(); return desk.At(Laptop).Answer != MaterialAnswer.Unconfirmed; }, "panel");
            var before = desk.Host.Capture(); var l = desk.Window.Room.Layout; System.Windows.Point P(double y) => new(l.CordX, y); double from = l.CordAt(before.Moment);
            void Down(double to) { for (int i = 1; i <= 12; i++) { cord.Pulled(P(from + (to - from) * i / 12)); Wait(12); } }
            if (busy) desk.Hold();
            cord.Taken(P(from)); Down(l.CordNight); PumpUntil(() => desk.Fixture.Worker.Idle && desk.Host.Capture().Mode == "Night", "the desk follows to Night");
            Assert(desk.At(Studio) is { Kelvin: < 6100 } night && night.Brightness < 81, "the cord moves the light on its way"); from = l.CordNight; Down(l.CordSaver + 60);
            int sent = desk.Cable.Written.Count; cord.LetGo(); if (busy) { Assert(desk.Night.Count == 0, "a pull into Night saver waits for the file as well"); desk.Free(); }
            PumpUntil(() => desk.Fixture.Worker.Idle && desk.Host.Capture().NightActive, "Night saver"); desk.Window.RefreshState();
            Assert(desk.Night.WorkDim == NightWorkDim.Dimmed && desk.At(Studio).Brightness == 5 && desk.File.Find(Studio) is { NightDimBrightnessRaw: 81 } && desk.File.Find(Reading) is { ScreenBlankBrightnessRaw: 66 }, "the way back in the file is the light from before the pull");
            lock (desk.Cable.Written) Assert(desk.Cable.Written.Skip(sent).Where(w => w.Key == Studio).All(w => w.Value <= 5), "and the work screen does not flash bright on the way");
            SettleSettings(desk.Fixture); Checkpoint(desk.Fixture); desk.Send(MaterialAction.NightSaver); SettleSettings(desk.Fixture); desk.Settled(); var after = desk.Host.Capture();
            Assert(!after.NightActive && before.Displays.All(b => after.Displays.Single(d => d.Key == b.Key) is var a && a.Brightness == b.Brightness && a.Kelvin == b.Kelvin), "ending Night saver brings back brightness and warmth from before the pull, on every screen");
            Assert(after.Moment == before.Moment && after.Mode == before.Mode, "and the cord hangs where it was taken from");
            Checkpoint(desk.Fixture); Assert(before.Displays.All(b => desk.File.KelvinFor(b.Key) == b.Kelvin), "also after a restart");
            // A pull that ends on Night is a wish for Night, and stays.
            from = l.CordAt(after.Moment); cord.Taken(P(from)); Down(l.CordNight); cord.LetGo(); desk.Settled(); Assert(desk.Host.Capture() is { Mode: "Night", NightActive: false }, "a pull that ends at Night is Night");
            desk.Send(MaterialAction.NightSaver); desk.Settled(); desk.Send(MaterialAction.NightSaver); desk.Settled(); Assert(desk.At(Studio).Kelvin == desk.Fixture.Settings.PresetLevel("Night").Kelvin, "and is what Night saver comes back to");
        }
        // A hand the host could not note, because the desk was scanned again, must not inherit an earlier pull.
        using var late = new BusyDesk(directory); late.Send(MaterialAction.CordTaken); late.Send(MaterialAction.AllNight); late.Settled(); int kept = late.At(Studio).Brightness;
        late.Host.Execute(MaterialAction.CordTaken, "", late.Host.Capture().Generation - 1); Checkpoint(late.Fixture); late.Send(MaterialAction.NightSaver, value: 1); late.Settled(); late.Send(MaterialAction.NightSaver); late.Settled();
        Assert(late.At(Studio).Brightness == kept, "the way back never comes from an older pull");
    }

    private static void KnownPanels(Action act)
    {
        PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile> { ["Studio 27"] = new(300, 45), ["Reading 24"] = new(300, 45), ["Laptop"] = new(300, 45) });
        try { act(); } finally { PanelDatabase.InstallProfiles(new Dictionary<string, PanelDatabase.Profile>()); }
    }

    private static void CheckShooEvidence(string directory) => KnownPanels(() =>
    {
        var cable = new MoodyTransport { Slow = Studio, Delay = 250 }; cable.Values[Studio] = cable.Values[Laptop] = 45; cable.Values[Reading] = 95;
        using var desk = new BusyDesk(directory, cable); Assert(desk.Host.Capture().Glare is { Key: Reading }, "one screen outshines two");
        desk.Send(MaterialAction.Brightness, Studio, 95); Assert(desk.Host.Capture().Glare is { Key: Reading }, "the sentence stays while a neighbour is on its way");
        ClickMaterial(desk.Window, "ShooButton"); Assert(desk.At(Reading).AskedPercent == 95 && desk.Cable.Count(Reading) == 0, "but nothing is dimmed to a value a neighbour is just leaving");
        Assert(desk.Says("warn.shoo") && Shown(desk.Window, "Message") == Words.All["warn.shoo"][0], "and it says why");
        desk.Settled(); desk.Send(MaterialAction.Brightness, Studio, 60); desk.Settled(); PumpUntil(() => { desk.Window.RefreshState(); return desk.Host.Capture().Glare?.Key == Reading; }, "a new comparison");
        ClickMaterial(desk.Window, "ShooButton"); desk.Settled(); Assert(desk.At(Reading).Brightness is > 45 and < 60, "once everyone has answered, the present values count: " + desk.At(Reading).Brightness);
    });

    private static void CheckGuessIsAQuestion(string directory)
    {
        var cable = new MoodyTransport(); cable.Values[Studio] = 40; cable.Values[Laptop] = 20; cable.Values[Reading] = 100;
        using (var desk = new BusyDesk(directory, cable))
        {
            string Button(string name) => ((System.Windows.Controls.Button)desk.Window.FindName(name)).Content is System.Windows.Controls.TextBlock t ? t.Text : (string)((System.Windows.Controls.Button)desk.Window.FindName(name)).Content;
            desk.Send(MaterialAction.Warmth, Reading, 6400); desk.Send(MaterialAction.Warmth, Studio, 5000); desk.Send(MaterialAction.Warmth, Laptop, 5000);
            Assert(desk.Host.Capture().Glare is { Key: Reading, Guess: true } && Shown(desk.Window, "TellText") == Words.All["glare.guess"][0], "generic estimates may point at a screen, as a guess");
            Assert(Button("ShooButton") == Words.All["shoo.try"][0], "then the button offers to try, not to make them equal");
            ClickMaterial(desk.Window, "ShooButton"); Assert(Shown(desk.Window, "Message") == new Words("en").Say("shooed.guess", "Reading 24", 100, desk.At(Reading).AskedPercent) && desk.Host.Capture().Status.Contains("guess"), "what was done is called matched by a guess");
            desk.Settled(); Assert(desk.At(Reading) is { Brightness: < 60, Kelvin: 5000 } && desk.Host.Capture().SelectedKey == Reading && Button("FirstButton") == new Words("en").Say("shoo.undo", 100), "the way back is one button on that screen");
            ClickMaterial(desk.Window, "FirstButton"); desk.Settled(); Assert(desk.At(Reading) is { Brightness: 100, Kelvin: 6400, BeforeShooPercent: null } && desk.At(Studio).Brightness == 40, "one press brings exactly that screen back");
            ClickMaterial(desk.Window, "ShooButton"); desk.Settled(); desk.Send(MaterialAction.Brightness, Reading, 70); desk.Settled(); Assert(desk.At(Reading).BeforeShooPercent == null, "a hand on the screen since then is not undone");
        }
        cable = new MoodyTransport { Silent = Studio }; cable.Values[Studio] = 40; cable.Values[Laptop] = 20; cable.Values[Reading] = 100;
        using (var desk = new BusyDesk(directory, cable))
        {
            Assert(desk.Host.Capture().Glare is { Guess: true }, "three answers are enough for a guess");
            desk.Send(MaterialAction.Brightness, Studio, 30); PumpUntil(() => desk.At(Studio).Answer == MaterialAnswer.Unanswered, "one falls silent");
            Assert(desk.Host.Capture().Glare == null, "a guess names nobody while one of the values is unanswered");
        }
    }

    private static void CheckRepeatedWish(string directory)
    {
        var cable = new MoodyTransport { Stubborn = Studio }; using var desk = new BusyDesk(directory, cable); var levels = desk.Fixture.Settings.PresetLevels; var screen = desk.Fixture.LastScan.Single(m => m.StableKey == Studio);
        int Raw(int late) => Presets.BrightnessFor(screen, DeskLight.At(levels, late / 1000.0).Nits); int first = Enumerable.Range(200, 200).First(m => Raw(m) == Raw(m + 1));
        desk.Send(MaterialAction.Moment, value: first); PumpUntil(() => desk.At(Studio).Answer == MaterialAnswer.Unanswered, "refused"); int sent = cable.Count(Studio); cable.Stubborn = "";
        desk.Send(MaterialAction.Moment, value: first + 1); desk.Settled(); Assert(cable.Count(Studio) == sent + 1 && desk.At(Studio) is { Answer: MaterialAnswer.Confirmed } now && now.Brightness == Raw(first), "a value that was refused before is asked for again");
        desk.Send(MaterialAction.Moment, value: first); desk.Settled(); Assert(cable.Count(Studio) == sent + 1, "one that is in force is not");
        // Every refused display is still shown at something it reported itself.
        foreach (string manner in new[] { "silent", "stubborn" })
        {
            cable = new MoodyTransport { Silent = manner == "silent" ? Studio : "", Stubborn = manner == "stubborn" ? Studio : "" }; using var mute = new BusyDesk(directory, cable);
            mute.Send(MaterialAction.Brightness, Studio, 20); PumpUntil(() => mute.At(Studio).Answer == MaterialAnswer.Unanswered, manner); int heard = cable.Values[Studio];
            Assert(mute.At(Studio) is { HeardPercent: int said } && said == heard, $"a {manner} display that never answered a request still has the value of its scan");
            // Contrast is not readable on this cable, so it fails too. Asking for brightness again says nothing about it.
            mute.Send(MaterialAction.Contrast, Studio, 33); PumpUntil(() => mute.At(Studio).Unsure == "brightness,contrast", "two failures"); cable.Silent = cable.Stubborn = "";
            mute.Send(MaterialAction.AskAgain, Studio); mute.Settled(); Assert(mute.At(Studio) is { Answer: MaterialAnswer.Confirmed, Unsure: "contrast" }, "asking for brightness again keeps the warning about contrast");
        }
    }

    private static void CheckCordPosition(string directory)
    {
        using var desk = new BusyDesk(directory); desk.Fixture.Settings.ReapplyColourOnStart = true; desk.Send(MaterialAction.AllNight); desk.Settled(); Assert(desk.Host.Capture().Moment == 1, "Night is the end of the cord");
        PumpUntil(() => { desk.Window.RefreshState(); return desk.At(Laptop).Answer != MaterialAnswer.Unconfirmed; }, "panel"); desk.Rescan(); Assert(desk.Host.Capture().Moment == 1, "a scan that finds the same light leaves it there");
        foreach (string key in new[] { Studio, Reading, Laptop }) { desk.Send(MaterialAction.Brightness, key, 95); desk.Send(MaterialAction.Warmth, key, 6500); }
        desk.Settled(); Assert(desk.Host.Capture().Moment < 0.3, "bright screens under a cord at Night would be a contradiction");
        desk.Send(MaterialAction.AllNight); desk.Settled(); foreach (string key in new[] { Studio, Reading, Laptop }) desk.Cable.Values[key] = 95; desk.Rescan();
        Assert(desk.Host.Capture().Moment < 1, "a scan that finds another light moves the cord to it");
        desk.Send(MaterialAction.AllEvening); desk.Settled(); desk.Send(MaterialAction.Blank, Reading); desk.Settled(); Assert(desk.Host.Capture().Moment == 0.5, "a dark screen has not left Evening"); desk.Send(MaterialAction.Blank, Reading); desk.Settled(); Assert(desk.Host.Capture().Moment == 0.5, "and comes back to it");
    }

    private static void CheckComfortReleased(string directory)
    {
        var comfort = new DeskComfort(Studio); using var fixture = DeskFixture(directory, new MoodyTransport(), comfort: (_, _) => comfort); var window = OpenDesk(fixture); Checkpoint(fixture);
        bool Taken() => Private<bool>(fixture.Form, "_comfortSessionActive");
        comfort.Gate.Reset(); window.OpenSheet("comfort"); PumpUntil(Taken, "comfort takes the screens"); window.Hide(); Application.DoEvents(); comfort.Gate.Set();
        PumpUntil(() => !Private<bool>(fixture.Form, "_comfortBusy"), "first reading"); Wait(80); Assert(!Taken() && !((IMaterialHost)fixture.Form).Capture().Reading, "a window put away during the first reading gives the screens back"); window.Show(); window.RefreshState();
        Assert(!SheetOpen(window), "and does not come back to an old comparison");
        fixture.Settings.ComfortProfiles = [new ComfortProfile { Key = Studio, DisplayName = "Studio 27", Brightness = 40, Contrast = 50, Kelvin = 5000, HardwareMode = "Reader", RememberedAt = new DateTime(2026, 1, 1) }];
        ((IMaterialHost)fixture.Form).Execute(MaterialAction.SelectDisplay, Studio, ((IMaterialHost)fixture.Form).Capture().Generation); window.RefreshState();
        ClickMaterial(window, "FirstButton"); Until(() => SheetOpen(window) && Taken() && !Private<bool>(fixture.Form, "_comfortBusy"), "the comparison opens");
        Assert(SheetText(window).Contains("Reader") && SheetButton(window, "comfort.go").IsEnabled, "a remembered light with a picture mode is brought back where that mode can be verified"); window.CloseSheet();
    }

    /// <summary>The private desktop these checks run on has no real mouse, so WPF is told what it would have noticed.</summary>
    private static void Hand(System.Windows.Controls.Slider slider, bool on)
    {
        const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var flags = typeof(System.Windows.UIElement).Assembly.GetType("System.Windows.CoreFlags");
        typeof(System.Windows.UIElement).GetMethod("WriteFlag", inside).Invoke(slider, [Enum.Parse(flags, "IsMouseCaptureWithinCache"), on]);
        if (slider.IsMouseCaptureWithin != on) throw new InvalidOperationException("the simulated hand has no effect");
        slider.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = on ? System.Windows.Input.Mouse.GotMouseCaptureEvent : System.Windows.Input.Mouse.LostMouseCaptureEvent });
    }

    private static void CheckSliderOwner(string directory)
    {
        using var desk = new BusyDesk(directory); desk.Send(MaterialAction.SelectDisplay, Studio);
        foreach (var (name, action) in new[] { ("Brightness", MaterialAction.Brightness), ("Warmth", MaterialAction.Warmth) })
        {
            int Value(string key) => action == MaterialAction.Brightness ? desk.At(key).Brightness : desk.At(key).Kelvin;
            desk.Send(MaterialAction.SelectDisplay, Studio); var slider = (System.Windows.Controls.Slider)desk.Window.FindName(name); int other = Value(Reading), mine = Value(Studio);
            Hand(slider, true); slider.Value = name == "Warmth" ? 2500 : 17; Wait(60); int moved = Value(Studio); Assert(moved != mine, "and moves its screen");
            desk.Send(MaterialAction.SelectDisplay, Reading); if (slider.IsMouseCaptureWithin) { slider.Value += 5; Hand(slider, false); } desk.Settled();
            Assert(Value(Reading) == other, $"the {name} slider never gives one screen's value to another that was selected meanwhile"); Assert(Value(Studio) is var kept && Math.Abs(kept - moved) <= 5, "the first screen keeps the hand's value");
            Assert(Math.Abs(slider.Value - (name == "Warmth" ? 6500 - other : other)) < 1, "and the slider shows the screen it stands for");
        }
    }
}
