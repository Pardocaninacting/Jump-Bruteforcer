using System.Globalization;

namespace Jump_Bruteforcer;

// Scales are bins per unit. The state itself always stays at the selected physics precision.
internal readonly record struct StateGrid(int Y, int VY)
{
    public static readonly StateGrid Normal = new(10, 10);
    public static readonly StateGrid Fine = new(50, 50);
    public static readonly StateGrid Compact = new(6, 8);
    public bool Wide => Y > 10 || VY > 10;
    public bool Valid => Y is >= 1 and <= 1000 && VY is >= 1 and <= 1000;
    public string Label => Y == VY && 1000 % Y == 0
        ? (1d / Y).ToString("0.###", CultureInfo.InvariantCulture) : $"Y×{Y} VY×{VY}";
}

// Immutable so the worker can snapshot the entire experiment in one assignment.
internal sealed record SearchTuning
{
    public static readonly SearchTuning Default = new();
    public int SingleLimit { get; init; }
    public int PrecisionLimit { get; init; } = 1_000_000;
    public int PrecisionFirst { get; init; }
    public int MultiLimit { get; init; } = 150_000_000;
    public int MultiFirst { get; init; } = 12_000_000;
    public int Weight { get; init; } = 1;
    public int PrecisionWeight { get; init; } = 1;
    public int MultiWeight { get; init; } = 2;
    public StateGrid Primary { get; init; } = StateGrid.Normal;
    public StateGrid Precision { get; init; } = StateGrid.Fine;
    public StateGrid? Multi { get; init; }
    public int Slots { get; init; } = 4;
    public int Routes { get; init; } = 8;

    public StateGrid MultiGrid(CollisionMap map, bool cycling) =>
        Multi ?? (map.JtoolVines || cycling ? StateGrid.Compact : StateGrid.Normal);
}

public partial class Search
{
    private SearchTuning tuning = SearchTuning.Default;
    internal SearchTuning Tuning
    {
        get => tuning;
        set
        {
            if (value == tuning) return;
            bool updateRoutes = CollectEqualSolutions && value.Routes != tuning.Routes;
            tuning = value;
            if (updateRoutes) CandidateCount = value.Routes;
            OnPropertyChanged();
        }
    }

    internal int? StateLimit => UseLayeredBfs ? null : RetryMultiState ? MultiStateBudget :
        RetryPrecision ? PrecisionBudget : Tuning.SingleLimit > 0 ? Tuning.SingleLimit : null;
    internal int FirstLimit => RetryMultiState ? FirstPassBudget : RetryPrecision ? Tuning.PrecisionFirst : 0;
    internal StateGrid RetryGrid => RetryMultiState
        ? Tuning.MultiGrid(CollisionMap, CollisionMap.HasApples && InitialTick < AppleClock.Period)
        : Tuning.Precision;
}
