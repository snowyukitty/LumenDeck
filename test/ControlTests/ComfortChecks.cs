using System.Text.Json;
using LumenDeck;

internal static partial class Program
{
    private sealed class ComfortFake : IComfortHardware
    {
        public ComfortProfile Value = new() { Key = "unit-a", DisplayName = "Display A", Brightness = 100,
            Contrast = 70, Kelvin = 6000, HardwareMode = "Cinema" };
        public readonly List<string> Writes = [];
        public bool RefuseRead, IgnoreMode, IgnoreLevels;
        public bool UnverifiedAfterWrite;
        public ComfortReading Read() => RefuseRead ? throw new InvalidOperationException("disconnected")
            : new(Value, ["Cinema", "Custom", "Reader"], "", !UnverifiedAfterWrite || Writes.Count == 0);
        public void SetMode(string mode)
        {
            Writes.Add("mode:" + mode);
            if (!IgnoreMode) Value = Value with { HardwareMode = mode, Brightness = 94, Contrast = 66 };
        }
        public void SetLevels(ComfortProfile profile)
        {
            Writes.Add("levels");
            if (!IgnoreLevels) Value = Value with { Brightness = profile.Brightness, Contrast = profile.Contrast, Kelvin = profile.Kelvin };
        }
    }
    private static void CheckComfort()
    {
        static bool Fails(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } }
        var hardware = new ComfortFake();
        var session = new ComfortSession(hardware, "unit-a");
        var original = session.Refresh().Profile;
        Assert(hardware.Writes.Count == 0, "reading a comfort reference never adjusts a display");
        var changed = session.ApplyMode("Custom");
        Assert(changed.Profile.Brightness == 94 && changed.Profile.Contrast == 66 &&
            session.Previous == original, "mode-dependent levels are observed and original snapshot retained");
        hardware.Writes.Clear();
        var restored = session.Restore(original);
        Assert(hardware.Writes.SequenceEqual(new[] { "mode:Cinema", "levels" }) &&
            ComfortSession.Matches(original, restored.Profile), "restore mode precedes levels and restores complete supported reference");
        Assert(session.Previous.HardwareMode == "Custom", "previous is the immediate pre-restore observation");
        hardware.Writes.Clear();
        Assert(Fails(() => session.Restore(original with { Key = "unit-b" })) && hardware.Writes.Count == 0,
            "wrong-display reference cannot write");
        Assert(Fails(() => session.Restore(original with { Brightness = double.NaN })) && hardware.Writes.Count == 0,
            "non-finite persisted levels cannot write");
        Assert(Fails(() => session.ApplyMode("Unlisted")) && hardware.Writes.Count == 0,
            "unadvertised mode is refused before writing");
        hardware.IgnoreMode = true;
        Assert(Fails(() => session.ApplyMode("Reader")) && session.Previous.HardwareMode == "Cinema",
            "positive write with unchanged readback is not success and retains recovery");
        hardware.IgnoreMode = false;
        hardware.IgnoreLevels = true;
        Assert(Fails(() => session.Restore(original with { Brightness = 35 })),
            "partial restoration is reported when brightness did not verify");
        hardware.RefuseRead = true;
        Assert(Fails(() => session.Refresh()) && session.Current == null,
            "failed fresh read clears saveable current state");
        Assert(!LgOnScreenControl.ValidMode("Cinema\n-c fwupdate") && LgOnScreenControl.ValidMode("Dark Room1"),
            "mode token bounds preserve spaces and reject control characters");
        Assert(LgOnScreenControl.ResolveId("1 LG HDR 4K\n3 LG Ultra HD", "LG Ultra HD") == "3",
            "vendor IDs are discovered by exact name rather than cached display number");
        Assert(LgOnScreenControl.ResolveId("[Monitor Display ID]     [Monitor Name in EDID]\r\n1                        LG HDR 4K\r\n3                        LG Ultra HD", "LG HDR 4K") == "1",
            "Windows vendor output resolves the first row as well as the final row");
        Assert(Fails(() => LgOnScreenControl.ResolveId("1 LG Ultra HD\n3 LG Ultra HD", "LG Ultra HD")),
            "same-name vendor targets fail closed");
        Assert(Fails(() => LgOnScreenControl.ParseValue("No supported command found.", "PictureMode")),
            "unsupported zero-exit vendor response does not become a mode");
        string mode = "Cinema";
        bool accept = false;
        var vendor = new LgOnScreenControl(args =>
        {
            if (args[1] == "list") return "3 LG Ultra HD";
            if (args[^1] == "list") return "Cinema\nCustom\nDark Room1";
            if (args[^1] == "get") return "PictureMode value is : " + mode;
            if (accept) mode = args[^1];
            return "PictureMode value is : " + args[^1];
        });
        Assert(Fails(() => vendor.Set("LG Ultra HD", "Custom")), "vendor set acknowledgement cannot bypass fresh readback");
        accept = true;
        vendor.Set("LG Ultra HD", "Dark Room1");
        Assert(mode == "Dark Room1", "vendor applies one exact enumerated token including spaces");
        var settings = new AppSettings { ComfortProfiles = [original with { RememberedAt = DateTimeOffset.UtcNow }] };
        var json = JsonSerializer.Serialize(settings);
        var roundtrip = JsonSerializer.Deserialize<AppSettings>(json);
        Assert(roundtrip.ComfortProfiles.Single().HardwareMode == "Cinema" &&
            !json.Contains("Summary") && !json.Contains("IsValid"), "comfort references persist without derived display text");
        roundtrip.Monitors.Add(new AppSettings.MonitorSetting { Key = original.Key, CustomBrightnessPercent = 35 });
        Assert(roundtrip.ComfortProfiles.Single().Brightness == 100,
            "ordinary Custom slider memory is separate from confirmed comfort memory");
        var warm = GammaControl.Compose(null, 6000);
        Assert(NativeComfortHardware.RampMatches(warm, GammaControl.Compose(null, 6000)) &&
            !NativeComfortHardware.RampMatches(warm, GammaControl.Identity()) &&
            !NativeComfortHardware.RampMatches(null, warm),
            "comfort warmth requires matching GPU readback rather than a remembered target");
        var incomplete = new ComfortFake { UnverifiedAfterWrite = true };
        var incompleteSession = new ComfortSession(incomplete, "unit-a");
        Assert(Fails(() => incompleteSession.ApplyMode("Custom")),
            "a matching mode with unverified levels cannot be reported as applied and read back");
        incomplete.Writes.Clear();
        Assert(Fails(() => incompleteSession.Restore(incomplete.Value)),
            "matching values cannot confirm restoration when the observation is incomplete");
    }
}
