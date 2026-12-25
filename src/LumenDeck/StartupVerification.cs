using System.Reflection;

namespace LumenDeck;

/// <summary>Bounded GUI runtime probe for extracted packages; no real desk or user state.</summary>
internal static class StartupVerification
{
    public static int Run()
    {
        try
        {
            ApplicationConfiguration.Initialize();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            using var iconStream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("LumenDeck.assets.LumenDeck.ico");
            if (iconStream == null) return 3;
            using var icon = new Icon(iconStream);
            using var form = new VerificationForm { Icon = icon };
            using var commands = new DeskCommandBar();
            using var guide = new ConnectionGuide { Dock = DockStyle.Fill };
            guide.SetMonitors(Array.Empty<Monitor>());
            form.Controls.Add(guide);
            form.Controls.Add(commands);
            int result = 3;
            form.Shown += (_, _) =>
            {
                try
                {
                    using var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
                    form.DrawToBitmap(image, form.ClientRectangle);
                    using var report = new SupportReportView { Dock = DockStyle.Fill };
                    report.SetReport(SupportReport.Create(Array.Empty<Monitor>(), DisplayScanState.Ready,
                        Cli.VersionText, Environment.OSVersion.Version));
                    form.Controls.Add(report);
                    report.BringToFront();
                    report.DrawToBitmap(image, report.ClientRectangle);
                    string probePath = Path.Combine(Path.GetTempPath(), "LumenDeck-profile-probe-" + Guid.NewGuid().ToString("N") + ".json");
                    using var editor = new ProfileEditorView(PanelProfileStore.Open(probePath, "Synthetic display", false),
                        new ProfileEditorContext("Synthetic display", false, 50)) { Dock = DockStyle.Fill };
                    form.Controls.Add(editor);
                    editor.BringToFront();
                    editor.DrawToBitmap(image, editor.ClientRectangle);
                    // Its save delegate refuses: the probe must never write settings.
                    using var presets = new PresetEditorView(new PresetEditorContext(Presets.Levels,
                        [new PresetPreviewDisplay("Synthetic display", PanelDatabase.FallbackFor(false), false)]),
                        _ => Task.FromResult(SettingsSaveResult.Unavailable)) { Dock = DockStyle.Fill };
                    form.Controls.Add(presets);
                    presets.BringToFront();
                    presets.DrawToBitmap(image, presets.ClientRectangle);
                    using var schedule = new PresetScheduleView(new ScheduleEditorContext(false,
                        [.. PresetSchedule.Names.Select(n => new ScheduleRowDraft(n, false, PresetSchedule.DefaultStarts[n]))],
                        Presets.Levels),
                        slots => new ScheduleOutlook(PresetSchedule.At(slots, new DateTime(2000, 1, 1, 12, 0, 0)), false, false),
                        _ => Task.FromResult(SettingsSaveResult.Unavailable)) { Dock = DockStyle.Fill };
                    form.Controls.Add(schedule);
                    schedule.BringToFront();
                    schedule.DrawToBitmap(image, schedule.ClientRectangle);
                    using var settings = new PreferencesMenu();
                    settings.Synchronize(new PreferenceState(null, true, true, false));
                    settings.PerformLayout();
                    settings.CreateControl();
                    using var settingsImage = new Bitmap(settings.Width, settings.Height);
                    settings.DrawToBitmap(settingsImage, settings.ClientRectangle);
                    string channel = "LumenDeck.PackageProbe." + Guid.NewGuid().ToString("N");
                    int reveals = 0;
                    using var activation = new InstanceActivation(() => { Interlocked.Increment(ref reveals); return true; }, channel);
                    if (!activation.Start() ||
                        !InstanceActivation.RequestAsync(channel, 2000, _ => { }).GetAwaiter().GetResult() ||
                        Volatile.Read(ref reveals) != 1) return;
                    // Exercise WPF XAML, resources and native material fallback in the
                    // extracted single-file package without constructing a device controller.
                    var material = new LumenDeck.Material.MaterialWindow(new MaterialProbeHost())
                    {
                        WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                        Left = -30000, Top = -30000, ShowActivated = false, ShowInTaskbar = false,
                    };
                    try
                    {
                        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(material);
                        material.Show(); material.UpdateLayout(); material.RefreshState();
                        if (material.ActualWidth < 600 || material.FindName("NightButton") == null) return;
                    }
                    finally { material.Shutdown(); }
                    result = 0;
                }
                finally { form.BeginInvoke((Action)form.Close); }
            };
            // A WinForms exception must fail this probe without opening a modal
            // dialog in a CI runner or writing a user's error log.
            System.Threading.ThreadExceptionEventHandler failure = (_, _) => { result = 3; form.Close(); };
            Application.ThreadException += failure;
            try { Application.Run(form); }
            finally { Application.ThreadException -= failure; }
            return result;
        }
        catch { return 3; }
    }

    private sealed class VerificationForm : Form
    {
        public VerificationForm()
        {
            Font = Theme.Body;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(780, 620);
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-30000, -30000);
            ShowInTaskbar = false;
        }
        protected override bool ShowWithoutActivation => true;
    }

    private sealed class MaterialProbeHost : LumenDeck.Material.IMaterialHost
    {
        public LumenDeck.Material.MaterialSnapshot Capture() => new(1, "", [], false,
            "Synthetic package verification", false, false, false, "", false,
            false, false, false, false, "No settings accessed", "");
        public void Execute(LumenDeck.Material.MaterialAction action, string key, int generation, int value = 0) =>
            throw new InvalidOperationException("The package probe cannot execute product actions.");
        public void CloseRequested() { }
        public void MinimiseRequested() { }
        public void VisibilityChanged() { }

        // The sheets belong to the product too. The probe only draws the window.
        private static InvalidOperationException Refuse() => new("The package probe cannot open an editor.");
        public LumenDeck.Material.MaterialLevels OpenLevels() => throw Refuse();
        public Task<LumenDeck.Material.MaterialSave> SaveLevels(IReadOnlyList<LumenDeck.Material.MaterialLevel> levels) => throw Refuse();
        public IReadOnlyList<LumenDeck.Material.MaterialTime> OpenSchedule() => throw Refuse();
        public LumenDeck.Material.MaterialOutlook Outlook(IReadOnlyList<LumenDeck.Material.MaterialTime> times) => throw Refuse();
        public Task<LumenDeck.Material.MaterialSave> SaveSchedule(bool on, IReadOnlyList<LumenDeck.Material.MaterialTime> times) => throw Refuse();
        public Task<LumenDeck.Material.MaterialEstimate> OpenEstimate(string key, int generation) => throw Refuse();
        public Task<LumenDeck.Material.MaterialSave> SaveEstimate(LumenDeck.Material.MaterialEstimate opened, int peak, int floor, bool measured, string note, bool remove) => throw Refuse();
        public Task<LumenDeck.Material.MaterialComfort> OpenComfort(string key, int generation) => throw Refuse();
        public Task<LumenDeck.Material.MaterialComfort> Comfort(LumenDeck.Material.MaterialComfortStep step, string picture = "") => throw Refuse();
        public void CloseComfort() { }
        public Task<IReadOnlyList<LumenDeck.Material.MaterialOffer>> LoadOffers(string key, int generation) => throw Refuse();
        public void SetOffer(string key, int generation, int code, int value) => throw Refuse();
        public string ShortcutText(int virtualKey, bool control, bool alt, bool shift) => throw Refuse();
        public Task<LumenDeck.Material.MaterialSave> SaveShortcut(string key, int generation, string text) => throw Refuse();
        public string Version => "";
        public string Build => "";
        public string Report() => throw Refuse();
    }
}
