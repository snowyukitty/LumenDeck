using System.Text.Json;
using LumenDeck;

internal static partial class Program
{
    private static void CheckDeskLight(string directory)
    {
        var levels = new AppSettings(Path.Combine(directory, "desk-light.json")).PresetLevels;
        Assert(DeskLight.At(levels, 0) == new DeskLight.Moment(160, 6500) && DeskLight.At(levels, 0.5) == new DeskLight.Moment(100, 5000) &&
            DeskLight.At(levels, 1) == new DeskLight.Moment(60, 4000), "the cord meets Day, Evening and Night at their exact targets");
        Assert(DeskLight.At(levels, 0.25) == new DeskLight.Moment(126, 5750), "halfway in time is an equal ratio of light, not half the nits");
        var steps = Enumerable.Range(0, 101).Select(i => DeskLight.At(levels, i / 100.0)).ToArray();
        Assert(steps.Zip(steps.Skip(1)).All(p => p.Second.Nits <= p.First.Nits && p.Second.Kelvin <= p.First.Kelvin), "pulling the cord down never brightens or cools");
        Assert(DeskLight.At(levels, -3) == DeskLight.At(levels, 0) && DeskLight.At(levels, 9) == DeskLight.At(levels, 1) &&
            DeskLight.At(levels, double.NaN) == DeskLight.At(levels, 0), "a moment outside the cord is held at its end");
        Presets.Level[] own = [new("Day", 233, 6480, ""), new("Evening", 90, 5120, ""), new("Night", 1, 3000, "")];
        Assert(DeskLight.At(own, 0) == new DeskLight.Moment(233, 6480) && DeskLight.At(own, 0.5) == new DeskLight.Moment(90, 5120) &&
            DeskLight.At(own, 1) == new DeskLight.Moment(1, 3000), "personal targets are met exactly, without rounding");
        foreach (double late in new[] { 0, 0.3, 0.5, 0.82, 1 })
            Assert(Math.Abs(DeskLight.Nearest(levels, DeskLight.At(levels, late).Nits, DeskLight.At(levels, late).Kelvin) - late) <= 0.03,
                "a desk set to a moment hangs the cord at that moment: " + late);

        static DeskLight.Glare Of(params (int Nits, bool Guess)[] lit) => DeskLight.Brightest([.. lit.Select((s, i) => new DeskLight.Screen("s" + i, s.Nits, s.Guess))]);
        Assert(Of((250, false)) == null && Of() == null, "one screen has nothing to outshine");
        Assert(Of((160, false), (160, false), (160, false)) == null, "matched screens accuse nobody");
        Assert(Of((160, false), (232, false), (150, false)) is { Key: "s1", Guess: false, Level: 155 }, "a screen 30% over the middle of the others is named with the level that would match");
        Assert(Of((160, false), (205, false), (160, false)) == null, "a small difference stays silent");
        Assert(Of((160, true), (232, false), (160, false)) == null, "the same difference stays silent when any profile is generic");
        Assert(Of((100, true), (232, true)) is { Key: "s1", Guess: true }, "a very clear difference is mentioned, and marked as a guess");
        Assert(Of((0, false), (0, false)) == null, "dark screens divide by nothing");

        // Files written by 1.6.0 know none of the new fields. They open unchanged, and nothing old is lost on the way back.
        string path = Path.Combine(directory, "from-1.6.0.json");
        const string old = """
            {"Monitors":[{"Key":"example-a","LastSeenName":"Studio 27","Kelvin":5000,"CustomBrightnessPercent":61.5,"CustomKelvin":5600,"NightBrightnessPercent":2,
              "ScreenBlankHotkey":"Ctrl+Alt+B","NightDimActive":true,"NightDimBrightnessPercent":61.5,"NightDimBrightnessRaw":61,"SomethingNewer":7}],
             "ComfortProfiles":[{"Key":"example-a","DisplayName":"Studio 27","Brightness":40,"Kelvin":5200}],
             "PresetTargets":[{"Name":"Night","Nits":55,"Kelvin":3800}],"Schedule":{"Enabled":true,"Entries":[{"Preset":"Day","Start":"06:45","Enabled":true}]},
             "UseMaterialInterface":true,"MaterialFinish":"frost","MaterialBackdrop":"glass","MinimiseToTray":false,"NightWorkMonitorKey":"example-a"}
            """;
        File.WriteAllText(path, old);
        var opened = AppSettings.Load(path);
        Assert(opened is { DeskRoom: "light", DeskMoths: true, DeskLanguage: "en" } && !opened.BrightIsFineFor("example-a"), "a 1.6.0 file opens with the new choices at their defaults");
        opened.DeskMoths = false; opened.DeskLanguage = "ja"; opened.SetBrightIsFine("example-a", null, true);
        Assert(opened.Save(), "the opened file saves");
        using var before = JsonDocument.Parse(old); using var after = JsonDocument.Parse(File.ReadAllText(path));
        CheckKept(before.RootElement, after.RootElement, "$");
        var again = AppSettings.Load(path);
        Assert(again is { DeskMoths: false, DeskLanguage: "ja", MaterialFinish: "frost", MaterialBackdrop: "glass" } && again.BrightIsFineFor("example-a") &&
            again.NightDimActiveFor("example-a"), "new choices persist beside the old appearance and the Night saver recovery record");
        File.WriteAllText(path, """{"DeskRoom":null,"DeskLanguage":"xx"}""");
        Assert(AppSettings.Load(path) is { DeskRoom: "light", DeskLanguage: "en" }, "unknown room and language values fall back instead of failing");

        // The shape 1.0.0 wrote, the only earlier public download. It knew warmth and three preferences.
        path = Path.Combine(directory, "from-1.0.0.json");
        const string first = """
            {
              "Monitors": [
                { "Key": "example-a", "LastSeenName": "Studio 27", "Kelvin": 4300 },
                { "Key": "example-b", "LastSeenName": "Reading 24", "Kelvin": 6500 }
              ],
              "ReapplyColourOnStart": false,
              "StartMinimised": true,
              "MinimiseToTray": false
            }
            """;
        File.WriteAllText(path, first);
        opened = AppSettings.Load(path);
        Assert(opened is { ReapplyColourOnStart: false, StartMinimised: true, MinimiseToTray: false, UseMaterialInterface: true, Schedule.Enabled: false } &&
            opened.KelvinFor("example-a") == 4300 && opened.KelvinFor("example-b") == 6500, "a 1.0.0 file keeps its warmth and preferences, opens the new window and starts no schedule");
        Assert(opened.Save(), "the 1.0.0 file saves");
        using var beforeFirst = JsonDocument.Parse(first); using var afterFirst = JsonDocument.Parse(File.ReadAllText(path));
        CheckKept(beforeFirst.RootElement, afterFirst.RootElement, "$");

        // A first run speaks the language of Windows. A choice is never replaced, and English is a choice too.
        foreach (var (windows, expected) in new[] { ("ja-JP", "ja"), ("zh-TW", "zh-Hant"), ("zh-Hant-HK", "zh-Hant"), ("zh-HK", "zh-Hant"), ("zh-CN", "en"), ("zh-Hans-CN", "en"), ("en-US", "en"), ("de-DE", "en"), ("", "en") })
        {
            var fresh = new AppSettings(Path.Combine(directory, "fresh.json")); fresh.FollowWindowsLanguage(windows);
            Assert(fresh.DeskLanguage == expected, $"a first run on Windows in '{windows}' speaks {expected}");
        }
        foreach (string chosen in new[] { "en", "ja", "zh-Hant" })
        {
            path = Path.Combine(directory, "chosen.json"); File.WriteAllText(path, $$"""{"DeskLanguage":"{{chosen}}"}""");
            opened = AppSettings.Load(path); opened.FollowWindowsLanguage(chosen == "ja" ? "zh-TW" : "ja-JP");
            Assert(opened.DeskLanguage == chosen, $"a saved choice of {chosen} stays");
        }
        path = Path.Combine(directory, "from-1.6.0-again.json"); File.WriteAllText(path, old);
        opened = AppSettings.Load(path); opened.FollowWindowsLanguage("ja-JP");
        Assert(opened.DeskLanguage == "ja", "a file from before there was a choice follows Windows as well");
        path = Path.Combine(directory, "command-line-first.json"); opened = new AppSettings(path);
        Assert(opened.Save() && !File.ReadAllText(path).Contains("DeskLanguage"), "a save by the command line leaves the language open");
    }

    /// <summary>Every value of the old file must still be there, at the same place.</summary>
    private static void CheckKept(JsonElement before, JsonElement after, string at)
    {
        if (before.ValueKind == JsonValueKind.Object)
            foreach (var p in before.EnumerateObject())
            {
                Assert(after.TryGetProperty(p.Name, out var now), "saved settings keep " + at + "." + p.Name);
                CheckKept(p.Value, now, at + "." + p.Name);
            }
        else if (before.ValueKind == JsonValueKind.Array)
            foreach (var (item, i) in before.EnumerateArray().Select((item, i) => (item, i))) CheckKept(item, after[i], at + "[" + i + "]");
        else if (!JsonElement.DeepEquals(before, after)) throw new InvalidOperationException("saved settings changed " + at);
    }
}
