using static Jump_Bruteforcer.UI.UiText;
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
        if (s.UseLayeredBfs) parts.Add(T("Strategy.Minimize"));
        if (s.RetryMultiState)
        {
            parts.Add(T("Retry.Multi"));
            if (s.Tuning.Multi != null) parts.Add(s.RetryGrid.Label);
            if (s.Tuning.Slots != 4) parts.Add(T("Summary.Slots", s.Tuning.Slots));
        }
        if (s.RetryPrecision) parts.Add(s.RetryGrid.Label + T("Summary.Retry"));
        if (!s.UseLayeredBfs && s.Tuning.Primary != StateGrid.Normal) parts.Add(s.Tuning.Primary.Label + T("Summary.First"));
        if (!s.UseLayeredBfs && s.HeuristicWeight != 1) parts.Add(T("Summary.Weight", s.HeuristicWeight));
        if (s.AlignLaunch) parts.Add(T("Summary.Align"));
        if (s.CollectEqualSolutions) parts.Add(T("Summary.Routes", s.CandidateCount));
        if (s.AllowNudge) parts.Add(s.SetupOnly ? T("Summary.AD") : "A/D");
        if (s.DisableCactus) parts.Add(T("Summary.Cactus"));
        if (!s.PreferConcise) parts.Add(T("Summary.Raw"));
        if (parts.Count == 0) parts.Add(T("Summary.One"));
        if (s.PreferConcise && parts.Count == 1) parts.Add(T("Summary.Simple"));
        return string.Join("  ·  ", parts);
    }

    internal static string FailureDetails(Search s) => FailureDetails(s, UiText.Current);

    internal static string FailureDetails(Search s, TextCatalog text)
    {
        if (s.UseLayeredBfs) return text["Failure.Layered"];
        var lines = new List<string> { s.BudgetReached ? text["Failure.Limit"] : text["Failure.None"] };
        if (s.LaunchVisited != 0) lines.Add(text.Format("Failure.Align", s.LaunchVisited));
        lines.Add(text.Format("Failure.First", s.FirstPassVisited));
        if (s.RetryPrecision || s.RetryMultiState)
        {
            string label = s.RetryMultiState ? text["Params.Multi"] : text["Failure.Fine"];
            lines.Add(s.Retried ? text.Format("Failure.Retry", label, s.RetryVisited) : text.Format("Failure.NotStarted", label));
        }

        string hint = s.MissedLaunchColumn
            ? text["Failure.XA"]
            : s.BudgetReached && !s.Retried && s.RetryPrecision && s.FirstPassVisited > 0
            ? text["Failure.Reserve"]
            : s.BudgetReached
            ? text["Failure.Parameter"]
            : Current(s) == SearchPreset.Standard && !s.CollisionMap.HasVines && s.StartingVSpeed == 0
            ? text["Failure.Precision"]
            : text["Failure.Check"];
        return string.Join("\n", lines) + "\n\n" + hint;
    }

    public static bool Cycling(Search s) => s.CollisionMap.HasApples && s.InitialTick < AppleClock.Period;

    public static string Advice(Search s)
    {
        if (s.CollisionMap.HasVines && !s.RetryMultiState && Cycling(s))
            return T("Advice.Apple");
        if (s.CollisionMap.HasVines && s.RetryMultiState && (!s.UseFloat32 || !s.UseJtoolPhysics))
            return T("Advice.Jtool");
        if (s.CollisionMap.HasVines && Current(s) == SearchPreset.Standard)
            return T("Advice.Vine");
        return "";
    }
}
