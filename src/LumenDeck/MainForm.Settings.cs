namespace LumenDeck;

internal partial class MainForm
{
    private bool _settingsWriteRunning;
    /// <summary>The running write is only a checkpoint of the present state. Nobody waits for its result.</summary>
    private bool _routineWrite;
    private bool _settingsDirty;
    private long _settingsSaveRevision;
    private long? _settingsConfirmedRevision;
    private SettingsSaveResult? _settingsSaveOutcome;
    private sealed record ShortcutChange(string Key, string Name, string Previous, string Wanted);

    private void ChangeTheme(string requested)
    {
        if (_reallyClosing || _settingsWriteRunning || SettingsSaveFeedback.RequiresReopen(CurrentSettingsSaveState())) return;
        string wanted = Theme.Normalize(requested);
        if (wanted == _settings.ThemeId) return;
        string previous = _settings.ThemeId;
        _ = SaveSettingsAsync(draft: new SettingsDraft(
            () => _settings.ThemeId = wanted, () => _settings.ThemeId = previous,
            "Saving theme…", "The previous theme is still active.", () =>
            {
                Theme.Select(wanted);
                SetStatus(Theme.HighContrast
                    ? "Theme saved. Windows high contrast is currently in use."
                    : $"{Theme.Palettes.First(p => p.Id == wanted).Name} theme saved.");
            }));
    }

    /// <summary>
    /// A settings value captured into a save without becoming active. Install
    /// puts the draft in place, Restore puts the active value back, and
    /// Activated runs once the draft is installed after a confirmed save.
    /// </summary>
    private sealed record SettingsDraft(Action Install, Action Restore, string Saving, string Kept, Action Activated);

    /// <summary>
    /// Requests that need the settings file while an earlier write still holds it. A routine checkpoint
    /// follows every adjustment and every scan, so without this a press that happened to land on one was
    /// refused: Night saver could not write down the way back, and so did not start.
    /// A waiting request holds what was asked for: the screen, the values and the scan of that moment. In its
    /// turn it does exactly that, or nothing and says so. It must never look up the present state to fill a gap.
    /// </summary>
    private readonly List<(string What, Action Do)> _afterSave = [];

    /// <summary>True when the request now waits for the running write. A repeated toggle takes the first one back.</summary>
    private bool AfterSave(string what, Action act, bool toggle = false)
    {
        if (!_settingsWriteRunning) return false;
        if (_afterSave.RemoveAll(a => a.What == what) == 0 || !toggle) _afterSave.Add((what, act));
        return true;
    }

    /// <summary>A newer wish that says the opposite takes a waiting one back.</summary>
    private bool TakeBack(Func<string, bool> what) => _afterSave.RemoveAll(a => what(a.What)) > 0;

    /// <summary>
    /// Writes one accepted choice, now or right after the running write. <paramref name="write"/> already holds
    /// the choice, so a window that is hidden meanwhile, or a new scan, changes nothing about it.
    /// </summary>
    private void Persist(string what, Action write)
    {
        void Go()
        {
            if (SettingsSaveFeedback.RequiresReopen(CurrentSettingsSaveState())) Warn(SettingsFailureWord(), SettingsFailureAdvice());
            else write();
        }
        if (!AfterSave(what, Go)) Go();
    }

    private void RunAfterSave()
    {
        while (_afterSave.Count > 0 && !_settingsWriteRunning && !IsDisposed && !Disposing && !_reallyClosing)
        {
            var next = _afterSave[0].Do;
            _afterSave.RemoveAt(0);
            next();
        }
    }

    private void RequestShortcutSave(string key, string name, string wanted)
    {
        if (_reallyClosing || IsDisposed || Disposing) return;
        if (_settingsWriteRunning)
        {
            Warn("save.busy", "Settings save pending. Retry the shortcut after it finishes.");
            return;
        }
        _ = SaveSettingsAsync(shortcut: new ShortcutChange(key, name, _settings.ScreenBlankHotkeyFor(key), wanted));
    }

    private void RequestSettingsSave()
    {
        if (_reallyClosing || IsDisposed || Disposing) return;
        MarkSettingsChanged();
        if (_settingsWriteRunning) { _settingsDirty = true; return; }
        _ = SaveSettingsAsync();
    }

    private async Task<SettingsSaveResult> SaveSettingsAsync(AppPreference? preference = null, bool wanted = false,
        ShortcutChange shortcut = null, SettingsDraft draft = null)
    {
        _settingsWriteRunning = true;
        _routineWrite = preference == null && shortcut == null && draft == null;
        _settingsDirty = false;
        long capturedRevision = _settingsSaveRevision;
        bool previous = preference switch
        {
            AppPreference.StartMinimised => _settings.StartMinimised,
            AppPreference.KeepRunning => _settings.MinimiseToTray,
            AppPreference.ReapplyWarmth => _settings.ReapplyColourOnStart,
            AppPreference.MicaTitleBar => _settings.UseMicaTitleBar,
            _ => false,
        };
        SettingsSaveOperation operation = null;
        SettingsSaveResult result = SettingsSaveResult.Failed;
        try
        {
            // Capture the requested flag without activating it. Other messages
            // cannot observe the draft because no await/message pump intervenes.
            if (preference.HasValue) SetPreference(preference.Value, wanted);
            if (shortcut != null) _settings.SetScreenBlankHotkey(shortcut.Key, shortcut.Name, shortcut.Wanted);
            draft?.Install();
            try { operation = _settings.PrepareSave(); }
            finally
            {
                if (preference.HasValue) SetPreference(preference.Value, previous);
                if (shortcut != null) _settings.SetScreenBlankHotkey(shortcut.Key, shortcut.Name, shortcut.Previous);
                draft?.Restore();
            }
            SynchronizePreferences();
            UpdateNightSaver();
            if (preference.HasValue) SetStatus("Saving preference. Previous preference remains active.");
            if (shortcut != null) SetStatus("Saving shortcut. Previous shortcut remains active.");
            if (draft != null) SetStatus(draft.Saving);
            try
            {
                result = operation == null ? SettingsSaveResult.Busy
                    : await Task.Run(() => _host.WriteSettings(operation.Write));
            }
            catch { result = SettingsSaveResult.Failed; }
            if (result == SettingsSaveResult.Saved && operation?.WasSaved != true)
                result = SettingsSaveResult.Failed;

            if (!IsDisposed && !Disposing && !_reallyClosing && result == SettingsSaveResult.Saved)
            {
                if (preference.HasValue) SetPreference(preference.Value, wanted);
                if (preference == AppPreference.MicaTitleBar) WindowChrome.Apply(this, wanted);
                if (shortcut != null) _settings.SetScreenBlankHotkey(shortcut.Key, shortcut.Name, shortcut.Wanted);
                draft?.Install();
            }
        }
        finally
        {
            // Keep checkpoint admission closed until the active UI flag settles.
            operation?.Complete(result);
            _settingsWriteRunning = false;
        }
        if (IsDisposed || Disposing || _reallyClosing) return result;
        RecordSettingsSave(result, capturedRevision);
        SynchronizePreferences();
        UpdateNightSaver();
        if (result != SettingsSaveResult.Saved)
            Warn(SettingsFailureWord(), SettingsFailureAdvice() + (preference.HasValue ? " Previous preference remains active."
                : shortcut != null ? " Previous shortcut remains active."
                : draft?.Kept ?? ""));
        else if (preference.HasValue)
            SetStatus(preference.Value switch
            {
                AppPreference.StartMinimised => wanted ? (_settings.MinimiseToTray ? "Next launch starts in the notification area." : "Next launch starts minimised on the taskbar.") : "Next launch shows the control window.",
                AppPreference.KeepRunning => wanted ? "Closing or minimising keeps LumenDeck running. Use tray Exit to quit." : "Closing exits LumenDeck; minimising keeps it on the taskbar.",
                AppPreference.MicaTitleBar => wanted
                    ? "Mica title bar preference saved. Windows uses the material where supported, with a solid fallback."
                    : "Mica title bar is off. The slate title bar is restored.",
                _ => wanted ? "Reapply warmth is on for the next scan. Current warmth is unchanged." : "Warmth reapplication is off. Current warmth is unchanged.",
            });
        else if (shortcut != null)
        {
            foreach (var card in _cards.Where(c => c.Monitor.StableKey == shortcut.Key))
                card.SetScreenBlankShortcutText(shortcut.Wanted);
            RegisterScreenBlankHotkeys();
            bool connected = _cards.Any(c => c.Monitor.StableKey == shortcut.Key);
            bool active = string.IsNullOrEmpty(shortcut.Wanted) ||
                _screenBlankHotkeys.Values.Any(c => c.Monitor.StableKey == shortcut.Key);
            if (string.IsNullOrEmpty(shortcut.Wanted)) SetStatus("Screen-blank shortcut cleared.");
            else if (!connected) Warn("shortcut.later", "Shortcut saved. Reconnect the display to use it.");
            else if (active) SetStatus($"{shortcut.Wanted} now toggles the display's reversible blackout.");
            else Warn("shortcut.held", $"{shortcut.Wanted} was saved, but Windows refused registration; another app may use it.", shortcut.Wanted, shortcut.Name);
        }
        else draft?.Activated();
        // Capture again only after completion, so queued ordinary saves cannot
        // write the old preference or a pre-checkpoint recovery record later.
        RunAfterSave();
        if (_settingsDirty) RequestSettingsSave();
        return result;
    }

    private void ShowPresetEditor()
    {
        if (_reallyClosing || IsDisposed || Disposing || !UiVisible ||
            _presetEditor != null || _scheduleEditor != null || _profileEditorOpening) return;
        // Capture values only: a display-change rebuild can dispose cards and
        // monitors while the modal editor's message loop is running.
        var cards = _cards.Where(c => !c.IsDisposed).ToList();
        var displays = cards.Where(c => c.Monitor.SupportsBrightness)
            .Select(c => new PresetPreviewDisplay(c.Monitor.ShownName, PanelDatabase.For(c.Monitor),
                PanelDatabase.HasUserProfile(c.Monitor)))
            .ToArray();
        var context = new PresetEditorContext(_settings.PresetLevels, displays, cards.Count - displays.Length, CapturePresetSource());
        try
        {
            using var editor = _host.CreatePresetEditor(context, levels => InTurn(() => SavePresetLevelsAsync(levels)));
            _presetEditor = editor;
            if (editor.ShowDialog(DialogOwner) != DialogResult.OK && !_reallyClosing && !IsDisposed)
                SetStatus("Preset targets closed. Targets and displays were not changed.");
        }
        finally { _presetEditor = null; }
    }

    internal PresetCapture CapturePresetSource()
    {
        PresetCapture Unavailable(string reason) => new("", 0, 0, reason);
        if (!CanAdjustDisplays) return Unavailable("Wait for display discovery to finish, then reopen this editor.");
        var monitor = _cards.FirstOrDefault(c => !c.IsDisposed && c.Monitor.StableKey == _selectedMonitorKey)?.Monitor;
        if (monitor == null) return Unavailable("Select a display, then reopen this editor.");
        if (!monitor.SupportsBrightness) return Unavailable("The selected display has no brightness control. You can still edit targets manually.");
        if (_blanker.IsBlanked(monitor.StableKey) || _settings.ScreenBlankActiveFor(monitor.StableKey) || KeepNightWorkDisplay(monitor.StableKey))
            return Unavailable("Restore the selected display or end Night saver before capturing a reading level.");
        var observation = _worker.Observe(monitor, DdcWorker.Feature.Brightness);
        if (observation.Kind is not (DdcWorker.ObservationKind.Observed or DdcWorker.ObservationKind.Confirmed) ||
            observation.LastObserved is not int raw)
            return Unavailable("Brightness is pending or unconfirmed. Check the display, wait for readback or Refresh, then reopen this editor.");
        if (Presets.PercentFor(PanelDatabase.For(monitor), 100) == null)
            return Unavailable("The selected display's brightness estimate has no usable range. Edit its brightness estimate first.");
        int nits = Presets.NitsFor(monitor, raw);
        if (!Presets.IsValidTarget(nits, monitor.Kelvin))
            return Unavailable("The selected display's estimate is outside the preset editor's range. Edit the target manually.");
        return new(monitor.DisplayName, nits, monitor.Kelvin);
    }

    /// <summary>
    /// The editor's save. Targets activate only once this save is confirmed;
    /// until then presets keep requesting the previous targets.
    /// </summary>
    private Task<SettingsSaveResult> SavePresetLevelsAsync(IReadOnlyList<Presets.Level> levels)
    {
        if (_reallyClosing || IsDisposed || Disposing) return Task.FromResult(SettingsSaveResult.Failed);
        if (_settingsWriteRunning) return Task.FromResult(SettingsSaveResult.Busy);
        var previous = _settings.PresetTargets;
        var previousLevels = _settings.PresetLevels;
        var wanted = _settings.WithPresetLevels(levels);
        return SaveSettingsAsync(draft: new SettingsDraft(
            () => _settings.PresetTargets = wanted, () => _settings.PresetTargets = previous,
            "Saving preset targets. Previous targets remain active.", " Previous preset targets remain active.",
            () => PresetTargetsActivated(previousLevels)));
    }

    private void PresetTargetsActivated(IReadOnlyList<Presets.Level> previous)
    {
        var current = _settings.PresetLevels;
        _bar.SetPresetHelp(current);
        foreach (var card in _cards.Where(c => !c.IsDisposed)) card.SetPresetHelp(current);
        // A lit preset whose target moved no longer describes the desk: the
        // displays still hold the old request until the preset is chosen again.
        var lit = _modeButtons.FirstOrDefault(m => m.Value.Primary).Key;
        if (lit != null && previous.FirstOrDefault(l => l.Name == lit) is { } before && !current.Contains(before)) SetMode(null);
        SetStatus("Preset targets saved. No display was adjusted; choose a preset to request its new target.");
    }

    private void RetrySettingsSave()
    {
        if (_settingsWriteRunning || _reallyClosing || IsDisposed || Disposing ||
            !SettingsSaveFeedback.CanRetry(CurrentSettingsSaveState())) return;
        RequestSettingsSave();
    }

    private void MarkSettingsChanged()
    {
        _settingsSaveRevision++;
        UpdateSettingsSaveFeedback();
    }

    private void RecordSettingsSave(SettingsSaveResult result, long revision)
    {
        _settingsSaveOutcome = result;
        if (result == SettingsSaveResult.Saved) _settingsConfirmedRevision = revision;
        UpdateSettingsSaveFeedback();
    }

    private SettingsSaveState CurrentSettingsSaveState()
    {
        if (_settingsWriteRunning) return SettingsSaveState.Saving;
        return _settingsSaveOutcome switch
        {
            SettingsSaveResult.SourceChanged => SettingsSaveState.SourceChanged,
            SettingsSaveResult.Unavailable => SettingsSaveState.Unavailable,
            SettingsSaveResult.Busy => SettingsSaveState.Busy,
            SettingsSaveResult.Failed => SettingsSaveState.Failed,
            SettingsSaveResult.Saved when _settingsConfirmedRevision == _settingsSaveRevision => SettingsSaveState.Saved,
            _ => _settingsSaveRevision > 0 ? SettingsSaveState.Waiting : SettingsSaveState.None,
        };
    }

    private void UpdateSettingsSaveFeedback()
    {
        if (_preferencesMenu == null || _bar == null || IsDisposed || Disposing || ClassicUnseen) return;
        var state = CurrentSettingsSaveState();
        _preferencesMenu.SetSaveState(state);
        bool attention = _settingsSaveOutcome.HasValue && _settingsSaveOutcome != SettingsSaveResult.Saved;
        _bar.SettingsButton.Text = attention ? "Settings !" : "Settings";
        _bar.SettingsButton.AccessibleDescription = SettingsSaveFeedback.Explanation(state);
    }
}
