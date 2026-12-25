namespace LumenDeck;

/// <summary>
/// Light of the whole desk: any moment between the three presets, and which
/// screen stands out. Works on estimated luminance only, so everything here
/// carries whether the estimate is the owner's or a generic guess.
/// </summary>
internal static class DeskLight
{
    public sealed record Moment(int Nits, int Kelvin);
    public sealed record Screen(string Key, int Nits, bool Guess);
    /// <summary>Level is what the other screens show; Guess means a generic profile took part.</summary>
    public sealed record Glare(string Key, double Ratio, int Level, bool Guess);

    /// <summary>A screen stands out from 30% over the middle of the others.</summary>
    public const double KnownRatio = 1.3;
    /// <summary>
    /// Two generic profiles can differ by more than that without either screen
    /// being brighter, so a guess has to be far clearer before it is mentioned.
    /// </summary>
    public const double GuessedRatio = 1.6;

    /// <summary>
    /// 0 is Day, 0.5 Evening and 1 Night, using the owner's own targets. Light
    /// moves in equal ratios, which is how steps of brightness look equal.
    /// </summary>
    public static Moment At(IReadOnlyList<Presets.Level> levels, double late)
    {
        late = double.IsFinite(late) ? Math.Clamp(late, 0, 1) : 0;
        var (from, to, t) = late <= 0.5 ? (levels[0], levels[1], late * 2) : (levels[1], levels[2], late * 2 - 1);
        double nits = Math.Max(1, from.Nits) * Math.Pow(Math.Max(1.0, to.Nits) / Math.Max(1, from.Nits), t);
        // The three presets keep their exact targets; only moments between them are rounded.
        int kelvin = t == 0 ? from.Kelvin : t == 1 ? to.Kelvin : (int)Math.Round((from.Kelvin + (to.Kelvin - from.Kelvin) * t) / 50) * 50;
        return new((int)Math.Round(nits), Math.Clamp(kelvin, GammaControl.MinKelvin, GammaControl.MaxKelvin));
    }

    /// <summary>Preset name when the cord rests exactly on one, otherwise null.</summary>
    public static string NameAt(double late) => late == 0 ? "Day" : late == 0.5 ? "Evening" : late == 1 ? "Night" : null;
    public static double? MomentOf(string preset) => preset?.ToLowerInvariant() switch { "day" => 0, "evening" => 0.5, "night" => 1, _ => null };

    /// <summary>Where a cord would hang for this light, for a desk nobody has set with it yet. NaN nits: judge by warmth alone.</summary>
    public static double Nearest(IReadOnlyList<Presets.Level> levels, double nits, double kelvin)
    {
        double best = 0, distance = double.MaxValue;
        for (int i = 0; i <= 50; i++)
        {
            var at = At(levels, i / 50.0);
            double light = double.IsNaN(nits) ? 0 : Math.Log(Math.Max(1, nits) / at.Nits), tint = (kelvin - at.Kelvin) / 2500.0, d = light * light + tint * tint;
            if (d < distance) { distance = d; best = i / 50.0; }
        }
        return best;
    }

    /// <summary>The one screen that outshines the rest, or null. Needs two lit screens with a known request.</summary>
    public static Glare Brightest(IReadOnlyCollection<Screen> lit)
    {
        Glare best = null;
        if (lit.Count < 2) return null;
        foreach (var screen in lit)
        {
            double level = Median(lit.Where(s => s != screen).Select(s => (double)s.Nits));
            double ratio = screen.Nits / Math.Max(1, level);
            bool guess = lit.Any(s => s.Guess);
            if (ratio >= (guess ? GuessedRatio : KnownRatio) && (best == null || ratio > best.Ratio))
                best = new(screen.Key, ratio, (int)Math.Round(level), guess);
        }
        return best;
    }

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? 0 : sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }
}
