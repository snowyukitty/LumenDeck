using System.Windows.Automation;
using LumenDeck;
using LumenDeck.Material;
using Display = LumenDeck.Monitor;

/// <summary>A display that gives no name: people read "Screen 1", and everything else keeps the Windows device name.</summary>
internal static partial class Program
{
    private static void CheckScreenNames(string directory)
    {
        const string raw = @"\\.\DISPLAY6";
        Assert(Display.Plain(raw) == "Screen 6" && Display.Plain(raw + ": asked.") == "Screen 6: asked." && Display.Plain("LG DISPLAY 27") == "LG DISPLAY 27" && Display.Plain(null) == null && Display.Plain("") == "",
            "only the Windows device name is replaced, with its own number");
        string[] said = ["Screen 6", "画面 6", "螢幕 6"];
        for (int i = 0; i < Words.Languages.Length; i++)
        {
            string language = Words.Languages[i], named = said[i]; var cable = new MoodyTransport();
            using var fixture = new Fixture(directory, enumerate: _ =>
            {
                var desk = DeskDisplays(3); desk[0].Description = "Generic PnP Monitor"; desk[0].DeviceName = raw; desk[1].DeviceName = @"\\.\DISPLAY2";
                foreach (var m in desk) m.Brightness = cable.Values.TryGetValue(m.StableKey, out int v) ? v : cable.Values[m.StableKey] = m.Brightness;
                return desk;
            }, allDisplays: false, onRestore: (_, _) => true, transport: cable, material: true,
                settingsFactory: path => new AppSettings(path) { UseMaterialInterface = true, DeskLanguage = language });
            var window = OpenDesk(fixture); IMaterialHost host = fixture.Form; string about = " (" + language + ")";
            void Send(MaterialAction action, int value = 0) { host.Execute(action, Studio, host.Capture().Generation, value); PumpUntil(() => fixture.Worker.Idle, "requests"); window.RefreshState(); window.UpdateLayout(); }
            // Everything the window says: words, tooltips, and what a screen reader is told.
            string Read() => string.Join("\n", Descend(window).SelectMany(e => new[]
            {
                (e as System.Windows.Controls.TextBlock)?.Text, (e as System.Windows.Controls.ContentControl)?.Content as string, (e as System.Windows.FrameworkElement)?.ToolTip as string,
                AutomationProperties.GetName(e), AutomationProperties.GetHelpText(e),
                e is System.Windows.UIElement u && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(u) is { } peer ? peer.GetName() : null,
            }).Where(t => !string.IsNullOrEmpty(t)));
            void Plain(string where) { string all = Read(); Assert(!all.Contains(@"\\.\") && all.Contains(named), where + " says " + named + about); }

            Send(MaterialAction.SelectDisplay); Plain("the desk");
            Assert(((System.Windows.Controls.TextBlock)window.FindName("DisplayName")).Text == named, "so does the big title" + about);
            Assert(host.Capture().Displays.Select(d => d.Name).Order().SequenceEqual(new[] { named, "Reading 24", "Laptop" }.Order()), "a display with a name of its own keeps it" + about + ": " + string.Join(", ", host.Capture().Displays.Select(d => d.Name)));
            Assert(((IMaterialEditors)fixture.Form).OpenLevels().HereName == named, "the levels sheet names it too" + about);
            var estimate = ((IMaterialEditors)fixture.Form).OpenEstimate(Studio, host.Capture().Generation); PumpUntil(() => estimate.IsCompleted, "estimate"); Assert(estimate.Result.Model == named, "and the estimate sheet" + about);

            typeof(MainForm).GetMethod("Warn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(fixture.Form, ["warn.blank", raw + ": could not.", new object[] { raw }]);
            window.RefreshState(); Assert(host.Capture() is { Status: "Screen 6: could not." } s && s.NoteValues == named, "a warning names it, in English for the classic window and in the desk's language" + about); Plain("a warning");

            Send(MaterialAction.Blank); var cover = Application.OpenForms.Cast<Form>().Single(f => f.Name == "LumenDeckScreenBlank");
            Assert((cover.Text + cover.AccessibleName).Contains(named) && !(cover.Text + cover.AccessibleName).Contains(@"\\.\"), "the black cover says which screen it is" + about); Plain("a dark screen");
            Send(MaterialAction.Blank);
            var menu = Private<NotifyIcon>(fixture.Form, "_tray"); Assert(!(menu.Text + string.Join("", menu.ContextMenuStrip.Items.Cast<ToolStripItem>().Select(t => t.Text + t.ToolTipText))).Contains(@"\\.\"), "the tray shows no device name" + about);

            IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(k => All(k).Prepend(k));
            string classic = string.Join("\n", All(fixture.Form).Select(c => c.Text + "|" + c.AccessibleName + "|" + c.AccessibleDescription + "|" + ((c as ComboBox)?.Items.Cast<object>().Aggregate("", (t, o) => t + o)) + "|" + c.AccessibilityObject.Name));
            Assert(!classic.Contains(@"\\.\") && classic.Contains("Screen 6"), "the classic panel says Screen 6 in English" + about);
            Assert(DisplaySupport.Describe(fixture.LastScan[0]).Name.StartsWith("Screen 6"), "and Connection help" + about);

            // For programs and files nothing changes.
            // The desk window speaks its saved language even where the tray keeps to English.
            fixture.Settings.UseMaterialInterface = false; Assert(host.Capture().Displays.Any(d => d.Name == named), "the desk names it in its own language, whatever window opens at the start" + about); fixture.Settings.UseMaterialInterface = true;
            SettleSettings(fixture); Checkpoint(fixture); var kept = AppSettings.Load(fixture.SettingsPath);
            Assert(kept.Find(Studio) is { LastSeenName: raw } && kept.Monitors.All(m => m.Key.StartsWith("desk-fixture-")), "saved settings keep the device name and the same key" + about);
            Assert(fixture.LastScan[0] is { DisplayName: raw, FriendlyName: raw } && Cli.ListText(fixture.LastScan).Contains(raw) && !Cli.ListText(fixture.LastScan).Contains("Screen 6") &&
                Cli.ListJson(fixture.LastScan).Contains("\"name\": \"" + raw.Replace("\\", "\\\\")), "the command line and the estimate table still see " + raw + about);
        }
    }
}
