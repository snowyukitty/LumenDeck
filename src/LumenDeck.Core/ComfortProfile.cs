using System.Text.Json;
using System.Text.Json.Serialization;

namespace LumenDeck;

/// <summary>An explicitly remembered preference, never a computed recommendation.</summary>
internal sealed record ComfortProfile
{
    public string Key { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public double? Brightness { get; init; }
    public double? Contrast { get; init; }
    public int Kelvin { get; init; } = 6500;
    public string HardwareMode { get; init; }
    public DateTimeOffset RememberedAt { get; init; }
    [JsonExtensionData] public Dictionary<string, JsonElement> AdditionalFields { get; init; }
    [JsonIgnore] public bool IsValid => !string.IsNullOrWhiteSpace(Key) &&
        ValidPercent(Brightness) && ValidPercent(Contrast) && Kelvin is >= 3000 and <= 6500 &&
        (HardwareMode == null || LgOnScreenControl.ValidMode(HardwareMode));
    private static bool ValidPercent(double? value) => value == null ||
        double.IsFinite(value.Value) && value is >= 0 and <= 100;
    [JsonIgnore] public string Summary => $"Brightness {Percent(Brightness)} · Contrast {Percent(Contrast)} · {Kelvin}K" +
        (HardwareMode == null ? "" : $" · {HardwareMode}");
    private static string Percent(double? value) => value is double p ? $"{p:0.#}%" : "unavailable";
}

internal sealed record ComfortReading(ComfortProfile Profile, string[] Modes, string Notice, bool CanRemember);

internal interface IComfortHardware
{
    ComfortReading Read();
    void SetMode(string mode);
    void SetLevels(ComfortProfile profile);
}

/// <summary>Ordered transitions with a separate, retained pre-change snapshot.</summary>
internal sealed class ComfortSession(IComfortHardware hardware, string key)
{
    public ComfortReading Current { get; private set; }
    public ComfortProfile Previous { get; private set; }
    public ComfortReading Refresh()
    {
        Current = null; // A failed read must not leave a saveable stale observation.
        var reading = hardware.Read();
        if (reading.Profile.Key != key || !reading.Profile.IsValid)
            throw new InvalidOperationException("Display identity or values could not be verified.");
        return Current = reading;
    }

    public ComfortReading ApplyMode(string mode)
    {
        var before = Refresh();
        if (!before.CanRemember || !before.Modes.Contains(mode, StringComparer.Ordinal))
            throw new InvalidOperationException("This display did not offer that picture mode.");
        Previous = before.Profile;
        Current = null;
        hardware.SetMode(mode);
        var after = Refresh();
        if (!after.CanRemember || after.Profile.HardwareMode != mode)
            throw new InvalidOperationException("The requested picture mode did not verify. Read again or restore Previous.");
        return after;
    }

    public ComfortReading Restore(ComfortProfile profile)
    {
        if (profile == null || !profile.IsValid || profile.Key != key)
            throw new InvalidOperationException("This comfort setting does not belong to the selected display.");
        var before = Refresh();
        if (!before.CanRemember || profile.HardwareMode != null &&
            !before.Modes.Contains(profile.HardwareMode, StringComparer.Ordinal))
            throw new InvalidOperationException("The saved picture mode is not currently available. No settings were applied.");
        Previous = before.Profile;
        Current = null;
        if (profile.HardwareMode != null && before.Profile.HardwareMode != profile.HardwareMode)
            hardware.SetMode(profile.HardwareMode);
        hardware.SetLevels(profile); // Mode first: it can replace brightness and contrast.
        var after = Refresh();
        if (!after.CanRemember || !Matches(profile, after.Profile))
            throw new InvalidOperationException("Some settings did not verify. Read again or restore Previous.");
        return after;
    }

    internal static bool Matches(ComfortProfile wanted, ComfortProfile actual) =>
        wanted.Key == actual.Key && wanted.Kelvin == actual.Kelvin &&
        (wanted.HardwareMode == null || wanted.HardwareMode == actual.HardwareMode) &&
        Near(wanted.Brightness, actual.Brightness) && Near(wanted.Contrast, actual.Contrast);
    private static bool Near(double? wanted, double? actual) => wanted == null ||
        actual != null && Math.Abs(wanted.Value - actual.Value) <= 0.6;
}
