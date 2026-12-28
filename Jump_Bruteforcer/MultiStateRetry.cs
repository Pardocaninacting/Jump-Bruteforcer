using System.Diagnostics;

namespace Jump_Bruteforcer;

/// <summary>
/// Preserve the first representative of each predicted collision-row pair.
/// Only the duplicate key is approximate. Physics always uses the queued state.
/// </summary>
internal sealed class MultiStateVisits
{
    private readonly bool[] sensitive = new bool[Map.WIDTH * Map.HEIGHT];
    private readonly bool ignoreFacing;
    private readonly StateGrid grid;
    // Slot zero also covers ordinary space. Even a key straddling a
    // region boundary can consume at most four slots.
    internal VisitedStateSet[] Sets { get; }
    internal int Count { get; private set; }

    internal MultiStateVisits(CollisionMap map, bool ignoreFacing, CancellationToken token, bool dynamicApples = false,
        SearchTuning? tuning = null)
    {
        this.ignoreFacing = ignoreFacing;
        tuning ??= SearchTuning.Default;
        grid = tuning.MultiGrid(map, dynamicApples);
        Sets = new VisitedStateSet[tuning.Slots];
        for (int i = 0; i < Sets.Length; i++) Sets[i] = new VisitedStateSet(grid.Wide);
        if (Sets.Length == 1) return;
        const CollisionType special = CollisionType.GravityArrowUp | CollisionType.GravityArrowDown | CollisionType.Warp;
        for (int y = 0; y < Map.MaskHeight; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < Map.WIDTH; x++)
            {
                var cell = map.GetCollisionTypes(x, y, false);
                var vines = map.GetVineDistances(x, y);
                if ((cell & special) == 0 && (map.HasVines || (cell & CollisionType.Killer) == 0) &&
                    (!map.HasApples || cell == map.GetCollisionTypes(x, y, false, AppleClock.Hold)) &&
                    vines == default) continue;

                // One vine boost horizontally, about three falling frames vertically.
                int left = Math.Max(0, x - 15), right = Math.Min(Map.WIDTH - 1, x + 15);
                for (int row = Math.Max(0, y - 24); row <= Math.Min(Map.HEIGHT - 1, y + 24); row++)
                    Array.Fill(sensitive, true, row * Map.WIDTH + left, right - left + 1);
            }
        }
    }

    internal bool Add(in State state)
    {
        ulong key = PlayerNode.StateKey(state, ignoreFacing, grid);
        int slot = 0;
        if (sensitive[state.X + state.RoundedY * Map.WIDTH])
        {
            int near = (int)Math.Round(state.Y + state.VSpeed * 3);
            int far = (int)Math.Round(state.Y + state.VSpeed * 8);
            slot = ((near & 1) + ((far & 1) << 1)) & (Sets.Length - 1);
        }
        if (!Sets[slot].AddSpatial(key)) return false;
        Count++;
        return true;
    }
}

public partial class Search
{
    // Keep the extra candidate sets, clock masks and weighted ordering out of
    // the normal A* loop. FloodFill and heat counters are shared across passes.
    private SearchResult RunMultiState(int previous, int limit)
    {
        int weight = Tuning.MultiWeight;
        // Keep the original 0.1 sibling filter for compact retries. A finer
        // experiment must not drop distinct candidates before the visit check.
        var siblings = new StateGrid(Math.Max(10, RetryGrid.Y), Math.Max(10, RetryGrid.VY));
        var startTime = Stopwatch.GetTimestamp();
        Monitor?.Begin("A* · multi-state retry", previous);
        var token = Monitor?.Cancellation ?? default;
        var root = Root();
        bool ignoreFacing = (!CollisionMap.HasVines || CollisionMap.JtoolVines) && !PlayerNode.DisableFacingNormalization;
        bool dynamicApples = CollisionMap.HasApples && InitialTick < AppleClock.Period;
        var visits = new MultiStateVisits(CollisionMap, ignoreFacing, token, dynamicApples, Tuning);
        var schedule = dynamicApples ? new AppleSchedule(CollisionMap, Physics, InitialTick) : null;
        var steps = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        var links = new PathLinkStore();
        links.ReserveRootSentinel();
        var queue = new BucketQueue();
        visits.Add(root.State);
        queue.Push(new SearchNode(root.State, 0), 0, Distance(root), weight);
        int expanded = 0;
        bool success = false;
        while (visits.Count < limit && queue.TryPop(out SearchNode node, out uint cost))
        {
            if ((expanded++ & 4095) == 0) Monitor?.Check(previous + visits.Count);
            var state = node.State;
            if (CollisionMap.ReachesGoal(state, goal))
            {
                var inputs = SearchOutput.GetInputs(node.NodeIndex, links);
                if (schedule != null && !schedule.TrySchedule(root.State, inputs, token, out inputs)) continue;
                if (!ReachesGoal(inputs)) continue;
                // Keep jump holds and releases on sticky-vine routes. Even a
                // locally redundant release changes the next boost in Jtool.
                SetSolution(root, SimplifyInputs(inputs, exactEnd: CollisionMap.JtoolVines));
                success = true;
                break;
            }

            int count = schedule != null
                ? schedule.Generate(node.NodeIndex, state, steps, DisableCactus, ignoreFacing, siblings)
                : CollisionMap.HasApples
                    ? PlayerNode.GetNeighborCandidates<AppleMap>(state, CollisionMap, steps, DisableCactus, ignoreFacing, Physics, grid: siblings)
                    : PlayerNode.GetNeighborCandidates<StaticMap>(state, CollisionMap, steps, DisableCactus, ignoreFacing, Physics, grid: siblings, suppressNudges: SetupOnly);
            for (int i = 0; i < count; i++)
            {
                ref readonly var next = ref steps[i];
                uint mask = schedule?.ArrivalMask(i) ?? 1;
                if (mask == 0 || !visits.Add(next.State)) continue;
                int id = links.Add(node.NodeIndex, next.Input);
                schedule?.Store(id, mask);
                int x = next.State.X, row = next.State.RoundedY;
                int pixel = PixelIndex(x, row);
                if (CollectHeatMap && (pixelInfo[pixel] & 0xffff0000u) != 0xffff0000u)
                    pixelInfo[pixel] += CounterStep;
                bool nudge = (next.Input & (Input.NudgeLeft | Input.NudgeRight)) != 0;
                queue.Push(new SearchNode(next.State, id), cost + 1 + (nudge ? (uint)NudgePenalty : 0),
                    GoalDistance[x, row], weight);
                if (visits.Count >= limit) break;
            }
        }

        SearchElapsed = Stopwatch.GetElapsedTime(startTime);
        if (!success)
            Strat = visits.Count >= limit || BudgetReached
                ? "State limit reached. The search is incomplete." : "No route found in either pass.";
        VisualizeSearch.CountStates(queue, ExtractCounts());
        VisualizeSearch.HeuristicMap(GoalDistance);
        VisitedPlaneCount = visits.Sets.Sum(set => set.AllocatedPlaneCount);
        VisitedBitmapBytes = visits.Sets.Sum(set => set.BitmapBytes);
        VisitedOverflowCount = visits.Sets.Sum(set => set.OverflowCount);
        CapturePathStorage(links);
        return new SearchResult(Strat, success ? Macro : "", success, visits.Count);
    }
}
