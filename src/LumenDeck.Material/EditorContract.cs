namespace LumenDeck.Material;

/// <summary>How a save ended. Only <see cref="Saved"/> means the file has it; everything else left the old values in force.</summary>
public enum MaterialSave { Saved, Busy, Changed, Unavailable, Failed, Invalid, Taken }

public sealed record MaterialLevel(string Mode, int Nits, int Kelvin);
/// <summary>The three levels, their defaults, and the light of the selected screen right now, or why that cannot be used.</summary>
public sealed record MaterialLevels(IReadOnlyList<MaterialLevel> Current, IReadOnlyList<MaterialLevel> BuiltIn,
    string HereName, int HereNits, int HereKelvin, bool HereKnown, int LowNits, int HighNits, int LowKelvin, int HighKelvin);

public sealed record MaterialTime(string Mode, bool Used, int Minute);
/// <summary>What these times would do at this moment: worked out by the schedule itself, so the sheet cannot promise anything else.</summary>
public sealed record MaterialOutlook(string Mode, int Since, string Next, int NextAt, bool RequestsNow, bool Deferred);

/// <summary>The panel profile behind one screen's estimate. Source is exact, broader or generic.</summary>
public sealed record MaterialEstimate(string Model, string Source, int Peak, int Floor, bool Measured, string Note, bool Removable, int FallbackPeak, int FallbackFloor)
{
    /// <summary>The host's own handle on what was opened. A save goes there and nowhere else, whatever was opened since.</summary>
    public object? Session { get; init; }
}

public enum MaterialComfortStep { Read, Remember, Restore, Previous, Picture }
public sealed record MaterialComfortLight(double? Brightness, double? Contrast, int Kelvin, string Picture);
/// <summary>Problem and Done are names of sentences, empty when there is nothing to say.</summary>
public sealed record MaterialComfort(string Problem, string Done, MaterialComfortLight? Now, MaterialComfortLight? Remembered, MaterialComfortLight? Before,
    IReadOnlyList<string> Pictures, bool MayRemember);

public enum MaterialOfferKind { Range, Choice, Press }
/// <summary>One of the monitor's own controls, offered because the monitor itself says it has it.</summary>
public sealed record MaterialOffer(int Code, string Name, MaterialOfferKind Kind, bool Risky, int Now, int Max, IReadOnlyList<(int Value, string Name)> Values);

/// <summary>What the sheets ask of the application. Drafts live in the window; nothing here is applied before it is saved.</summary>
public interface IMaterialEditors
{
    MaterialLevels OpenLevels();
    Task<MaterialSave> SaveLevels(IReadOnlyList<MaterialLevel> levels);
    IReadOnlyList<MaterialTime> OpenSchedule();
    MaterialOutlook? Outlook(IReadOnlyList<MaterialTime> times);
    Task<MaterialSave> SaveSchedule(bool on, IReadOnlyList<MaterialTime> times);
    /// <summary>Null when the profile file cannot be read safely.</summary>
    Task<MaterialEstimate?> OpenEstimate(string key, int generation);
    Task<MaterialSave> SaveEstimate(MaterialEstimate opened, int peak, int floor, bool measured, string note, bool remove);
    /// <summary>Takes the screens for itself until <see cref="CloseComfort"/>. A Problem without a Now means it did not start.</summary>
    Task<MaterialComfort> OpenComfort(string key, int generation);
    Task<MaterialComfort> Comfort(MaterialComfortStep step, string picture = "");
    void CloseComfort();
    /// <summary>Null when the screen is gone. Empty when the monitor offers nothing more.</summary>
    Task<IReadOnlyList<MaterialOffer>?> LoadOffers(string key, int generation);
    void SetOffer(string key, int generation, int code, int value);
    /// <summary>The written form of a key combination, or null when it cannot be a shortcut.</summary>
    string? ShortcutText(int virtualKey, bool control, bool alt, bool shift);
    Task<MaterialSave> SaveShortcut(string key, int generation, string text);
    string Version { get; }
    string Build { get; }
    /// <summary>The support report, exactly as it would be copied. No names, no identifiers.</summary>
    string Report();
}
