using System.Globalization;

namespace Jump_Bruteforcer.UI;

internal enum SearchPreset { Standard, Precision, XaMaze, Custom }

/// <summary>Presets are shortcuts to ordinary solver settings. The settings remain the source of truth.</summary>
internal static class SearchSetup
{
    // Keep manual fine retries at their usual defaults. The preset favors finding
    // a route within a bounded search and exposes both weights in Parameters.
    internal static readonly SearchTuning PrecisionTuning = SearchTuning.Default with
    {
        PrecisionLimit = 4_000_000, Weight = 3, PrecisionWeight = 3
    };

    public static SearchPreset Current(Search s)
    {
        if (s.UseLayeredBfs || s.CollectEqualSolutions || !s.PreferConcise ||
            s.DisableCactus) return SearchPreset.Custom;

        if (s.Tuning == PrecisionTuning && s.UseFloat32 && !s.UseJtoolPhysics && s.RetryPrecision && !s.RetryMultiState
            && s.AlignLaunch == s.CanAlignLaunch && s.AllowNudge == s.CanNudgeSetup
            && (!s.AllowNudge || s.SetupOnly)) return SearchPreset.Precision;
        if (s.Tuning != SearchTuning.Default || s.AlignLaunch || s.AllowNudge) return SearchPreset.Custom;

        return (s.UseFloat32, s.UseJtoolPhysics, s.RetryPrecision, s.RetryMultiState) switch
        {
            (false, false, false, false) => SearchPreset.Standard,
            (true, true, false, true) when s.CollisionMap.HasVines => SearchPreset.XaMaze,
            _ => SearchPreset.Custom
        };
    }

    // The route, initial speed, clock and inactive A/D cost are independent of a preset.
    public static void Apply(Search s, SearchPreset preset)
    {
        if (preset == SearchPreset.Custom || (preset == SearchPreset.XaMaze && !s.CollisionMap.HasVines)) return;
        s.Tuning = preset == SearchPreset.Precision ? PrecisionTuning : SearchTuning.Default;
        s.UseLayeredBfs = false;
        s.CollectEqualSolutions = false;
        s.AlignLaunch = false;
        s.UseFloat32 = preset != SearchPreset.Standard;
        s.UseJtoolPhysics = preset == SearchPreset.XaMaze;
        s.RetryPrecision = preset == SearchPreset.Precision;
        s.RetryMultiState = preset == SearchPreset.XaMaze;
        s.PreferConcise = true;
        s.DisableCactus = false;
        s.AlignLaunch = preset == SearchPreset.Precision && s.CanAlignLaunch;
        s.SetupOnly = s.CanNudgeSetup;
        s.AllowNudge = s.SetupOnly;
    }

    public static int? Budget(Search s) => s.StateLimit;

    public static string Count(int n) => n >= 1_000_000 && n % 1_000_000 == 0 ? $"{n / 1_000_000}M" : n.ToString("N0");

    public static string EditCount(int value) => value > 0 && value % 1000 == 0
        ? value % 1_000_000 == 0 ? $"{value / 1_000_000}M" : $"{value / 1000}k"
        : value.ToString(CultureInfo.InvariantCulture);

    public static bool TryNumber(string input, bool count, out int number)
    {
        number = 0;
        string text = input.Trim();
        int scale = count && text.Length > 1 ? char.ToUpperInvariant(text[^1]) switch
        {
            'M' => 1_000_000, 'K' => 1000, _ => 1
        } : 1;
        if (scale == 1) return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        int dot = text.IndexOf('.');
        if (dot >= 0 && text.Length - dot - 2 > (scale == 1000 ? 3 : 6)) return false;
        if (!decimal.TryParse(text[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal n)
            || n > int.MaxValue) return false;
        n *= scale;
        if (n > int.MaxValue || n != decimal.Truncate(n)) return false;
        number = (int)n;
        return true;
    }

    public static string Summary(Search s)
    {
        var parts = new List<string>();
        if (s.UseLayeredBfs) parts.Add("Minimize frames");
        if (s.RetryMultiState)
        {
            parts.Add("Multi-state retry");
            if (s.Tuning.Multi != null) parts.Add(s.RetryGrid.Label);
            if (s.Tuning.Slots != 4) parts.Add($"{s.Tuning.Slots} per key");
        }
        if (s.RetryPrecision) parts.Add(s.RetryGrid.Label + " retry");
        if (!s.UseLayeredBfs && s.Tuning.Primary != StateGrid.Normal) parts.Add(s.Tuning.Primary.Label + " first");
        if (!s.UseLayeredBfs && s.HeuristicWeight != 1) parts.Add($"Weight {s.HeuristicWeight}");
        if (s.AlignLaunch) parts.Add("Align Y");
        if (s.CollectEqualSolutions) parts.Add($"Up to {s.CandidateCount} routes");
        if (s.AllowNudge) parts.Add(s.SetupOnly ? "A/D setup only" : "A/D");
        if (s.DisableCactus) parts.Add("No cactus");
        if (!s.PreferConcise) parts.Add("Raw inputs");
        if (parts.Count == 0) parts.Add("Single route");
        if (s.PreferConcise && parts.Count == 1) parts.Add("Simplified inputs");
        return string.Join("  ·  ", parts);
    }

    internal static string FailureDetails(Search s)
    {
        if (s.UseLayeredBfs) return "No route found in the layered search.";
        var lines = new List<string> { s.BudgetReached ? "State limit reached · incomplete" : "No route found" };
        if (s.LaunchVisited != 0) lines.Add($"Alignment    {s.LaunchVisited:N0} states");
        lines.Add($"First pass   {s.FirstPassVisited:N0} states");
        if (s.RetryPrecision || s.RetryMultiState)
        {
            string label = s.RetryMultiState ? "Multi-state" : "Fine retry ";
            lines.Add(s.Retried ? $"{label}  {s.RetryVisited:N0} states" : $"{label}  not started");
        }

        string hint = s.MissedLaunchColumn
            ? "An approach missed the required XA. If the game supports A/D, try Setup only."
            : s.BudgetReached && !s.Retried && s.RetryPrecision && s.FirstPassVisited > 0
            ? "In Parameters, set a lower first pass limit to leave room for a retry."
            : s.BudgetReached
            ? "Check the state limits in Parameters."
            : Current(s) == SearchPreset.Standard && !s.CollisionMap.HasVines && s.StartingVSpeed == 0
            ? "For Float32 games, try Precision to check launch heights. Disable A/D if unsupported."
            : "Check the endpoints and physics settings.";
        return string.Join("\n", lines) + "\n\n" + hint;
    }

    public static bool Cycling(Search s) => s.CollisionMap.HasApples && s.InitialTick < AppleClock.Period;

    public static string Advice(Search s)
    {
        if (s.CollisionMap.HasVines && !s.RetryMultiState && Cycling(s))
            return "Vines + apples can be slow.";
        if (s.CollisionMap.HasVines && s.RetryMultiState && (!s.UseFloat32 || !s.UseJtoolPhysics))
            return "Check Jtool vine settings.";
        if (s.CollisionMap.HasVines && Current(s) == SearchPreset.Standard)
            return "Does this map use sticky vines?";
        return "";
    }
}
