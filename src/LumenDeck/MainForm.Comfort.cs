namespace LumenDeck;

internal partial class MainForm
{
    private ComfortForm _comfortEditor;
    private bool _comfortSessionActive;
    private bool _comfortHardwareChanged;

    private bool MayCompare(MonitorCard card) => !_comfortSessionActive && CanAdjustDisplays && UiVisible &&
        card != null && !card.IsDisposed && _cards.Contains(card) &&
        _nightSaver.Count == 0 && !_monitors.Any(m => _blanker.IsBlanked(m.StableKey)) &&
        !_settings.ScreenBlankActiveFor(card.Monitor.StableKey) && !_settings.NightDimActiveFor(card.Monitor.StableKey) &&
        !SettingsSaveFeedback.RequiresReopen(CurrentSettingsSaveState());

    private async Task<bool> DrainForComfort()
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        bool PendingIo() => !_worker.Idle || _cards.Any(c => c.FeaturesLoading);
        while (PendingIo() && DateTime.UtcNow < deadline) await Task.Delay(50);
        return !PendingIo() && !_reallyClosing && !IsDisposed;
    }

    private async void ShowComfortSettings(MonitorCard card)
    {
        if (_settingsWriteRunning || !MayCompare(card))
        { Warn("comfort.later", "Finish temporary dimming, discovery or pending saves before opening comfort settings."); return; }
        string key = card.Monitor.StableKey, name = card.Monitor.ShownName;
        int kelvin = card.Monitor.Kelvin;
        _comfortSessionActive = true;
        _comfortHardwareChanged = false;
        _refreshButton.Enabled = false;
        try
        {
            // Close adjustment admission before draining; never discard queued user changes.
            _list.Enabled = false;
            if (!await DrainForComfort()) return;
            var session = new ComfortSession(_host.CreateComfortHardware(key, kelvin), key);
            using var editor = _host.CreateComfortEditor(name, session,
                _settings.ComfortProfiles?.FirstOrDefault(p => p?.Key == key),
                profile => RememberComfort(profile), profile => SaveAppliedComfort(profile));
            _comfortEditor = editor;
            editor.ShowDialog(DialogOwner);
            _comfortHardwareChanged |= session.Previous != null; // Includes partially applied requests.
        }
        finally
        {
            _comfortEditor = null;
            _comfortSessionActive = false;
            _list.Enabled = true;
            if (!_reallyClosing && !IsDisposed)
            {
                if (_comfortHardwareChanged) _scheduledPeriod = CurrentSchedulePeriod();
                await RebuildAsync("Comfort settings closed.");
            }
        }
    }

    private async Task<bool> RememberComfort(ComfortProfile profile)
    {
        if (!profile.IsValid || _settings.ScreenBlankActiveFor(profile.Key) || _settings.NightDimActiveFor(profile.Key)) return false;
        return await WriteComfort(profile);
    }

    /// <summary>Writes a light that was read, or confirmed, before this call. What the display does now does not matter.</summary>
    private async Task<bool> WriteComfort(ComfortProfile profile)
    {
        if (!profile.IsValid) return false;
        var previous = _settings.ComfortProfiles ?? [];
        var wanted = previous.Where(p => p?.Key != profile.Key).ToList();
        var existing = previous.FirstOrDefault(p => p?.Key == profile.Key);
        wanted.Add(profile with { AdditionalFields = existing?.AdditionalFields });
        return await SaveSettingsAsync(draft: new SettingsDraft(
            () => _settings.ComfortProfiles = wanted, () => _settings.ComfortProfiles = previous,
            "Remembering comfortable settings…", "Previous comfort settings retained.", () => { })) == SettingsSaveResult.Saved;
    }

    private async Task<bool> SaveAppliedComfort(ComfortProfile profile)
    {
        _comfortHardwareChanged = true;
        var entry = _settings.Find(profile.Key);
        if (entry == null) return false;
        int oldKelvin = entry.Kelvin;
        var oldBrightness = entry.CustomBrightnessPercent;
        var oldContrast = entry.CustomContrastPercent;
        var oldCustomKelvin = entry.CustomKelvin;
        return await SaveSettingsAsync(draft: new SettingsDraft(
            () => { entry.Kelvin = profile.Kelvin; entry.CustomKelvin = profile.Kelvin;
                entry.CustomBrightnessPercent = profile.Brightness; entry.CustomContrastPercent = profile.Contrast; },
            () => { entry.Kelvin = oldKelvin; entry.CustomKelvin = oldCustomKelvin;
                entry.CustomBrightnessPercent = oldBrightness; entry.CustomContrastPercent = oldContrast; },
            "Saving verified display settings…", "Applied settings could not be saved.", () => { })) == SettingsSaveResult.Saved;
    }
}
