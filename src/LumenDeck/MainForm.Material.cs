using LumenDeck.Material;

namespace LumenDeck;

internal partial class MainForm : IMaterialHost
{
    private MaterialWindow _materialWindow;
    private bool _materialActive;
    private string _materialStatus = "Reading displays…";
    private bool _materialWarning;
    /// <summary>The warning for the desk: which sentence, and its values one per line.</summary>
    private string _materialNote = "", _materialValues = "";
    /// <summary>The words of the desk outside its window: the tray, a dark cover. Null while everything there is English anyway.</summary>
    private Words DeskWords => _host.EnableMaterialInterface && _settings.UseMaterialInterface && _settings.DeskLanguage is "ja" or "zh-Hant" ? new Words(_settings.DeskLanguage) : null;
    /// <summary>The English text, or the desk's word for it. Without a word the longer English help is left out rather than mixed in.</summary>
    private string InWords(string english, string word = null) => DeskWords is not { } words ? english : word == null ? "" : words[word];
    /// <summary>What the desk calls a screen: its own name, or "Screen 1" in the desk's language when it has none.</summary>
    private string NameOnDesk(string name) => Monitor.Plain(name, new Words(_settings.DeskLanguage)["screen"]);
    private bool UiVisible => _materialActive
        ? _materialWindow is { IsVisible: true } && _materialWindow.WindowState != System.Windows.WindowState.Minimized
        : Visible && WindowState != FormWindowState.Minimized;
    /// <summary>The desk is up and the classic window is hidden: its wording waits until somebody opens it.</summary>
    private bool ClassicUnseen => _materialActive && !Visible;
    private void CatchUpClassic()
    {
        foreach (var card in _cards) card.CatchUp();
        if (_materialStatus.Length > 0) _status?.Set(_materialStatus, _materialWarning ? StatusKind.Warn : StatusKind.Info);
        UpdateSettingsSaveFeedback();
    }
    private IWin32Window DialogOwner => _materialActive && _materialWindow != null
        ? new MaterialOwner(new System.Windows.Interop.WindowInteropHelper(_materialWindow).Handle) : this;
    private sealed record MaterialOwner(IntPtr Handle) : IWin32Window;

    internal MaterialWindow OpenMaterialWindow(bool show = true)
    {
        if (_materialWindow == null)
        {
            _materialWindow = new MaterialWindow(this);
            _materialWindow.Title = Text;
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_materialWindow);
        }
        _materialActive = true;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Hide();
        if (show) _materialWindow.Reveal();
        return _materialWindow;
    }

    private void ShowClassicWindow(MonitorCard advanced = null)
    {
        _materialActive = false;
        _materialWindow?.Hide();
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (advanced != null && !advanced.IsDisposed)
        {
            SetAllDisplays(false);
            PickDisplay(advanced.Monitor);
            advanced.OpenExtraControls();
        }
    }

    private void RequestMaterialInterface(bool enabled)
    {
        if (_reallyClosing) return;
        Persist("interface", () =>
        {
            bool previous = _settings.UseMaterialInterface;
            _ = SaveSettingsAsync(draft: new SettingsDraft(
                () => _settings.UseMaterialInterface = enabled, () => _settings.UseMaterialInterface = previous,
                "Saving interface preference…", "Previous interface retained.",
                () => { if (enabled) OpenMaterialWindow(); else ShowClassicWindow(); }));
        });
    }

    MaterialSnapshot IMaterialHost.Capture()
    {
        var saveState = CurrentSettingsSaveState();
        var displays = _cards.Where(c => !c.IsDisposed).Select(CaptureDisplay).ToArray();
        return WithDesk(new MaterialSnapshot(_generation, _selectedMonitorKey, displays,
            _scanState == DisplayScanState.Reading, _materialStatus, _materialWarning,
            _nightSaver.Count > 0, _nightButton.Enabled, (_workMonitor.SelectedItem as WorkScreenChoice)?.Key,
            _settingsWriteRunning,
            _settings.MinimiseToTray, _settings.StartMinimised, _startupPreference.Enabled ? _startupPreference.Checked : null,
            _settings.ReapplyColourOnStart, SettingsSaveFeedback.Caption(saveState),
            _materialScheduleSummary)
        {
            Note = _materialNote, NoteValues = _materialValues,
            PreferencesLocked = SettingsSaveFeedback.RequiresReopen(saveState),
            DayHelp = DeskCommandBar.PresetHelp(_settings.PresetLevel("Day"), "on every screen"),
            EveningHelp = DeskCommandBar.PresetHelp(_settings.PresetLevel("Evening"), "on every screen"),
            NightHelp = DeskCommandBar.PresetHelp(_settings.PresetLevel("Night"), "on every screen"),
            NightBrightnessPercent = _settings.NightBrightnessFor((_workMonitor.SelectedItem as WorkScreenChoice)?.Key),
        });
    }

    void IMaterialHost.Execute(MaterialAction action, string key, int generation, int value)
    {
        if (_comfortSessionActive) return;
        if (_reallyClosing || IsDisposed || Disposing || !Enabled || !UiVisible ||
            _profileEditor != null || _presetEditor != null || _scheduleEditor != null || _profileEditorOpening) return;
        if (ExecuteDesk(action, generation, value)) return;
        // Commands always resolve against the current scan, never a retained Monitor reference.
        var card = generation == _generation && CanAdjustDisplays
            ? _cards.SingleOrDefault(c => !c.IsDisposed && c.Monitor.StableKey == key) : null;
        switch (action)
        {
            case MaterialAction.Refresh: if (_refreshButton.Enabled) _ = RebuildAsync(); return;
            case MaterialAction.Identify: if (CanAdjustDisplays) IdentifyOverlay.Show(_monitors, called: m => NameOnDesk(m.DisplayName), where: m => new Words(_settings.DeskLanguage).Where(CaptureDisplay(_cards.First(c => c.Monitor == m)), [.. _cards.Select(CaptureDisplay)])); return;
            // Always answered: a hand that could not be noted must not inherit the light from before an earlier pull.
            case MaterialAction.CordTaken: _pull = generation == _generation && CanAdjustDisplays && _nightSaver.Count == 0 ? TakeCord() : null; return;
            case MaterialAction.NightSaver: if (_nightButton.Enabled) { if (value == 0) ToggleNightSaver(); else PullNightSaver(); } return;
            case MaterialAction.RetrySave: RetrySettingsSave(); return;
            case MaterialAction.Startup: ChangePreference(AppPreference.WindowsStartup, value != 0); return;
            case MaterialAction.StartMinimised: Keep(AppPreference.StartMinimised); return;
            case MaterialAction.KeepRunning: Keep(AppPreference.KeepRunning); return;
            case MaterialAction.ReapplyWarmth: Keep(AppPreference.ReapplyWarmth); return;
            case MaterialAction.Classic: RequestMaterialInterface(false); return;
            case MaterialAction.Exit: _reallyClosing = true; Close(); return;
        }
        void Keep(AppPreference preference) => Persist(preference.ToString(), () => _ = SaveSettingsAsync(preference, value != 0));
        if (generation != _generation || !CanAdjustDisplays) return;
        switch (action)
        {
            case MaterialAction.AllDay: ApplyLevel("Day"); return;
            case MaterialAction.AllEvening: ApplyLevel("Evening"); return;
            case MaterialAction.AllNight: ApplyLevel("Night"); return;
            case MaterialAction.AllCustom: ApplyCustom(); return;
            case MaterialAction.WarmthOff: WarmthOff(); return;
        }
        if (card == null) return;
        if (action is MaterialAction.Brightness or MaterialAction.PresetDay or MaterialAction.PresetEvening or MaterialAction.PresetNight or
            MaterialAction.Custom or MaterialAction.Shoo or MaterialAction.UndoShoo or MaterialAction.BackToRemembered or MaterialAction.AskAgain) ReadBackPanelsSoon();
        switch (action)
        {
            case MaterialAction.Shoo: Shoo(card); break;
            case MaterialAction.UndoShoo: UndoShoo(card); break;
            case MaterialAction.Remember: RememberLight(card); break;
            case MaterialAction.BackToRemembered: BackToRemembered(card); break;
            case MaterialAction.AskAgain: AskAgain(card); break;
            case MaterialAction.BrightIsFine:
                string name = card.Monitor.DisplayName;
                KeepChoice("bright " + key, () => _settings.BrightIsFineFor(key), fine => _settings.SetBrightIsFine(key, name, fine), value != 0);
                break;
            case MaterialAction.SelectDisplay: _selectedMonitorKey = key; ApplyDisplayView(); break;
            case MaterialAction.Brightness: card.RequestManualAdjustment(AdjustmentControl.Brightness, value); break;
            case MaterialAction.Contrast: card.RequestManualAdjustment(AdjustmentControl.Contrast, value); break;
            case MaterialAction.Warmth: card.RequestManualAdjustment(AdjustmentControl.Warmth, value); break;
            case MaterialAction.PresetDay: card.RequestPreset("Day"); break;
            case MaterialAction.PresetEvening: card.RequestPreset("Evening"); break;
            case MaterialAction.PresetNight: card.RequestPreset("Night"); break;
            case MaterialAction.Custom: card.RequestPreset(Presets.CustomName); break;
            case MaterialAction.Blank: ToggleScreenBlank(card); break;
            case MaterialAction.DismissWarning: card.DismissWarning(); break;
            case MaterialAction.WorkDisplay:
                if (_nightSaver.Count > 0) break;
                // Night saver was already asked to start on another screen.
                if (_afterSave.Any(a => a.What == NightStart)) { Warn("save.busy", "Night saver is about to start. Choose its work display before starting it."); break; }
                _workWanted = key;
                Persist("work display", async () =>
                {
                    string previous = _settings.NightWorkMonitorKey;
                    await SaveSettingsAsync(draft: new SettingsDraft(
                        () => _settings.NightWorkMonitorKey = key, () => _settings.NightWorkMonitorKey = previous,
                        "Saving Night saver work display…", "Previous work display retained.",
                        () => { if (_nightSaver.Count == 0) PopulateWorkScreens(); UpdateNightSaver(); SetStatus("Night saver work display saved."); }));
                    if (_workWanted == key) _workWanted = null;
                });
                break;
            case MaterialAction.NightBrightness:
                if (key == (_workMonitor.SelectedItem as WorkScreenChoice)?.Key) ChangeNightBrightness(key, value);
                break;
        }
    }

    void IMaterialHost.CloseRequested() { if (!_reallyClosing && !IsDisposed) Close(); }
    void IMaterialHost.MinimiseRequested()
    {
        if (_settings.MinimiseToTray) _materialWindow?.Hide();
    }
    void IMaterialHost.VisibilityChanged() { if (_materialWindow?.IsVisible != true) _visibilityGeneration++; }
}
