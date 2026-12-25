using LumenDeck;
using LumenDeck.Material;
using WpfButton = System.Windows.Controls.Button;
using WpfSlider = System.Windows.Controls.Slider;
using WpfText = System.Windows.Controls.TextBox;

internal static partial class Program
{
    private static void ClickMaterial(MaterialWindow window, string name) =>
        ((WpfButton)window.FindName(name)).RaiseEvent(new System.Windows.RoutedEventArgs(WpfButton.ClickEvent));

    private static void CheckMaterial(string directory, string renderDirectory)
    {
        CheckDeskWords();
        if (renderDirectory != null) Directory.CreateDirectory(renderDirectory);
        using (var fixture = new Fixture(directory, enumerate: _ => DeskDisplays(3), allDisplays: false,
            onRestore: (_, _) => true))
        {
            var host = (IMaterialHost)fixture.Form;
            var window = fixture.Form.OpenMaterialWindow(false);
            window.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
            window.Left = -30000; window.Top = -30000; window.ShowInTaskbar = false; window.ShowActivated = false;
            window.Show(); Application.DoEvents(); window.RefreshState();
            var state = host.Capture(); string primary = state.Displays.Single(d => d.Primary).Key;
            void Send(MaterialAction action, int value = 0, string key = null)
            { Checkpoint(fixture); var s = host.Capture(); host.Execute(action, key ?? s.SelectedKey, s.Generation, value); window.RefreshState(); Application.DoEvents(); }
            Assert(window.IsVisible && !fixture.Form.Visible && state.Displays.Count == 3,
                "material shell shares the existing controller and real synthetic inventory");
            Assert(window.Room.RectOf(primary) != null && Panes(window).Count() == 3 && Panes(window).All(p => p.ActualWidth > 40),
                "every screen stands in the picture as something to take hold of");
            int scans = fixture.Scans, startup = fixture.StartupWrites, gamma = fixture.GammaWrites, writes = fixture.Transport.Writes;
            var originalTargets = fixture.Settings.PresetTargets;
            fixture.Settings.PresetTargets = fixture.Settings.WithPresetLevels([Presets.ByName("Night") with { Nits = 85, Kelvin = 4350 }]);
            window.RefreshState();
            Assert(System.Windows.Automation.AutomationProperties.GetHelpText((WpfButton)window.FindName("ReadingButton"))
                    .Contains("85 nits and 4350K"), "material preset help follows saved overrides instead of fixed defaults");
            fixture.Settings.PresetTargets = originalTargets;
            window.OpenSheet("guide");
            Assert(SheetText(window).Contains(Words.All["guide.why"][0]) && Private<ComfortGuideForm>(fixture.Form, "_comfortGuide") == null,
                "the comfort guide opens as a sheet of the desk");
            window.CloseSheet();
            window.RefreshState(); window.RefreshState();
            Assert(fixture.Scans == scans && fixture.Transport.Writes == writes && fixture.GammaWrites == gamma,
                "material snapshots and redraws perform no device operations");
            Send(MaterialAction.SelectDisplay, key: primary);
            var brightness = (WpfSlider)window.FindName("Brightness");
            brightness.Value = 37;
            PumpUntil(() => fixture.Worker.Idle, "material brightness write");
            Assert(host.Capture().Displays.Single(d => d.Key == primary).Brightness == 37 && fixture.Transport.Writes > writes,
                "actual WPF slider routes brightness to the existing worker");
            Assert(fixture.Settings.Find(primary).CustomBrightnessPercent == 37,
                "material manual brightness captures Custom through the shared card path");
            Send(MaterialAction.Warmth, 4200);
            Assert(fixture.GammaWrites > gamma && fixture.Settings.Find(primary).CustomKelvin == 4200,
                "material warmth routes through gamma acceptance and saves Custom");
            Send(MaterialAction.PresetDay);
            PumpUntil(() => fixture.Worker.Idle, "material preset");
            Assert(fixture.Settings.Find(primary).CustomBrightnessPercent == 37 && fixture.Settings.Find(primary).CustomKelvin == 4200,
                "material presets preserve Custom");
            Send(MaterialAction.Custom);
            PumpUntil(() => fixture.Worker.Idle, "material Custom restore");
            Assert(host.Capture().Displays.Single(d => d.Key == primary) is { Brightness: 37, Kelvin: 4200 },
                "material Custom restores both brightness and warmth");
            ClickMaterial(window, "BrightnessValue");
            var input = (WpfText)window.FindName("BrightnessInput"); input.Text = "bad";
            writes = fixture.Transport.Writes;
            BoxKey(window, input, System.Windows.Input.Key.Enter);
            Assert(fixture.Transport.Writes == writes && input.IsVisible && ((System.Windows.Controls.TextBlock)window.FindName("BrightnessHint")).Text.Contains("from 0 to 100"),
                "invalid material exact entry is rejected without a write");
            input.Text = "41";
            BoxKey(window, input, System.Windows.Input.Key.Enter);
            PumpUntil(() => fixture.Worker.Idle, "material exact entry");
            Assert(host.Capture().Displays.Single(d => d.Key == primary).Brightness == 41,
                "material exact entry applies to its captured display");
            void SliderKey(System.Windows.Input.Key key)
            {
                brightness.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                    System.Windows.PresentationSource.FromVisual(window), 0, key)
                    { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
            }
            SliderKey(System.Windows.Input.Key.Right);
            PumpUntil(() => fixture.Worker.Idle, "material keyboard adjustment");
            Assert(host.Capture().Displays.Single(d => d.Key == primary).Brightness == 42,
                "material keyboard arrow requests one hardware unit");
            SliderKey(System.Windows.Input.Key.Left);
            SliderKey(System.Windows.Input.Key.Enter);
            Assert(input.Visibility == System.Windows.Visibility.Visible,
                "material slider Enter opens exact entry");
            // The last keyboard adjustment can still have worker completion and a debounced
            // ordinary checkpoint queued. Settle both before observing appearance side effects;
            // otherwise a slower host opens a correctly disabled menu and our synthetic Click
            // bypasses its IsEnabled state while the controller correctly refuses the save.
            PumpUntil(() => fixture.Worker.Idle, "material manual adjustments before appearance observation");
            Checkpoint(fixture);
            input.Text = "draft";
            foreach (var (action, value, saved) in new (MaterialAction, int, Func<AppSettings, bool>)[]
            {
                (MaterialAction.Room, 2, s => s.DeskRoom == "night"), (MaterialAction.Room, 1, s => s.DeskRoom == "day"), (MaterialAction.Room, 0, s => s.DeskRoom == "light"),
                (MaterialAction.Moths, 0, s => !s.DeskMoths), (MaterialAction.Moths, 1, s => s.DeskMoths),
                (MaterialAction.Language, 1, s => s.DeskLanguage == "ja"), (MaterialAction.Language, 2, s => s.DeskLanguage == "zh-Hant"), (MaterialAction.Language, 0, s => s.DeskLanguage == "en"),
            })
            {
                writes = fixture.Transport.Writes; gamma = fixture.GammaWrites; int generation = host.Capture().Generation;
                Send(action, value); SettleSettings(fixture); window.RefreshState();
                Assert(fixture.Transport.Writes == writes && fixture.GammaWrites == gamma && fixture.Scans == scans && host.Capture().Generation == generation && input.Text == "draft",
                    $"{action} {value} preserves a draft and causes no hardware work");
                Assert(saved(fixture.Settings) && saved(AppSettings.Load(fixture.SettingsPath)), $"{action} {value} persists after a confirmed save");
            }
            Assert(fixture.Settings is { MaterialFinish: "smoke", MaterialBackdrop: "mica" }, "the earlier appearance choice stays in the file for the version that knows it");
            CheckDeskSheets(fixture, window, host);
            Send(MaterialAction.SelectDisplay, key: "desk-fixture-1");
            Assert(input.Visibility == System.Windows.Visibility.Collapsed, "selection closes a stale draft");
            ClickMaterial(window, "MoreButton");
            Assert(window.FindName("Contrast") == null, "a screen without contrast is not offered a contrast slider");
            ClickMaterial(window, "SheetClose");
            writes = fixture.Transport.Writes;
            Send(MaterialAction.Contrast, 70);
            Assert(fixture.Transport.Writes == writes, "unsupported material adjustment cannot reach transport");
            Send(MaterialAction.SelectDisplay, key: primary);
            SettleSettings(fixture);
            writes = fixture.Transport.Writes;
            ClickMaterial(window, "SettingsButton");
            var caps = Picks(window).Where(p => p.Content is System.Windows.Controls.TextBlock t && t.Text is "0%" or "1%" or "2%" or "3%" or "4%" or "5%").ToArray();
            Assert(caps.Length == 6 && caps.All(p => p.IsEnabled) && caps[5].IsChecked == true, "settings offer all six Night saver brightness caps");
            caps[0].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            SettleSettings(fixture); window.RefreshState();
            Assert(caps[0].IsChecked == true && caps[5].IsChecked == false, "the chosen cap is shown once it is saved");
            ClickMaterial(window, "SheetClose");
            Assert(host.Capture().NightBrightnessPercent == 0 &&
                AppSettings.Load(fixture.SettingsPath).NightBrightnessFor(primary) == 0 && fixture.Transport.Writes == writes,
                "material Night saver cap persists per display without applying brightness");
            Assert(System.Windows.Automation.AutomationProperties.GetHelpText((WpfButton)window.FindName("NightButton")).Contains("0%"),
                "material help reflects the selected display's zero cap");
            Send(MaterialAction.NightBrightness, 9, key: primary);
            Assert(host.Capture().NightBrightnessPercent == 0, "invalid material cap requests are rejected");
            Send(MaterialAction.NightSaver);
            PumpUntil(() => fixture.Worker.Idle, "material Night saver");
            Assert(host.Capture().NightActive && fixture.Settings.NightDimActiveFor(primary) &&
                host.Capture().Displays.Single(d => d.Key == primary).Brightness == 0,
                "material Night saver uses actual recovery records and dims the primary");
            Send(MaterialAction.NightBrightness, 5, key: primary);
            Assert(host.Capture().NightBrightnessPercent == 0, "active Night saver locks its brightness cap");
            foreach (int choice in new[] { 1, 2, 0 })
            {
                writes = fixture.Transport.Writes; gamma = fixture.GammaWrites;
                Send(MaterialAction.Language, choice); SettleSettings(fixture); window.RefreshState();
                window.Width = 660; window.Height = 610; window.UpdateLayout();
                AssertMaterialHeaderFits(window);
                Assert(host.Capture().NightActive && host.Capture().Displays.Single(d => d.Key == primary).Brightness <= 5 &&
                    fixture.Transport.Writes == writes && fixture.GammaWrites == gamma,
                    "preference changes preserve active Night saver and its dim work display");
            }
            window.Width = 1096; window.Height = 767; window.UpdateLayout();
            Send(MaterialAction.NightSaver);
            Assert(!host.Capture().NightActive && !fixture.Settings.NightDimActiveFor(primary),
                "material Night saver ends through the shared restoration path");
            foreach (string sheet in new[] { "report", "levels", "schedule", "estimate" })
            {
                window.OpenSheet(sheet); PumpUntil(() => !SheetText(window).Contains(Words.All["comfort.reading"][0]), "sheet " + sheet);
                Assert(((System.Windows.UIElement)window.FindName("Sheet")).IsVisible, sheet + " opens in the desk window"); window.CloseSheet();
            }
            Assert(fixture.ConnectionHelpCreations + fixture.PresetEditorCreations + fixture.EditorCreations + fixture.ProfileErrors == 0 && fixture.ScheduleEditor == null,
                "nobody who opens an editor falls back into a dialog of the classic window");
            SettleSettings(fixture);
            var old = host.Capture(); Send(MaterialAction.Refresh);
            PumpUntil(() => fixture.Scans > scans && !host.Capture().Reading, "material refresh");
            PumpUntil(() => fixture.Worker.Idle, "material refresh settle");
            writes = fixture.Transport.Writes;
            host.Execute(MaterialAction.Brightness, primary, old.Generation, 91);
            Assert(fixture.Transport.Writes == writes, "stale material generation cannot adjust replacement handles");
            Send(MaterialAction.KeepRunning, 1); SettleSettings(fixture);
            window.Close(); Application.DoEvents(); Application.DoEvents();
            Assert(!fixture.Form.IsDisposed && !window.IsVisible && !fixture.TrayDisposed,
                "material close respects keep-running and retains controller/tray");
            Assert(fixture.Form.RequestReveal(), "singleton activation admits the material shell");
            PumpUntil(() => window.IsVisible, "material reveal");
            Assert(!fixture.Form.Visible && fixture.StartupWrites == startup,
                "material reveal does not expose a second controller or mutate startup");
            if (renderDirectory != null)
            {
                window.RenderReference(Path.Combine(renderDirectory, "desk.png"));
                window.Width = 660; window.Height = 610; window.UpdateLayout();
                AssertMaterialHeaderFits(window);
                Assert(((WpfSlider)window.FindName("Brightness")).ActualWidth > 160, "minimum-size brightness stays usable");
                window.RenderReference(Path.Combine(renderDirectory, "desk-compact.png"));
                window.Width = 1096; window.Height = 767; window.UpdateLayout();
            }
            Send(MaterialAction.Classic); SettleSettings(fixture);
            Assert(fixture.Form.Visible && !window.IsVisible && !fixture.Settings.UseMaterialInterface,
                "classic interface remains reachable and its preference persists");
            Private<PreferencesMenu>(fixture.Form, "_preferencesMenu").Items.OfType<ToolStripMenuItem>()
                .Single(i => i.Text == "Desk window").PerformClick();
            SettleSettings(fixture);
            Assert(window.IsVisible && !fixture.Form.Visible && fixture.Settings.UseMaterialInterface,
                "classic settings return to the same material window");
            Send(MaterialAction.KeepRunning, 0); SettleSettings(fixture);
        }
        using (var fixture = new Fixture(directory, refuseSettingsSave: true, enumerate: _ => DeskDisplays(1), allDisplays: false))
        {
            var host = (IMaterialHost)fixture.Form;
            var window = fixture.Form.OpenMaterialWindow(false);
            window.Left = -30000; window.Top = -30000; window.ShowInTaskbar = false; window.ShowActivated = false; window.Show();
            var s = host.Capture();
            host.Execute(MaterialAction.Moths, s.SelectedKey, s.Generation, 0);
            SettleSettings(fixture); window.RefreshState();
            Assert(fixture.Settings.DeskMoths && host.Capture() is { Warning: true, Moths: true },
                "failed preference save preserves the active choice with a warning");
            Assert(((System.Windows.Controls.TextBlock)window.FindName("Message")).Text.Length > 0, "the window passes the warning on");
            ClickMaterial(window, "SettingsButton");
            Assert(Switches(window)[0].IsChecked == true, "failed preference save cannot mislabel the active choice");
        }
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        using (var fixture = new Fixture(directory, enumerate: _ => DeskDisplays(1), allDisplays: false,
            writeSettings: write => { entered.Set(); release.Wait(); return write(); }))
        {
            try
            {
                var host = (IMaterialHost)fixture.Form;
                var window = fixture.Form.OpenMaterialWindow(false);
                window.Left = -30000; window.Top = -30000; window.ShowInTaskbar = false; window.ShowActivated = false; window.Show();
                var s = host.Capture(); host.Execute(MaterialAction.Moths, s.SelectedKey, s.Generation, 0);
                Assert(entered.Wait(TimeSpan.FromSeconds(3)), "material preference write reaches controlled pending state");
                window.Close(); Application.DoEvents(); Application.DoEvents();
                Assert(!fixture.Form.IsDisposed && window.IsVisible && fixture.Settings.DeskMoths,
                    "material close waits for a pending save without activating the draft");
                ClickMaterial(window, "SettingsButton");
                Assert(Switches(window).All(b => !b.IsEnabled) && Picks(window).All(p => !p.IsEnabled), "pending save disables competing choices in settings");
                ClickMaterial(window, "SheetClose");
                release.Set(); SettleSettings(fixture);
                Assert(!fixture.Settings.DeskMoths, "pending material save activates only after confirmation");
            }
            finally { release.Set(); }
        }
        using (var fixture = new Fixture(directory, enumerate: _ => DeskDisplays(1), allDisplays: false,
            settingsFactory: path => { File.WriteAllText(path, "[]"); return AppSettings.Load(path); }))
        {
            RequestSettings(fixture); SettleSettings(fixture);
            var window = fixture.Form.OpenMaterialWindow(false);
            window.Left = -30000; window.Top = -30000; window.ShowInTaskbar = false; window.ShowActivated = false; window.Show();
            ClickMaterial(window, "SettingsButton");
            Assert(Switches(window).All(b => !b.IsEnabled) && Descend(window).OfType<System.Windows.Controls.TextBlock>().Any(t => t.IsVisible && t.Text.Contains("Exit and open LumenDeck again")),
                "protected settings explain why choices are unavailable");
        }
    }

    private static void AssertMaterialHeaderFits(MaterialWindow window)
    {
        // The name may step aside and the clock may drop its words. Everything that does something stays.
        var names = new[] { "ClockButton", "IdentifyButton", "SettingsButton" };
        double right = 0;
        foreach (string name in names)
        {
            var element = (System.Windows.FrameworkElement)window.FindName(name);
            var bounds = element.TransformToAncestor(window).TransformBounds(new System.Windows.Rect(element.RenderSize));
            Assert(element.IsVisible && bounds.Left >= right && bounds.Right <= window.ActualWidth && bounds.Top >= 0,
                "minimum-size header keeps " + name + " visible without overlap");
            if (element is WpfButton { Content: string } button)
            {
                var text = new System.Windows.Controls.TextBlock { Text = button.Content.ToString(), FontFamily = button.FontFamily,
                    FontSize = button.FontSize, FontWeight = button.FontWeight, Language = button.Language }; // the outline is drawn inside the padding
                text.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert(button.ActualWidth + 1 >= text.DesiredSize.Width + button.Padding.Left + button.Padding.Right,
                    "minimum-size header fits full " + button.Content + " label");
            }
            right = bounds.Right;
        }
    }

    private static IEnumerable<System.Windows.DependencyObject> Descend(System.Windows.DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var below in Descend(child)) yield return below;
        }
    }
    private static GlassPane[] Panes(MaterialWindow window) { window.UpdateLayout(); return Descend(window).OfType<GlassPane>().ToArray(); }
    private static System.Windows.Controls.RadioButton[] Picks(MaterialWindow window) { window.UpdateLayout(); return Descend(window).OfType<System.Windows.Controls.RadioButton>().ToArray(); }
    private static System.Windows.Controls.CheckBox[] Switches(MaterialWindow window) { window.UpdateLayout(); return Descend(window).OfType<System.Windows.Controls.CheckBox>().ToArray(); }
    private static void BoxKey(MaterialWindow window, System.Windows.UIElement target, System.Windows.Input.Key key)
    {
        foreach (var routed in new[] { System.Windows.Input.Keyboard.PreviewKeyDownEvent, System.Windows.Input.Keyboard.KeyDownEvent })
            target.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, System.Windows.PresentationSource.FromVisual(window), 0, key) { RoutedEvent = routed });
    }
}
