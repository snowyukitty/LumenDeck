using LumenDeck.Material;

namespace LumenDeck;

/// <summary>What the desk picture may ask for beyond the classic controls. Same cards, same worker, same settings path.</summary>
internal partial class MainForm
{
    /// <summary>What one screen was asked for, and by which request. Null brightness: this computer cannot set it, or nobody knows it.</summary>
    private sealed record ScreenLight(string Key, int? Raw, int Kelvin, int BrightnessAsk, int WarmthAsk);
    /// <summary>
    /// Where the cord was left, and what it asked of each screen. It hangs there for as long as the screens are
    /// still asked for that. After a hand, a rescan or Shoo it hangs where the desk's light says it should.
    /// </summary>
    private sealed record CordLeft(double Late, IReadOnlyList<ScreenLight> Asked);
    private CordLeft _deskMoment;

    private ScreenLight LightOf(MonitorCard c) => new(c.Monitor.StableKey,
        c.Monitor.SupportsBrightness ? _worker.Observe(c.Monitor, DdcWorker.Feature.Brightness).Requested : null, c.Monitor.Kelvin, c.BrightnessAsk, c.WarmthAsk);
    private ScreenLight[] LightOf(IEnumerable<MonitorCard> cards) => [.. cards.Where(c => !c.IsDisposed).Select(LightOf)];

    /// <summary>Nothing newer was asked of a control since that request. Zero: a new scan, and nothing asked since.</summary>
    private static bool Since(int now, int asked) => now == asked || now == 0;

    /// <summary>
    /// The screen is still at the brightness of that request. A laptop panel rounds to its own steps, so what it reports
    /// for this request may differ a little. That allowance is for a report only: a newer request has to be the same value.
    /// </summary>
    private bool BrightnessHolds(MonitorCard c, ScreenLight asked)
    {
        int slack = c.Monitor.IsInternalPanel && Since(c.BrightnessAsk, asked.BrightnessAsk) ? (c.Monitor.BrightnessMax - c.Monitor.BrightnessMin) / 20 : 0;
        return LightOf(c).Raw is int x && asked.Raw is int y ? Math.Abs(x - y) <= slack : LightOf(c).Raw == asked.Raw;
    }

    /// <summary>
    /// One pull of the cord, and the light Night saver has to give back after it. Data only: nothing in here is
    /// requested before the dimming. <see cref="Back"/> stays as it was only for controls the pull itself moved, and
    /// only until somebody else asks them for something; for all others it is the present light.
    /// </summary>
    private sealed class CordPull
    {
        internal readonly Dictionary<string, ScreenLight> Back = [];
        /// <summary>The latest request seen per screen, and the pull's own latest one, null where it made none.</summary>
        internal readonly Dictionary<string, (int Brightness, int Warmth)> Seen = [];
        internal readonly Dictionary<string, (int? Brightness, int? Warmth)> Own = [];
        internal CordLeft Cord; internal string Mode; internal bool Overtaken;
    }
    private CordPull _pull;

    private CordPull TakeCord()
    {
        var pull = new CordPull { Cord = _deskMoment is { } left && StillHolds(left) ? left : null, Mode = _modeButtons.FirstOrDefault(b => b.Value.Primary).Key };
        CatchUp(pull);
        return pull;
    }
    private void CatchUp(CordPull pull)
    {
        foreach (var c in _cards.Where(c => !c.IsDisposed))
        {
            string key = c.Monitor.StableKey; var now = LightOf(c) with { Raw = _worker.Trusted(c.Monitor) };
            var own = pull.Own.GetValueOrDefault(key);
            bool light = own.Brightness is int b && Since(c.BrightnessAsk, b), warmth = own.Warmth is int w && Since(c.WarmthAsk, w);
            if (pull.Seen.TryGetValue(key, out var seen)) pull.Overtaken |= !Since(c.BrightnessAsk, seen.Brightness) || !Since(c.WarmthAsk, seen.Warmth);
            var back = pull.Back.GetValueOrDefault(key, now);
            pull.Back[key] = now with { Raw = light ? back.Raw : now.Raw, Kelvin = warmth ? back.Kelvin : now.Kelvin };
            pull.Own[key] = (light ? own.Brightness : null, warmth ? own.Warmth : null);
            pull.Seen[key] = (c.BrightnessAsk, c.WarmthAsk);
        }
    }
    private void PullTo(double late)
    {
        if (_pull is not { } pull) { ApplyMoment(late); return; }
        CatchUp(pull);
        ApplyMoment(late);
        foreach (var c in _cards.Where(c => !c.IsDisposed))
        {
            string key = c.Monitor.StableKey; var seen = pull.Seen[key]; var own = pull.Own[key];
            pull.Own[key] = (c.BrightnessAsk == seen.Brightness ? own.Brightness : c.BrightnessAsk, c.WarmthAsk == seen.Warmth ? own.Warmth : c.WarmthAsk);
            pull.Seen[key] = (c.BrightnessAsk, c.WarmthAsk);
        }
    }

    /// <summary>
    /// Every screen Night saver did not take on, and that nobody else asked for anything since, gets the light from
    /// before the pull. False when the earlier light of one of them is not known.
    /// </summary>
    private bool ReturnFromPull(CordPull pull)
    {
        bool all = true;
        foreach (var c in _cards.Where(c => !c.IsDisposed && c.Monitor.SupportsBrightness && !_nightSaver.Owes(c.Monitor.StableKey)))
        {
            if (!pull.Own.TryGetValue(c.Monitor.StableKey, out var own) || own.Brightness == null) continue;
            if (pull.Back[c.Monitor.StableKey].Raw is int raw) c.ApplyBrightness(raw, wish: false); else all = false;
        }
        return all;
    }

    private System.Windows.Forms.Timer _panelReadback;
    private long _panelAsked;

    private void ApplyMoment(double late)
    {
        if (!CanAdjustDisplays) return;
        TakeBack(what => what == NightStart);
        if (DeskLight.NameAt(late) is { } name) { ApplyLevel(name); return; }
        var at = DeskLight.At(_settings.PresetLevels, late);
        var targets = _cards.Where(c => CanApplyDeskPreset(c, scheduled: false)).ToArray();
        foreach (var c in targets)
        {
            int raw = Presets.BrightnessFor(c.Monitor, at.Nits);
            // A drag passes through many moments; only a changed request is worth sending. One that failed is no
            // longer in force, so it is asked for again. While that is under way it is pending, never sent twice.
            if (c.Monitor.SupportsBrightness && _worker.Observe(c.Monitor, DdcWorker.Feature.Brightness) is var seen &&
                (seen.Requested != raw || seen.Kind == DdcWorker.ObservationKind.Failed)) c.ApplyBrightness(raw);
            if (c.Monitor.Kelvin != at.Kelvin) c.ApplyWarmth(at.Kelvin);
        }
        SaveSoon();
        SetMode(null);
        _deskMoment = new(late, LightOf(targets));
        SetStatus($"Between presets: estimated {at.Nits}-nit target and {at.Kelvin}K tint requested.  Press {Presets.CustomName} to go back.");
    }

    private IEnumerable<MonitorCard> LitCards() => _cards.Where(c => !c.IsDisposed && c.Monitor.SupportsBrightness &&
        !_blanker.IsBlanked(c.Monitor.StableKey) && !_settings.ScreenBlankActiveFor(c.Monitor.StableKey));

    /// <summary>What the picture may show for this screen: what it said, once it failed to do what was asked.</summary>
    private int ShownRaw(Monitor m)
    {
        var seen = _worker.Observe(m, DdcWorker.Feature.Brightness);
        return seen.Kind == DdcWorker.ObservationKind.Failed ? seen.LastObserved ?? seen.Requested : seen.Requested;
    }

    /// <summary>The brightness this display itself reported and has not been asked to leave since, or null.</summary>
    private int? HeardRaw(Monitor m) => _worker.Observe(m, DdcWorker.Feature.Brightness) is
        { Kind: DdcWorker.ObservationKind.Observed or DdcWorker.ObservationKind.Confirmed, LastObserved: int heard } ? heard : null;

    /// <summary>Asked for something, and still expected to say how that went.</summary>
    private bool Answering(MonitorCard c) => _worker.Observe(c.Monitor, DdcWorker.Feature.Brightness).Kind is var kind &&
        (kind == DdcWorker.ObservationKind.Pending || kind == DdcWorker.ObservationKind.Unconfirmed && c.Monitor.IsInternalPanel && _panelReadback is { Enabled: true });
    private MonitorCard[] ComparedCards() => [.. LitCards().Where(c => !_settings.BrightIsFineFor(c.Monitor.StableKey))];

    /// <summary>
    /// The comparison itself, from reported values only. A generic estimate may ask whether a screen is too
    /// bright, but only when every screen in the comparison has answered: a guess on top of a gap is nothing.
    /// </summary>
    private DeskLight.Glare Compare(MonitorCard[] lit)
    {
        var glare = DeskLight.Brightest([.. lit.Where(c => HeardRaw(c.Monitor) != null)
            .Select(c => new DeskLight.Screen(c.Monitor.StableKey, Presets.NitsFor(c.Monitor, HeardRaw(c.Monitor).Value), !PanelDatabase.HasUserProfile(c.Monitor)))]);
        return glare is { Guess: true } && lit.Any(c => HeardRaw(c.Monitor) == null) ? null : glare;
    }

    private (int Generation, DeskLight.Glare Glare, int? Raw) _verdict;
    /// <summary>
    /// Which screen outshines the rest. Only values the displays reported count, for the one that is
    /// named and for the ones it is compared with: a request, a silence or a refusal is no evidence.
    /// This is for the picture. Acting on it needs <see cref="Compare"/> at that moment.
    /// </summary>
    private DeskLight.Glare CurrentGlare()
    {
        if (!CanAdjustDisplays || _nightSaver.Count > 0) { _verdict = default; return null; }
        var lit = ComparedCards();
        // While a neighbour is on its way to a new value the earlier verdict stands, so it does not blink with
        // every step of a hand elsewhere. It rests on reported values too, and ends when the named screen is asked
        // for or reports anything else.
        if (_verdict.Glare is { } named && _verdict.Generation == _generation && lit.Any(c => c.Monitor.StableKey == named.Key && HeardRaw(c.Monitor) is int raw && raw == _verdict.Raw) &&
            lit.Any(Answering) && !(named.Guess && lit.Any(c => HeardRaw(c.Monitor) == null && !Answering(c)))) return named;
        var glare = Compare(lit);
        _verdict = (_generation, glare, glare == null ? null : HeardRaw(lit.First(c => c.Monitor.StableKey == glare.Key).Monitor));
        return glare;
    }

    private double CurrentMoment()
    {
        if (_deskMoment is { } left && (_scanState == DisplayScanState.Reading || StillHolds(left))) return left.Late;
        var lit = LitCards().ToArray();
        return DeskLight.Nearest(_settings.PresetLevels,
            lit.Length == 0 ? double.NaN : DeskLight.Median(lit.Select(c => (double)Presets.NitsFor(c.Monitor, ShownRaw(c.Monitor)))),
            DeskLight.Median(_cards.Where(c => !c.IsDisposed).Select(c => (double)c.Monitor.Kelvin).DefaultIfEmpty(GammaControl.NeutralKelvin)));
    }

    /// <summary>A dark screen, or the one Night saver keeps, has not left the moment: it comes back to it.</summary>
    private bool StillHolds(CordLeft left) => _cards.Where(c => !c.IsDisposed && !_blanker.IsBlanked(c.Monitor.StableKey) &&
        !_settings.ScreenBlankActiveFor(c.Monitor.StableKey) && !KeepNightWorkDisplay(c.Monitor.StableKey)).All(c => left.Asked.Any(asked => asked.Key == c.Monitor.StableKey && asked.Kelvin == c.Monitor.Kelvin && BrightnessHolds(c, asked)));

    /// <summary>What Shoo took from a screen and what it asked for instead. Brightness and warmth can each be put back for as long as nobody asked that control for anything else.</summary>
    private sealed record Shooed(ScreenLight Before, ScreenLight Asked);
    private Shooed _shooed;
    /// <summary>
    /// A screen may settle beside the value it was asked for. Its light did change, so it can still be put back; only
    /// one that reports its earlier light, or was never heard again, has nothing to undo.
    /// </summary>
    private int? ShooedBrightness(MonitorCard c) => _shooed is { Before.Raw: int before } way && way.Asked.Key == c.Monitor.StableKey && way.Asked.Raw != before &&
        Since(c.BrightnessAsk, way.Asked.BrightnessAsk) && ShownRaw(c.Monitor) != before &&
        !KeepNightWorkDisplay(c.Monitor.StableKey) && !_settings.ScreenBlankActiveFor(c.Monitor.StableKey) ? before : null;
    private int? ShooedWarmth(MonitorCard c) => _shooed is { } way && way.Asked.Key == c.Monitor.StableKey && way.Asked.Kelvin != way.Before.Kelvin &&
        c.Monitor.Kelvin == way.Asked.Kelvin && Since(c.WarmthAsk, way.Asked.WarmthAsk) ? way.Before.Kelvin : null;

    /// <summary>A scan starts the count of requests again, so what was already overtaken has to be settled before it.</summary>
    private void SettleShoo()
    {
        if (_shooed is not { } way || _cards.FirstOrDefault(c => !c.IsDisposed && c.Monitor.StableKey == way.Asked.Key) is not { } c) return;
        _shooed = way with { Before = way.Before with
        {
            Raw = Since(c.BrightnessAsk, way.Asked.BrightnessAsk) ? way.Before.Raw : null,
            Kelvin = Since(c.WarmthAsk, way.Asked.WarmthAsk) ? way.Before.Kelvin : way.Asked.Kelvin,
        } };
    }

    /// <summary>
    /// Level with the others, and no cooler than the coolest of them. Like a
    /// preset this leaves Custom alone, so the owner's own levels can come back.
    /// </summary>
    private void Shoo(MonitorCard card)
    {
        if (!CanAdjustDisplays || _nightSaver.Count > 0) return;
        var compared = ComparedCards();
        // The sentence on the picture may rest on an earlier answer. Changing a screen may not.
        if (compared.Any(Answering))
        {
            Warn("warn.shoo", "A display is still answering an earlier request, so nothing was changed. Try again in a moment.");
            return;
        }
        if (Compare(compared) is not { } glare || glare.Key != card.Monitor.StableKey)
        {
            _verdict = default;
            SetStatus($"{card.Monitor.DisplayName} no longer stands out. Nothing was changed.");
            return;
        }
        var before = LightOf(card) with { Raw = _worker.Trusted(card.Monitor) };
        card.ApplyBrightness(Presets.BrightnessFor(card.Monitor, glare.Level));
        int coolest = _cards.Where(c => c != card && !c.IsDisposed).Max(c => c.Monitor.Kelvin);
        if (card.Monitor.Kelvin > coolest) card.ApplyWarmth(coolest);
        OnCardChanged(card, manual: false);
        _shooed = new(before, LightOf(card));
        SetStatus($"{card.Monitor.DisplayName}: asked to match the other screens at an estimated {glare.Level} nits" +
            $"{(glare.Guess ? ", which is a guess from generic profiles" : "")}. Press {Presets.CustomName} to go back.");
    }

    private void UndoShoo(MonitorCard card)
    {
        // Each of these is a new request, which ends its own right to be undone. The other one keeps its right.
        int? raw = ShooedBrightness(card), kelvin = ShooedWarmth(card);
        if (raw == null && kelvin == null) return;
        if (raw is int light) card.ApplyBrightness(light);
        if (kelvin is int tint) card.ApplyWarmth(tint);
        OnCardChanged(card, manual: false);
        SetStatus($"{card.Monitor.DisplayName}: its earlier light was requested again.");
    }

    private ComfortProfile RememberedFor(string key) => _settings.ComfortProfiles?.FirstOrDefault(p => p?.Key == key && p.IsValid);

    private void RememberLight(MonitorCard card)
    {
        var m = card.Monitor;
        // A reference with a hardware picture mode is only trustworthy when the comfort editor has read that mode back.
        if (RememberedFor(m.StableKey)?.HardwareMode != null) { ShowComfortSettings(card); return; }
        bool Known(DdcWorker.Feature f) => _worker.Observe(m, f).Kind is DdcWorker.ObservationKind.Observed or DdcWorker.ObservationKind.Confirmed;
        if (_nightSaver.Count > 0 || _blanker.IsBlanked(m.StableKey) || _settings.ScreenBlankActiveFor(m.StableKey) ||
            m.SupportsBrightness && !Known(DdcWorker.Feature.Brightness) || m.SupportsContrast && !Known(DdcWorker.Feature.Contrast))
        { Warn("warn.remember", $"{m.DisplayName}: wait for the display to confirm its levels, then remember them.", m.DisplayName); return; }
        // The light of this moment. Only writing it down may have to wait; what the screens do meanwhile is not part of it.
        var light = new ComfortProfile
        {
            Key = m.StableKey, DisplayName = m.DisplayName, Kelvin = m.Kelvin, RememberedAt = _host.Now(),
            Brightness = m.SupportsBrightness ? Presets.RawToPercent(m, m.Brightness) : null,
            Contrast = m.SupportsContrast ? Presets.ToPercent(m.Contrast, m.ContrastMin, m.ContrastMax) : null,
        };
        Persist("remember " + m.StableKey, () => _ = RememberAndReport(light));
    }
    private async Task RememberAndReport(ComfortProfile profile)
    {
        if (await WriteComfort(profile) && !IsDisposed) SetStatus($"{profile.DisplayName}: this light is remembered. The display was not changed.");
    }

    private void BackToRemembered(MonitorCard card)
    {
        var m = card.Monitor;
        if (RememberedFor(m.StableKey) is not { } kept) return;
        // A hardware picture mode has to be verified step by step, which is what the comparison sheet does.
        if (kept.HardwareMode != null) return;
        if (kept.Brightness is double b) card.RequestManualAdjustment(AdjustmentControl.Brightness, Presets.PercentToRaw(m, b));
        if (kept.Contrast is double c) card.RequestManualAdjustment(AdjustmentControl.Contrast, Presets.FromPercent(c, m.ContrastMin, m.ContrastMax));
        card.RequestManualAdjustment(AdjustmentControl.Warmth, kept.Kelvin);
    }

    private void AskAgain(MonitorCard card)
    {
        if (!card.Monitor.SupportsBrightness) return;
        int wanted = _worker.Observe(card.Monitor, DdcWorker.Feature.Brightness).Requested;
        card.AskingAgain(AdjustmentControl.Brightness);
        // The same request once more. What Shoo asked for can still be taken back, and a dimming by Night saver is
        // still only a dimming: it keeps its record of the light to come back to.
        card.ApplyBrightness(wanted, wish: false);
    }

    /// <summary>
    /// The worker cannot verify a laptop panel while writing it. Ask once, when
    /// the hand has stopped, so the picture may call the value confirmed.
    /// </summary>
    private void ReadBackPanelsSoon()
    {
        if (!_cards.Any(c => !c.IsDisposed && c.Monitor.IsInternalPanel && c.Monitor.SupportsBrightness)) return;
        if (_panelReadback == null)
        {
            _panelReadback = new System.Windows.Forms.Timer { Interval = 400 };
            _panelReadback.Tick += (_, _) => ReadBackPanels();
            Disposed += (_, _) => _panelReadback.Dispose();
        }
        // Restarting a timer for every step of a drag costs more than the step. It looks at the clock instead.
        _panelAsked = Environment.TickCount64;
        if (!_panelReadback.Enabled) _panelReadback.Start();
    }
    private async void ReadBackPanels()
    {
        if (Environment.TickCount64 - _panelAsked < 350 && !_reallyClosing) return;
        _panelReadback.Stop();
        if (_reallyClosing || IsDisposed || !CanAdjustDisplays || _nightSaver.Count > 0) return;
        if (!_worker.Idle) { _panelReadback.Start(); return; }
        var waiting = _cards.Where(c => !c.IsDisposed && c.Monitor.IsInternalPanel && c.Monitor.SupportsBrightness &&
            _worker.Observe(c.Monitor, DdcWorker.Feature.Brightness).Kind == DdcWorker.ObservationKind.Unconfirmed).ToArray();
        if (waiting.Length == 0) return;
        await Task.Run(() => { foreach (var c in waiting) _worker.RefreshValues(c.Monitor); });
        if (IsDisposed) return;
        foreach (var c in waiting) if (!c.IsDisposed && _cards.Contains(c)) c.SyncFromMonitor();
    }

    private void KeepChoice<T>(string what, Func<T> now, Action<T> set, T wanted) => Persist(what, () =>
    {
        T previous = now();
        _ = SaveSettingsAsync(draft: new SettingsDraft(() => set(wanted), () => set(previous), "Saving preference…", " Previous preference remains active.",
            () => { SetStatus("Preference saved. Displays are unchanged."); UpdateScheduleSummary(); _materialWindow?.RefreshState(); }));
    });

    private MaterialDisplay CaptureDisplay(MonitorCard c)
    {
        var m = c.Monitor; var kept = RememberedFor(m.StableKey); var panel = PanelDatabase.For(m);
        var seen = m.SupportsBrightness ? _worker.Observe(m, DdcWorker.Feature.Brightness) : null;
        var behind = seen?.Kind == DdcWorker.ObservationKind.Pending ? _worker.WaitingBehind(m, DdcWorker.Feature.Brightness) : null;
        int Percent(int raw) => (int)Math.Round(Presets.RawToPercent(m, raw));
        return new MaterialDisplay(m.StableKey, NameOnDesk(m.DisplayName), m.PositionLabel,
            new DisplayBounds(m.Rect.Left, m.Rect.Top, m.Rect.Right - m.Rect.Left, m.Rect.Bottom - m.Rect.Top),
            m.IsPrimary, m.SupportsBrightness, m.BrightnessMin, m.BrightnessMax, m.Brightness,
            $"{Presets.RawToPercent(m, m.Brightness):0}%", c.BrightnessStatus,
            m.SupportsBrightness ? Presets.EstimateFor(m, m.Brightness).DisplayText : "",
            m.SupportsContrast, m.ContrastMin, m.ContrastMax, m.Contrast, c.ContrastStatus, m.Kelvin,
            _blanker.IsBlanked(m.StableKey) || _settings.ScreenBlankActiveFor(m.StableKey), c.WarningText,
            _settings.ScreenBlankHotkeyFor(m.StableKey))
        {
            Answer = seen?.Kind switch
            {
                DdcWorker.ObservationKind.Pending => behind != null ? MaterialAnswer.Queued : MaterialAnswer.Asked,
                DdcWorker.ObservationKind.Confirmed => MaterialAnswer.Confirmed,
                DdcWorker.ObservationKind.Unconfirmed => MaterialAnswer.Unconfirmed,
                DdcWorker.ObservationKind.Failed => MaterialAnswer.Unanswered,
                _ => MaterialAnswer.Heard,
            },
            BehindName = NameOnDesk(behind?.DisplayName ?? ""),
            AskedPercent = seen == null ? 0 : Percent(seen.Requested),
            HeardPercent = seen?.LastObserved is int heard ? Percent(heard) : null,
            Disagrees = seen is { Kind: DdcWorker.ObservationKind.Failed, LastObserved: int said } && said != seen.Requested && m.Brightness == said,
            FloorNits = panel.FloorNits, PeakNits = panel.PeakNits, Guess = !PanelDatabase.HasUserProfile(m),
            BrightIsFine = _settings.BrightIsFineFor(m.StableKey), Unsure = c.WarningCodes,
            Remembered = kept != null, RememberedPercent = kept?.Brightness is double b ? (int)Math.Round(b) : null,
            RememberedKelvin = kept?.Kelvin ?? GammaControl.NeutralKelvin, RememberedInEditorOnly = kept?.HardwareMode != null,
            BeforeShooPercent = ShooedBrightness(c) is int was ? Percent(was) : null, BeforeShooKelvin = ShooedWarmth(c),
        };
    }

    private bool AwayFromOwnLevels() => _nightSaver.Count == 0 && _cards.Any(c => !c.IsDisposed &&
        _settings.Find(c.Monitor.StableKey) is { HasCustom: true } own && !_settings.ScreenBlankActiveFor(own.Key) &&
        (own.CustomBrightnessPercent is double b && c.Monitor.SupportsBrightness && Math.Abs(Presets.RawToPercent(c.Monitor, c.Monitor.Brightness) - b) >= 1 ||
         own.CustomKelvin is int k && k != c.Monitor.Kelvin));

    private MaterialSnapshot WithDesk(MaterialSnapshot snapshot)
    {
        double late = CurrentMoment();
        var at = DeskLight.At(_settings.PresetLevels, late);
        var glare = CurrentGlare();
        var slots = _settings.Schedule.Enabled ? _settings.ScheduleSlots() : [];
        var period = _settings.Schedule.Enabled ? PresetSchedule.At(slots, _host.Now()) : null;
        return snapshot with
        {
            Moment = late, MomentNits = at.Nits, Mode = _modeButtons.FirstOrDefault(b => b.Value.Primary).Key ?? "",
            Glare = glare == null ? null : new MaterialGlare(glare.Key, glare.Ratio, glare.Guess),
            AwayFromOwnLevels = AwayFromOwnLevels(),
            ScheduleOn = period != null, Schedule = period == null ? [] : [.. slots.Select(s => new MaterialSlot(s.Preset, (int)s.Start.TotalMinutes))],
            NextMode = period?.NextPreset ?? "", NextMinute = period == null ? 0 : (int)period.Next.TimeOfDay.TotalMinutes,
            NowMinute = (int)_host.Now().TimeOfDay.TotalMinutes,
            LevelNits = [.. _settings.PresetLevels.Select(l => l.Nits)],
            Room = _settings.DeskRoom, Moths = _settings.DeskMoths, Language = _settings.DeskLanguage,
        };
    }

    /// <summary>Commands that need no particular screen. True when handled.</summary>
    private bool ExecuteDesk(MaterialAction action, int generation, int value)
    {
        switch (action)
        {
            case MaterialAction.Moment:
                if (generation == _generation && _nightSaver.Count == 0) { PullTo(Math.Clamp(value, 0, 1000) / 1000.0); ReadBackPanelsSoon(); }
                return true;
            case MaterialAction.Room:
                KeepChoice("room", () => _settings.DeskRoom, room => _settings.DeskRoom = room, value switch { 1 => "day", 2 => "night", _ => "light" });
                return true;
            case MaterialAction.Moths:
                KeepChoice("moths", () => _settings.DeskMoths, moths => _settings.DeskMoths = moths, value != 0);
                return true;
            case MaterialAction.Language:
                KeepChoice("language", () => _settings.DeskLanguage, language => _settings.DeskLanguage = language, value switch { 1 => "ja", 2 => "zh-Hant", _ => "en" });
                return true;
            default: return false;
        }
    }
}
