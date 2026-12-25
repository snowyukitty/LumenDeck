namespace LumenDeck.Material;

public sealed record DisplayBounds(int Left, int Top, int Width, int Height);

/// <summary>What a screen has said about the brightness it was last asked for.</summary>
public enum MaterialAnswer
{
    /// <summary>Read from the display; nothing was asked since.</summary>
    Heard,
    /// <summary>Not sent yet. Another display is still being talked to, and this one has done nothing wrong.</summary>
    Queued,
    /// <summary>Asked for, and still waiting for the display to say it back.</summary>
    Asked,
    /// <summary>The display said the asked value back.</summary>
    Confirmed,
    /// <summary>Sent to a display that has not said anything back.</summary>
    Unconfirmed,
    /// <summary>Asked several times. The display refused, disagreed or never answered.</summary>
    Unanswered,
}

public sealed record MaterialDisplay(string Key, string Name, string Position, DisplayBounds Bounds,
    bool Primary, bool BrightnessSupported, int BrightnessMin, int BrightnessMax, int Brightness,
    string BrightnessText, string BrightnessStatus, string Estimate, bool ContrastSupported,
    int ContrastMin, int ContrastMax, int Contrast, string ContrastStatus, int Kelvin,
    bool Blanked, string Warning, string Shortcut)
{
    public MaterialAnswer Answer { get; init; }
    /// <summary>Percent of the hardware range last asked for, and last heard from the display itself.</summary>
    public int AskedPercent { get; init; }
    public int? HeardPercent { get; init; }
    /// <summary>The display being talked to while this one is <see cref="MaterialAnswer.Queued"/>.</summary>
    public string BehindName { get; init; } = "";
    /// <summary>The display did answer the last request, with another value. Otherwise an unanswered one said nothing.</summary>
    public bool Disagrees { get; init; }
    /// <summary>The value the picture may show: what was heard once an answer failed, otherwise what was asked.</summary>
    public int ShownPercent => Answer == MaterialAnswer.Unanswered ? HeardPercent ?? AskedPercent : AskedPercent;
    /// <summary>The linear light estimate for this panel. Guess means a generic profile, not the owner's.</summary>
    public int FloorNits { get; init; } = 45;
    public int PeakNits { get; init; } = 300;
    public bool Guess { get; init; } = true;
    public double NitsAt(double percent) => FloorNits + (PeakNits - FloorNits) * percent / 100;
    public bool BrightIsFine { get; init; }
    /// <summary>Which earlier changes were never confirmed, by their names in <see cref="Words"/>, separated by commas.</summary>
    public string Unsure { get; init; } = "";
    /// <summary>Remembered comfortable light. EditorOnly means it includes a hardware mode the comfort editor must verify.</summary>
    public bool Remembered { get; init; }
    public int? RememberedPercent { get; init; }
    public int RememberedKelvin { get; init; } = 6500;
    public bool RememberedInEditorOnly { get; init; }
    /// <summary>The brightness and the warmth Shoo took from this screen, each for as long as it still holds what Shoo asked for.</summary>
    public int? BeforeShooPercent { get; init; }
    public int? BeforeShooKelvin { get; init; }
}

public sealed record MaterialSlot(string Mode, int StartMinute);
/// <summary>The one screen that outshines the rest, by estimated light.</summary>
public sealed record MaterialGlare(string Key, double Ratio, bool Guess);

public sealed record MaterialSnapshot(int Generation, string SelectedKey, IReadOnlyList<MaterialDisplay> Displays,
    bool Reading, string Status, bool Warning, bool NightActive, bool NightAvailable, string WorkKey,
    bool SavePending, bool KeepRunning, bool StartMinimised,
    bool? Startup, bool ReapplyWarmth, string SaveStatus, string ScheduleStatus)
{
    public bool PreferencesLocked { get; init; }
    /// <summary>The warning as a sentence of <see cref="Words"/> and its values, one per line. Empty when the picture already shows it.</summary>
    public string Note { get; init; } = "";
    public string NoteValues { get; init; } = "";
    public string DayHelp { get; init; } = "";
    public string EveningHelp { get; init; } = "";
    public string NightHelp { get; init; } = "";
    public int NightBrightnessPercent { get; init; } = 5;
    /// <summary>Where the cord hangs: 0 Day, 0.5 Evening, 1 Night. Nits and Kelvin are what it asks for there.</summary>
    public double Moment { get; init; }
    public int MomentNits { get; init; }
    /// <summary>The preset in force on the whole desk, or empty when the desk is mixed.</summary>
    public string Mode { get; init; } = "";
    public MaterialGlare? Glare { get; init; }
    /// <summary>The desk differs from the levels its owner set by hand.</summary>
    public bool AwayFromOwnLevels { get; init; }
    public bool ScheduleOn { get; init; }
    public IReadOnlyList<MaterialSlot> Schedule { get; init; } = [];
    public string NextMode { get; init; } = "";
    public int NextMinute { get; init; }
    public int NowMinute { get; init; }
    /// <summary>What Day, Evening and Night ask for, in estimated nits.</summary>
    public IReadOnlyList<int> LevelNits { get; init; } = [];
    public string Room { get; init; } = "light";
    public bool Moths { get; init; } = true;
    public string Language { get; init; } = "en";
}

public enum MaterialAction
{
    SelectDisplay, Brightness, Contrast, Warmth, PresetDay, PresetEvening, PresetNight, Custom,
    AllDay, AllEvening, AllNight, AllCustom, WarmthOff, Blank,
    Refresh, Identify, NightSaver, WorkDisplay, RetrySave, Startup, StartMinimised, KeepRunning,
    ReapplyWarmth, Classic, Exit, DismissWarning, NightBrightness,
    /// <summary>Value is thousandths of the way from Day to Night.</summary>
    Moment,
    /// <summary>Bring the screen that stands out level with the others.</summary>
    Shoo,
    /// <summary>Give that screen its earlier light back.</summary>
    UndoShoo,
    /// <summary>A hand took the cord. From here to letting go it is one movement.</summary>
    CordTaken,
    BrightIsFine, Remember, BackToRemembered, AskAgain,
    /// <summary>0 follows the light, 1 always day, 2 always night.</summary>
    Room,
    Moths,
    /// <summary>0 English, 1 Japanese, 2 Traditional Chinese.</summary>
    Language,
}

/// <summary>Immutable observations and UI-thread commands; this assembly owns no device or persistence.</summary>
public interface IMaterialHost : IMaterialEditors
{
    MaterialSnapshot Capture();
    void Execute(MaterialAction action, string key, int generation, int value = 0);
    void CloseRequested();
    void MinimiseRequested();
    void VisibilityChanged();
}
