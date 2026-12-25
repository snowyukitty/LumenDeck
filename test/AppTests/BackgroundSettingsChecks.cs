using System.Reflection;
using System.Text.Json;
using LumenDeck;

internal static partial class Program
{
    private static void SettleSettings(Fixture fixture) => PumpUntil(
        () => !Private<bool>(fixture.Form, "_settingsWriteRunning") && !fixture.Settings.IsSavePending,
        "settings write and UI completion");

    /// <summary>
    /// Finish the routine checkpoint that follows a scan or an adjustment 1.2 s later. Left alone it lands
    /// somewhere in the middle of a scenario, sooner on a busy computer, and the app rightly takes no other
    /// preference while it writes. This completes the real write instead of guessing when it will be over.
    /// </summary>
    private static void Checkpoint(Fixture fixture)
    {
        SettleSettings(fixture);
        var timer = Private<System.Windows.Forms.Timer>(fixture.Form, "_saveTimer");
        if (!timer.Enabled) return;
        typeof(System.Windows.Forms.Timer).GetMethod("OnTick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(timer, [EventArgs.Empty]);
        SettleSettings(fixture);
        Assert(!timer.Enabled, "the routine checkpoint is complete");
    }

    private static void RequestSettings(Fixture fixture) => typeof(MainForm)
        .GetMethod("RequestSettingsSave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Form, null);

    private static void CheckBackgroundSettings(string directory)
    {
        foreach (bool loseResult in new[] { false, true })
        {
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            int writes = 0, writerThread = 0;
            using var fixture = new Fixture(directory, writeSettings: write =>
            {
                int count = Interlocked.Increment(ref writes);
                writerThread = Environment.CurrentManagedThreadId;
                if (count == 1)
                {
                    entered.Set();
                    if (!release.Wait(10000)) throw new TimeoutException("isolated settings barrier");
                }
                var result = write();
                return count == 1 && loseResult ? SettingsSaveResult.Failed : result;
            });
            try
            {
                var menu = Private<PreferencesMenu>(fixture.Form, "_preferencesMenu");
                var tray = Private<NotifyIcon>(fixture.Form, "_tray").ContextMenuStrip;
                MenuChoice(menu, "Start minimised").PerformClick();
                PumpUntil(() => entered.IsSet, "background settings writer admission");
                Assert(writerThread != Environment.CurrentManagedThreadId && fixture.Settings.IsSavePending &&
                    !fixture.Settings.StartMinimised && !MenuChoice(menu, "Start minimised").Checked,
                    "preference disk work runs off-thread while the active flag/check remains unchanged");
                Assert(!MenuChoice(menu, "Start minimised").Enabled && !MenuChoice(tray, "Start minimised").Enabled &&
                    !MenuChoice(menu, "Keep running").Enabled && MenuChoice(menu, "Keep running").AccessibleDescription.Contains("save is pending"),
                    "JSON preferences are disabled on both surfaces with a pending-save explanation");
                MenuChoice(menu, "Start minimised").PerformClick();
                Assert(writes == 1, "pending preference cannot enqueue a duplicate write");
                bool messageRan = false;
                fixture.Form.BeginInvoke((Action)(() => messageRan = true));
                PumpUntil(() => messageRan, "UI message while settings storage is paused");
                var monitor = fixture.LastScan[0];
                Assert(!Private<ScreenBlanker>(fixture.Form, "_blanker").Blank(monitor, activate: false) &&
                    fixture.Settings.LastSaveResult == SettingsSaveResult.Busy && fixture.Transport.Writes == 0,
                    "pending settings admission refuses blackout before any dimming request");
                fixture.Settings.NightWorkMonitorKey = "latest synthetic choice";
                fixture.Settings.Monitors[0].CustomBrightnessPercent = 42;
                RequestSettings(fixture);
                RequestSettings(fixture);
                Assert(writes == 1, "ordinary updates coalesce without capturing stale queued snapshots");
                int gamma = fixture.GammaSaves;
                MenuChoice(tray, "Exit").PerformClick();
                Assert(!fixture.Form.IsDisposed && !fixture.TrayDisposed && fixture.GammaSaves == gamma &&
                    !Private<bool>(fixture.Form, "_reallyClosing"), "pending settings save cancels tray exit without resource cleanup");
                foreach (var reason in new[] { CloseReason.ApplicationExitCall, CloseReason.WindowsShutDown })
                {
                    var closing = new FormClosingEventArgs(reason, false);
                    typeof(MainForm).GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(fixture.Form, [closing]);
                    Assert(closing.Cancel && !fixture.TrayDisposed,
                        $"actual close override gates simulated {reason} before the final checkpoint");
                }
                release.Set();
                SettleSettings(fixture);
                Assert(writes == 2 && fixture.Settings.StartMinimised == !loseResult &&
                    MenuChoice(menu, "Start minimised").Checked == !loseResult && MenuChoice(menu, "Start minimised").Enabled,
                    "completion settles the preference before one coalesced latest-state write");
                using (var saved = JsonDocument.Parse(File.ReadAllText(fixture.SettingsPath)))
                    Assert(saved.RootElement.GetProperty("StartMinimised").GetBoolean() == !loseResult &&
                        saved.RootElement.GetProperty("NightWorkMonitorKey").GetString() == "latest synthetic choice" &&
                        saved.RootElement.GetProperty("Monitors")[0].GetProperty("CustomBrightnessPercent").GetDouble() == 42,
                        "latest snapshot preserves UI edits and the confirmed active preference even after a lost result");
                fixture.Settings.NightWorkMonitorKey = "final checkpoint choice";
                MenuChoice(tray, "Exit").PerformClick();
                Assert(fixture.Form.IsDisposed && !fixture.Settings.IsSavePending && writes == 2 &&
                    AppSettings.Load(fixture.SettingsPath).NightWorkMonitorKey == "final checkpoint choice",
                    "accepted exit captures the final live state after every earlier worker and UI completion");
            }
            finally { release.Set(); }
        }
        CheckSettingsAfterWorkerCompletion(directory);
        CheckRequestsDuringSave(directory);
        CheckExitDuringCheckpoint(directory);
        CheckBackgroundShortcut(directory);
    }

    /// <summary>
    /// What a person asks for while an unrelated save is being written happens right after it. It is neither
    /// lost nor done without its way back on disk.
    /// </summary>
    private static void CheckRequestsDuringSave(string directory)
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(true);
        using var fixture = new Fixture(directory, enumerate: _ => DeskDisplays(3), onRestore: (_, _) => true, writeSettings: write =>
        {
            entered.Set();
            if (!release.Wait(10000)) throw new TimeoutException("isolated settings barrier");
            return write();
        });
        try
        {
            Checkpoint(fixture);
            var night = Private<NightSaver>(fixture.Form, "_nightSaver"); var blanker = Private<ScreenBlanker>(fixture.Form, "_blanker");
            var button = Private<DeskCommandBar>(fixture.Form, "_bar").NightButton; const string main = "desk-fixture-0";
            int before = fixture.LastScan.Single(m => m.StableKey == main).Brightness;
            void Hold() { entered.Reset(); release.Reset(); RequestSettings(fixture); PumpUntil(() => entered.IsSet, "a routine save is being written"); }
            void Free() { release.Set(); SettleSettings(fixture); PumpUntil(() => fixture.Worker.Idle, "requests after the save"); }
            Hold(); int writes = fixture.Transport.Writes; button.PerformClick();
            Assert(night.Count == 0 && fixture.Transport.Writes == writes && !fixture.Settings.NightDimActiveFor(main), "during a save Night saver waits, because its way back cannot be written yet");
            Free();
            Assert(night is { Count: 3, WorkDim: NightWorkDim.Dimmed } && fixture.LastScan.Single(m => m.StableKey == main).Brightness == 5, "then it starts as asked, on every screen");
            Assert(AppSettings.Load(fixture.SettingsPath).Find(main) is { NightDimActive: true } saved && saved.NightDimBrightnessRaw == before, "with the original level in the file");
            Hold(); button.PerformClick();
            Assert(fixture.LastScan.Single(m => m.StableKey == main).Brightness == before && fixture.LastScan.All(m => !blanker.IsBlanked(m.StableKey)), "ending it brings the light back at once, save or no save");
            Free();
            Assert(night.Count == 0 && !AppSettings.Load(fixture.SettingsPath).NightDimActiveFor(main), "and the record is closed right after the save");
            Hold(); button.PerformClick(); button.PerformClick(); Free();
            Assert(night.Count == 0, "pressing twice during a save leaves the desk as it was");
            var toggle = typeof(MainForm).GetMethod("ToggleScreenBlank", BindingFlags.Instance | BindingFlags.NonPublic);
            MonitorCard Card() => Controls(fixture.Form).OfType<MonitorCard>().Single(c => c.Monitor.StableKey == main);
            Hold(); toggle.Invoke(fixture.Form, [Card()]); Assert(!blanker.IsBlanked(main), "a blackout waits for its way back as well");
            Free(); Assert(blanker.IsBlanked(main) && AppSettings.Load(fixture.SettingsPath).ScreenBlankActiveFor(main), "and follows the save");
            toggle.Invoke(fixture.Form, [Card()]); SettleSettings(fixture); Assert(!blanker.IsBlanked(main), "the screen comes back");
            Hold(); button.PerformClick(); fixture.Form.Close();
            Assert(!fixture.Form.IsDisposed && night.Count == 0, "closing waits for the save too"); Free();
            Assert(fixture.Form.IsDisposed && night.Count == 0 && !AppSettings.Load(fixture.SettingsPath).NightDimActiveFor(main), "then it closes by itself, and what was only waiting to go dark never starts");
        }
        finally { release.Set(); }
    }

    /// <summary>
    /// A checkpoint follows every adjustment by about a second. Exit pressed on it used to do nothing, which from
    /// the tray looks like a broken button.
    /// </summary>
    private static void CheckExitDuringCheckpoint(string directory)
    {
        foreach (string manner in new[] { "saved", "failed", "opened again" })
        {
            using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(true); bool fail = false;
            using var fixture = new Fixture(directory, writeSettings: write => { entered.Set(); if (!release.Wait(10000)) throw new TimeoutException("isolated settings barrier"); return fail ? SettingsSaveResult.Failed : write(); });
            try
            {
                Checkpoint(fixture); entered.Reset(); release.Reset(); fail = manner == "failed";
                // The real way there: an adjustment, and the write that follows it.
                Private<DeskCommandBar>(fixture.Form, "_bar").ModeButtons["Night"].PerformClick(); PumpUntil(() => entered.IsSet, "the checkpoint after an adjustment");
                var exit = Private<NotifyIcon>(fixture.Form, "_tray").ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Exit"); int gamma = fixture.GammaSaves;
                exit.PerformClick(); exit.PerformClick();
                Assert(!fixture.Form.IsDisposed && !fixture.TrayDisposed && fixture.GammaSaves == gamma && !Private<bool>(fixture.Form, "_reallyClosing"), "Exit during a checkpoint tears nothing down yet");
                if (manner == "opened again") typeof(MainForm).GetMethod("RevealWindow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Form, null);
                fixture.Settings.NightWorkMonitorKey = "chosen last"; release.Set(); SettleSettings(fixture);
                if (manner == "opened again") { Assert(!fixture.Form.IsDisposed, "opening the window again takes a waiting Exit back"); continue; }
                PumpUntil(() => fixture.Form.IsDisposed, "one press on Exit, checkpoint " + manner);
                Assert(fixture.TrayDisposals == 1 && fixture.GammaSaves == gamma + 1, "and it cleans up exactly once");
                Assert(AppSettings.Load(fixture.SettingsPath).NightWorkMonitorKey == "chosen last", "after writing the last state");
            }
            finally { release.Set(); }
        }
    }

    private static void CheckSettingsAfterWorkerCompletion(string directory)
    {
        using var committed = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var fixture = new Fixture(directory, writeSettings: write =>
        {
            var result = write();
            committed.Set();
            if (!release.Wait(10000)) throw new TimeoutException("post-commit settings barrier");
            return result;
        });
        try
        {
            MenuChoice(Private<PreferencesMenu>(fixture.Form, "_preferencesMenu"), "Start minimised").PerformClick();
            PumpUntil(() => committed.IsSet, "disk completion before UI delivery");
            Assert(fixture.Settings.IsSavePending && !fixture.Settings.Save() && !fixture.Settings.StartMinimised,
                "disk completion alone does not reopen checkpoint admission ahead of UI settlement");
            fixture.Form.Dispose();
            release.Set();
            SettleSettings(fixture);
            Assert(!fixture.Settings.StartMinimised && fixture.Settings.LastSaveResult == SettingsSaveResult.Saved,
                "late completion releases admission without activating a preference on a disposed owner");
        }
        finally
        {
            release.Set();
            // Direct forced disposal bypasses normal closing in this scenario.
            Private<NotifyIcon>(fixture.Form, "_tray").Dispose();
            Private<PreferencesMenu>(fixture.Form, "_preferencesMenu").Dispose();
        }
    }
}
