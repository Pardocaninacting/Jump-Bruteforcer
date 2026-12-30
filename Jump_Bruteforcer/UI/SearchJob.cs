namespace Jump_Bruteforcer.UI;

/// <summary>
/// Keep the worker's WPF objects and candidate list separate from the bound model.
/// The UI serializes runs because the engine shares input flags and heat maps.
/// </summary>
internal static class SearchJob
{
    public static Task<Search> RunAsync(Search source, SearchMonitor monitor, AutoPolicy? auto = null)
    {
        var start = (source.StartX, source.StartY);
        var goal = (source.GoalX, source.GoalY);
        var map = source.CollisionMap;
        double speed = source.StartingVSpeed;
        bool optimal = source.UseLayeredBfs, concise = source.PreferConcise;
        bool noCactus = source.DisableCactus;
        int candidates = source.CandidateCount;
        var tuning = source.Tuning;
        int penalty = source.NudgePenalty;
        bool setupOnly = source.SetupOnly;
        bool single = source.UseFloat32, retry = source.RetryPrecision, align = source.AlignLaunch;
        bool jtoolPhysics = source.UseJtoolPhysics, multi = source.RetryMultiState;
        int appleStart = source.AppleStart;

        return Task.Run(() =>
        {
            var run = auto != null ? Search.RunAuto(start, goal, map, speed, appleStart, auto, monitor) : new Search(start, goal, map)
            {
                Monitor = monitor,
                StartingVSpeed = speed,
                AppleStart = appleStart,
                UseFloat32 = single,
                UseJtoolPhysics = jtoolPhysics,
                UseLayeredBfs = optimal,
                Tuning = tuning,
                CandidateCount = candidates,
                RetryPrecision = retry,
                RetryMultiState = multi,
                AlignLaunch = align,
                DisableCactus = noCactus,
                PreferConcise = concise,
                NudgePenalty = penalty,
                SetupOnly = setupOnly
            };
            if (auto == null) run.RunAStar();
            monitor.Cancellation.ThrowIfCancellationRequested();
            run.Monitor = null;
            foreach (var candidate in run.Candidates) candidate.Points.Freeze();
            if (!run.PlayerPath.IsFrozen) run.PlayerPath.Freeze();
            VisualizeSearch.stateMap.Freeze();
            VisualizeSearch.heuristicMap.Freeze();
            return run;
        }, monitor.Cancellation);
    }
}
