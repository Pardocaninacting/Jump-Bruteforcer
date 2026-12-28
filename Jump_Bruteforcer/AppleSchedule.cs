namespace Jump_Bruteforcer;

/// <summary>
/// Multi-state retry only. Each path link owns a set of reachable ticks. Waiting
/// is allowed only if a real neutral frame preserves the player on both sprites.
/// A phase changes survival, never the motion of a surviving input.
/// </summary>
internal sealed class AppleSchedule
{
    private const int Period = AppleClock.Period, Hold = AppleClock.Hold;
    private const uint A = (1u << Hold) - 1, B = A << Hold, All = A | B;
    private const int PageBits = 18, PageSize = 1 << PageBits;
    private readonly List<uint[]> masks = new();
    private readonly uint[] open = new uint[Map.WIDTH * Map.MaskHeight];
    private readonly NeighborCandidate[] alternate = new NeighborCandidate[PlayerNode.MaxNeighborCount];
    private readonly uint[] allowed = new uint[PlayerNode.MaxNeighborCount];
    private readonly CollisionMap map;
    private readonly PhysicsMode physics;
    private readonly Action blocked;
    private bool checkOther;
    private uint departures;

    internal AppleSchedule(CollisionMap map, PhysicsMode physics, byte initialTick)
    {
        this.map = map;
        this.physics = physics;
        blocked = () => checkOther = true;
        Store(0, 1u << initialTick);
        for (int y = 0; y < Map.MaskHeight; y++)
        for (int x = 0; x < Map.WIDTH; x++)
            open[y * Map.WIDTH + x] =
                ((map.GetCollisionTypes(x, y, false, 0) & CollisionType.Killer) == 0 ? A : 0) |
                ((map.GetCollisionTypes(x, y, false, Hold) & CollisionType.Killer) == 0 ? B : 0);
    }

    internal void Store(int id, uint mask)
    {
        int page = id >> PageBits;
        if (page == masks.Count) masks.Add(new uint[PageSize]);
        masks[page][id & (PageSize - 1)] = mask;
    }

    private bool CanWait(State state)
    {
        if (state.VSpeed != 0 || state.VineInput != 0) return false;
        var a = state with { AppleTick = 0 };
        return Player.Update(a, Input.Neutral, map, physics) == (a with { AppleTick = 1 }) &&
            Player.Update(a with { AppleTick = Hold }, Input.Neutral, map, physics) == (a with { AppleTick = Hold + 1 });
    }

    internal uint ArrivalMask(int index)
    {
        uint mask = departures & allowed[index];
        return ((mask << 1) & All) | (mask >> (Period - 1));
    }

    internal int Generate(int id, State state, NeighborCandidate[] steps, bool noCactus, bool ignoreFacing, StateGrid grid = default)
    {
        departures = masks[id >> PageBits][id & (PageSize - 1)];
        if (departures != All && CanWait(state)) departures = All;
        checkOther = false;
        int count = PlayerNode.GetNeighborCandidates<AppleMap>(state with { AppleTick = 0 },
            map, steps, noCactus, ignoreFacing, physics, onAppleBlock: blocked, grid: grid);
        for (int i = 0; i < count; i++)
        {
            var child = steps[i].State;
            int row = (int)Math.Round(child.Y + ((child.Flags & Bools.ParentInvertedGravity) != 0 ? map.InvertedOffset : 0));
            allowed[i] = open[row * Map.WIDTH + child.X];
        }
        if (!checkOther || (departures & B) == 0) return count;

        // A-only collisions can hide additional legal actions on sprite B.
        int other = PlayerNode.GetNeighborCandidates<AppleMap>(state with { AppleTick = Hold },
            map, alternate, noCactus, ignoreFacing, physics, grid: grid);
        int original = count;
        for (int i = 0; i < other; i++)
        {
            int j = 0;
            while (j < original && steps[j].Input != alternate[i].Input) j++;
            if (j < original) continue;
            steps[count] = alternate[i];
            allowed[count++] = B;
        }
        return count;
    }

    // Minimize inserted neutral frames for this path. Replay both sprites here
    // so no inferred mask can fabricate a successful sequence.
    internal bool TrySchedule(State start, List<Input> path, CancellationToken token, out List<Input> inputs)
    {
        const int unreachable = int.MaxValue / 2;
        var cost = Enumerable.Repeat(unreachable, Period).ToArray();
        var next = new int[Period];
        var delay = new byte[path.Count, Period];
        inputs = new List<Input>(path.Count);
        cost[start.AppleTick] = 0;
        var state = start;
        for (int i = 0; i < path.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var a = Player.Update(state with { AppleTick = 0 }, path[i], map, physics);
            var b = Player.Update(state with { AppleTick = Hold }, path[i], map, physics);
            if (a.HasValue && b.HasValue && a.Value != (b.Value with { AppleTick = 1 })) return false;
            int choices = CanWait(state) ? Period : 1;
            Array.Fill(next, unreachable);
            for (int t = 0; t < Period; t++)
            {
                if (cost[t] == unreachable) continue;
                for (int k = 0; k < choices; k++)
                {
                    int use = (t + k) % Period, arrival = (use + 1) % Period;
                    if (!(use < Hold ? a : b).HasValue || next[arrival] <= cost[t] + k) continue;
                    next[arrival] = cost[t] + k;
                    delay[i, arrival] = (byte)k;
                }
            }
            if (next.Min() == unreachable) return false;
            (cost, next) = (next, cost);
            state = (a ?? b)!.Value;
        }

        int tick = Array.IndexOf(cost, cost.Min());
        for (int i = path.Count - 1; i >= 0; i--)
        {
            int wait = delay[i, tick];
            inputs.Add(path[i]);
            for (int j = 0; j < wait; j++) inputs.Add(Input.Neutral);
            tick = (tick + Period - 1 - wait) % Period;
        }
        inputs.Reverse();
        return tick == start.AppleTick;
    }
}
