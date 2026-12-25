using LumenDeck.Material;

namespace LumenDeck;

/// <summary>
/// The desk window's sheets. They edit drafts in the window and use the same captures, outlook and saves
/// as the classic dialogs, so there is one set of rules and one way into the settings file.
/// </summary>
internal partial class MainForm : IMaterialEditors
{
    private bool Leaving => _reallyClosing || IsDisposed || Disposing;
    private MonitorCard DeskCard(string key, int generation) => Leaving || generation != _generation || !CanAdjustDisplays
        ? null : _cards.SingleOrDefault(c => !c.IsDisposed && c.Monitor.StableKey == key);
    private static MaterialSave Outcome(SettingsSaveResult result) => result switch
    {
        SettingsSaveResult.Saved => MaterialSave.Saved, SettingsSaveResult.Busy => MaterialSave.Busy, SettingsSaveResult.SourceChanged => MaterialSave.Changed,
        SettingsSaveResult.Unavailable => MaterialSave.Unavailable, _ => MaterialSave.Failed,
    };

    private int _sheetSaves;
    /// <summary>A draft pressed during a routine write is saved right after it.</summary>
    private async Task<MaterialSave> AfterRunningSave(Func<Task<SettingsSaveResult>> save) => Outcome(await InTurn(save));
    private Task<SettingsSaveResult> InTurn(Func<Task<SettingsSaveResult>> save)
    {
        var done = new TaskCompletionSource<SettingsSaveResult>();
        async void Run()
        {
            try { done.TrySetResult(await save()); }
            catch (Exception) { done.TrySetResult(SettingsSaveResult.Failed); }
        }
        // Each has a name of its own: no caller may be left waiting because a later one took its place.
        if (!AfterSave("sheet " + ++_sheetSaves, Run)) Run();
        return done.Task;
    }

    // ------------------------------------------------------------- levels

    MaterialLevels IMaterialEditors.OpenLevels()
    {
        static MaterialLevel As(Presets.Level l) => new(l.Name, l.Nits, l.Kelvin);
        var here = CapturePresetSource();
        return new([.. _settings.PresetLevels.Select(As)], [.. Presets.Levels.Select(As)], NameOnDesk(here.DisplayName), here.Nits, here.Kelvin, here.Available,
            Presets.MinTargetNits, Presets.MaxTargetNits, GammaControl.MinKelvin, GammaControl.MaxKelvin);
    }
    Task<MaterialSave> IMaterialEditors.SaveLevels(IReadOnlyList<MaterialLevel> levels)
    {
        if (levels.Count != Presets.Levels.Count() || levels.Any(l => Presets.ByName(l.Mode) == null || !Presets.IsValidTarget(l.Nits, l.Kelvin))) return Task.FromResult(MaterialSave.Invalid);
        return AfterRunningSave(() => SavePresetLevelsAsync([.. levels.Select(l => Presets.ByName(l.Mode) with { Nits = l.Nits, Kelvin = l.Kelvin })]));
    }

    // ------------------------------------------------------------- schedule

    IReadOnlyList<MaterialTime> IMaterialEditors.OpenSchedule() => [.. PresetSchedule.Names.Select(name =>
    {
        var (used, start) = _settings.ScheduleRow(name);
        return new MaterialTime(name, used, (int)start.TotalMinutes);
    })];
    private static PresetSchedule.Slot[] Slots(IEnumerable<MaterialTime> times) => [.. times.Where(t => t.Used).Select(t => new PresetSchedule.Slot(t.Mode, TimeSpan.FromMinutes(t.Minute)))];
    MaterialOutlook IMaterialEditors.Outlook(IReadOnlyList<MaterialTime> times)
    {
        if (Outlook(Slots(times)) is not { } o) return null;
        return new(o.Period.Preset, (int)o.Period.Start.TimeOfDay.TotalMinutes, o.Period.NextPreset, (int)o.Period.Next.TimeOfDay.TotalMinutes, o.RequestsNow, o.Deferred);
    }
    Task<MaterialSave> IMaterialEditors.SaveSchedule(bool on, IReadOnlyList<MaterialTime> times)
    {
        if (times.Count != PresetSchedule.Names.Count() || times.Any(t => t.Minute is < 0 or > 1439) || on && PresetSchedule.Problem(Slots(times)) != null) return Task.FromResult(MaterialSave.Invalid);
        return AfterRunningSave(() => SaveScheduleAsync(new ScheduleDraft(on, [.. times.Select(t => new ScheduleRowDraft(t.Mode, t.Used, TimeSpan.FromMinutes(t.Minute)))])));
    }

    // ------------------------------------------------------------- estimate

    private bool _estimateSaving;
    async Task<MaterialEstimate> IMaterialEditors.OpenEstimate(string key, int generation)
    {
        if (DeskCard(key, generation) is not { } card) return null;
        var m = card.Monitor;
        var context = new ProfileEditorContext(m.FriendlyName, m.IsInternalPanel, null, m.DisplayName, _settings.PresetLevels);
        PanelProfileStore store;
        try { store = await Task.Run(() => _host.OpenProfile(context)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException) { return null; }
        if (Leaving) return null;
        var now = store.CurrentProfile; var then = store.RemovalProfile;
        return new(NameOnDesk(store.ModelName), store.CurrentSource, now.PeakNits, now.FloorNits, now.Measured, store.CurrentSource == "generic" ? "" : now.Note ?? "", store.HasExactEntry, then.PeakNits, then.FloorNits) { Session = store };
    }
    async Task<MaterialSave> IMaterialEditors.SaveEstimate(MaterialEstimate opened, int peak, int floor, bool measured, string note, bool remove)
    {
        if (opened?.Session is not PanelProfileStore store || _estimateSaving || Leaving) return MaterialSave.Failed;
        var draft = new PanelDatabase.Profile(peak, floor, measured, note);
        if (!remove && !PanelDatabase.IsValid(draft)) return MaterialSave.Invalid;
        _estimateSaving = true;
        ProfileSaveResult result;
        try { result = await Task.Run(() => store.Save(draft, remove)); }
        catch (Exception) { result = ProfileSaveResult.Failed; }
        finally { _estimateSaving = false; }
        if (result != ProfileSaveResult.Saved || Leaving)
            return result switch { ProfileSaveResult.Saved => MaterialSave.Saved, ProfileSaveResult.Busy => MaterialSave.Busy, ProfileSaveResult.SourceChanged => MaterialSave.Changed, ProfileSaveResult.InvalidValues => MaterialSave.Invalid, _ => MaterialSave.Failed };
        // The confirmed snapshot, not a second look at the disk: that could pick up somebody else's edit.
        PanelDatabase.InstallProfiles(store.CommittedProfiles);
        foreach (var current in _cards.Where(c => !c.IsDisposed)) current.SyncFromMonitor();
        SetStatus("Brightness estimate profile updated. Current screen settings were not adjusted; future presets use the updated model.");
        return MaterialSave.Saved;
    }

    // ------------------------------------------------------------- comfort

    private ComfortSession _comfort;
    private string _comfortKey, _comfortDone = "";
    private bool _comfortBusy, _scanWanted;

    async Task<MaterialComfort> IMaterialEditors.OpenComfort(string key, int generation)
    {
        MaterialComfort No(string problem) => new(problem, "", null, null, null, [], false);
        // The screens cannot be taken for a comparison while something asked for earlier is still waiting for them.
        if (_afterSave.Count > 0 || DeskCard(key, generation) is not { } card || !MayCompare(card)) return No("comfort.later");
        int kelvin = card.Monitor.Kelvin;
        _comfortSessionActive = _comfortBusy = true; _comfortHardwareChanged = _scanWanted = false; _comfortKey = key; _comfort = null;
        _refreshButton.Enabled = false; _list.Enabled = false;
        // Nothing new is admitted now. What was already asked for still goes out first.
        if (!await DrainForComfort()) { _comfortBusy = false; EndComfort(); return No(Leaving ? "" : "comfort.later"); }
        try { _comfort = new ComfortSession(_host.CreateComfortHardware(key, kelvin), key); }
        catch (Exception ex) when (IsComfortFailure(ex)) { _comfortBusy = false; EndComfort(); return No("comfort.failed"); }
        _comfortBusy = false;
        return await StepComfort(MaterialComfortStep.Read, "");
    }
    Task<MaterialComfort> IMaterialEditors.Comfort(MaterialComfortStep step, string picture) => StepComfort(step, picture);
    void IMaterialEditors.CloseComfort() => EndComfort();

    private async Task<MaterialComfort> StepComfort(MaterialComfortStep step, string picture)
    {
        if (_comfort is not { } session || _comfortBusy) return ComfortView(_comfort, "comfort.later");
        _comfortBusy = true; _comfortDone = ""; string problem = "";
        try
        {
            var saved = _settings.ComfortProfiles?.FirstOrDefault(p => p?.Key == _comfortKey);
            if (step is MaterialComfortStep.Read or MaterialComfortStep.Remember)
            {
                var reading = await Task.Run(session.Refresh);
                if (!reading.CanRemember) problem = "comfort.cannot";
                else if (step == MaterialComfortStep.Remember)
                {
                    if (await SaveSoonest(() => RememberComfort(reading.Profile with { RememberedAt = _host.Now() }))) _comfortDone = "comfort.kept"; else problem = "comfort.unsaved";
                }
            }
            else
            {
                var reading = await Task.Run(() => step switch
                {
                    MaterialComfortStep.Restore => session.Restore(saved), MaterialComfortStep.Previous => session.Restore(session.Previous), _ => session.ApplyMode(picture),
                });
                if (await SaveSoonest(() => SaveAppliedComfort(reading.Profile))) _comfortDone = "comfort.applied"; else problem = "comfort.applied.unsaved";
            }
        }
        catch (Exception ex) when (IsComfortFailure(ex)) { problem = ComfortProblem(ex.Message); }
        finally { _comfortBusy = false; _comfortHardwareChanged |= session.Previous != null; }
        return ComfortView(session, problem);
    }
    private async Task<bool> SaveSoonest(Func<Task<bool>> save) =>
        await AfterRunningSave(async () => await save() ? SettingsSaveResult.Saved : SettingsSaveResult.Failed) == MaterialSave.Saved;
    private static bool IsComfortFailure(Exception ex) => ex is InvalidOperationException or ArgumentException or TimeoutException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception;
    private static string ComfortProblem(string said) =>
        said.Contains("did not verify") ? "comfort.unverified" : said.Contains("not currently available") || said.Contains("did not offer") ? "comfort.gone" : said.Contains("could not be verified") ? "comfort.cannot" : "comfort.failed";
    private MaterialComfort ComfortView(ComfortSession session, string problem)
    {
        static MaterialComfortLight As(ComfortProfile p) => p == null ? null : new(p.Brightness, p.Contrast, p.Kelvin, p.HardwareMode ?? "");
        var saved = _settings.ComfortProfiles?.FirstOrDefault(p => p?.Key == _comfortKey);
        return new(problem, problem.Length > 0 ? "" : _comfortDone, As(session?.Current?.Profile), saved?.IsValid == true ? As(saved) : null, As(session?.Previous),
            session?.Current?.Modes ?? [], session?.Current?.CanRemember == true);
    }

    /// <summary>Give the screens back. They are only read again when something may have changed meanwhile.</summary>
    private void EndComfort()
    {
        if (!_comfortSessionActive || _comfortEditor != null || _comfortBusy) return;
        _comfort = null; _comfortSessionActive = false; _list.Enabled = true;
        if (Leaving) return;
        if (_comfortHardwareChanged) _scheduledPeriod = CurrentSchedulePeriod();
        if (_comfortHardwareChanged || _scanWanted) _ = RebuildAsync("Comfort settings closed.");
        else { _refreshButton.Enabled = true; UpdateNightSaver(); }
    }

    // ------------------------------------------------------------- the monitor's own controls

    async Task<IReadOnlyList<MaterialOffer>> IMaterialEditors.LoadOffers(string key, int generation)
    {
        if (DeskCard(key, generation) is not { } card) return null;
        var monitor = card.Monitor;
        if (!monitor.FeaturesLoaded)
        {
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); card.FeaturesLoading && clock.Elapsed.TotalSeconds < 30;) await Task.Delay(50);
            if (!monitor.FeaturesLoaded)
            {
                card.BeginFeatureLoad();
                await Task.Run(() => _host.LoadFeatures(monitor));
                if (Leaving || generation != _generation || card.IsDisposed) return null;
                card.PopulateFeatures(expand: false);
            }
        }
        if (DeskCard(key, generation) != card) return null;
        return [.. monitor.Features.Select(f => new MaterialOffer(f.Code, f.Name,
            f.Definition.Kind switch { VcpCatalog.Kind.Continuous => MaterialOfferKind.Range, VcpCatalog.Kind.Select => MaterialOfferKind.Choice, _ => MaterialOfferKind.Press },
            f.Definition.Risky, f.Current, Math.Max(1, f.Max), [.. f.AllowedValues.Select(v => (v, f.CurrentIsUnadvertised && v == f.Current ? "" : VcpCatalog.ValueName(f.Definition, v)))]))];
    }
    void IMaterialEditors.SetOffer(string key, int generation, int code, int value)
    {
        if (DeskCard(key, generation)?.Monitor is not { } m || _comfortSessionActive || m.Features.FirstOrDefault(f => f.Code == code) is not { } feature) return;
        bool press = feature.Definition.Kind == VcpCatalog.Kind.Action;
        if (press ? value != 1 : feature.Definition.Kind == VcpCatalog.Kind.Select ? !feature.AllowedValues.Contains(value) : value < 0 || value > feature.Max) return;
        if (!press) feature.Current = value;
        _worker.SetVcp(m, feature.Code, value);
        SetStatus($"{m.DisplayName}: {feature.Name} requested.");
    }

    // ------------------------------------------------------------- shortcut, about

    string IMaterialEditors.ShortcutText(int virtualKey, bool control, bool alt, bool shift) =>
        ScreenBlankHotkey.TryFromKeyData((Keys)virtualKey | (control ? Keys.Control : 0) | (alt ? Keys.Alt : 0) | (shift ? Keys.Shift : 0), out var hotkey) ? hotkey.Text : null;
    async Task<MaterialSave> IMaterialEditors.SaveShortcut(string key, int generation, string text)
    {
        if (DeskCard(key, generation) is not { } card) return MaterialSave.Failed;
        if (text.Length > 0 && !ScreenBlankHotkey.TryParse(text, out _)) return MaterialSave.Invalid;
        if (ShortcutTaken(key, text)) return MaterialSave.Taken;
        string name = card.Monitor.DisplayName;
        var result = await AfterRunningSave(() => SaveSettingsAsync(shortcut: new ShortcutChange(key, name, _settings.ScreenBlankHotkeyFor(key), text)));
        // Written down, but another program holds the key: the host has said so, and the sheet must not claim it works.
        return result == MaterialSave.Saved && text.Length > 0 && !_screenBlankHotkeys.Values.Any(c => c.Monitor.StableKey == key) ? MaterialSave.Unavailable : result;
    }
    string IMaterialEditors.Version => AboutForm.VersionText;
    string IMaterialEditors.Build => AboutForm.BuildText;
    string IMaterialEditors.Report() => SupportReport.Text(SupportReport.Create(_monitors.ToList(), _scanState, Cli.VersionText, Environment.OSVersion.Version));
}
