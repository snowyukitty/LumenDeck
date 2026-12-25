namespace LumenDeck;

/// <summary>Used only while the GUI's comfort session has exclusive adjustment ownership.</summary>
internal sealed class NativeComfortHardware(string key, int kelvin) : IComfortHardware
{
    private int _kelvin = kelvin;
    private readonly LgOnScreenControl _lg = new();
    private readonly NativeDdcTransport _ddc = new();

    private T WithDisplay<T>(Func<Monitor, List<Monitor>, T> action)
    {
        var monitors = MonitorService.Enumerate();
        try
        {
            var target = monitors.SingleOrDefault(m => m.StableKey == key)
                ?? throw new InvalidOperationException("This display is disconnected. Reconnect it and read again.");
            return action(target, monitors);
        }
        finally { foreach (var monitor in monitors) monitor.Dispose(); }
    }
    private static bool IsLg(Monitor m) => m.Edid?.Manufacturer == "GSM";
    private static string LgName(Monitor m, List<Monitor> monitors)
    {
        string name = m.Edid?.ModelName;
        if (string.IsNullOrWhiteSpace(name) || monitors.Count(x => x.Edid?.ModelName == name) != 1)
            throw new InvalidOperationException("Identical LG display names cannot be mapped safely. Use the monitor's own menu.");
        return name;
    }
    public ComfortReading Read() => WithDisplay((m, monitors) =>
    {
        string mode = null, notice = "Remembers brightness, contrast and warmth. Other monitor-menu settings are not included.";
        string[] modes = [];
        bool canRemember = m.SupportsBrightness;
        if (IsLg(m))
        {
            try
            {
                (mode, modes) = _lg.Read(LgName(m, monitors));
                notice = "Includes the LG picture mode, which can change levels and image processing. Other monitor-menu controls are not saved individually.";
                // Vendor queries take seconds: obtain levels after the mode observation.
                if (!_ddc.Read(m, DdcWorker.Feature.Brightness, out m.Brightness)) canRemember = false;
                if (m.SupportsContrast && !_ddc.Read(m, DdcWorker.Feature.Contrast, out m.Contrast)) canRemember = false;
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
            { notice = ex.Message; canRemember = false; }
        }
        int observedKelvin = m.GammaIsOurs ? _kelvin : GammaControl.NeutralKelvin;
        if (!RampMatches(m.CapturedRamp, GammaControl.Compose(m.BaselineRamp, observedKelvin)))
        {
            canRemember = false;
            notice += " Warmth could not be verified. Close this window, refresh and check for another colour-control app.";
        }
        return new ComfortReading(new ComfortProfile { Key = key, DisplayName = m.DisplayName,
            Brightness = m.SupportsBrightness ? Presets.RawToPercent(m, m.Brightness) : null,
            Contrast = m.SupportsContrast ? Presets.ToPercent(m.Contrast, m.ContrastMin, m.ContrastMax) : null,
            Kelvin = observedKelvin, HardwareMode = mode }, modes, notice, canRemember);
    });
    public void SetMode(string mode) => WithDisplay((m, monitors) =>
    {
        if (!IsLg(m)) throw new InvalidOperationException("Vendor picture modes are available only for LG displays.");
        _lg.Set(LgName(m, monitors), mode);
        return true;
    });
    public void SetLevels(ComfortProfile profile) => WithDisplay((m, _) =>
    {
        if (profile.Key != key || !profile.IsValid) throw new InvalidOperationException("Invalid comfort setting.");
        void Write(DdcWorker.Feature feature, int raw)
        {
            for (int attempt = 0; attempt < DdcWorker.VerifyAttempts; attempt++)
            {
                _ddc.Write(m, feature, 0, raw);
                Thread.Sleep(DdcWorker.VerifySettleMilliseconds);
                if (_ddc.Read(m, feature, out int actual) && actual == raw) return;
            }
            throw new InvalidOperationException($"{feature} did not verify. Some settings may have changed; restore Previous if needed.");
        }
        if (profile.Brightness is double brightness)
        {
            if (!m.SupportsBrightness) throw new InvalidOperationException("Brightness is unavailable.");
            Write(DdcWorker.Feature.Brightness, Presets.PercentToRaw(m, brightness));
        }
        if (profile.Contrast is double contrast)
        {
            if (!m.SupportsContrast) throw new InvalidOperationException("Contrast is unavailable.");
            Write(DdcWorker.Feature.Contrast, Presets.FromPercent(contrast, m.ContrastMin, m.ContrastMax));
        }
        m.Kelvin = profile.Kelvin;
        if (!DisplayGamma.Apply(m) || !RampMatches(GammaControl.Capture(m.DeviceName),
                GammaControl.Compose(m.BaselineRamp, profile.Kelvin)))
            throw new InvalidOperationException("Warmth did not verify. Read again before remembering these settings.");
        _kelvin = profile.Kelvin;
        DisplayGamma.Save();
        return true;
    });
    internal static bool RampMatches(ushort[] actual, ushort[] expected) =>
        actual != null && expected != null && actual.SequenceEqual(expected);
}
