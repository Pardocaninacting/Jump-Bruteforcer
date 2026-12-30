namespace Jump_Bruteforcer;

// Work on the verified short route. Trying a different horizontal alignment
// is allowed here, but any movement that gets it must be part of the replay.
internal sealed partial class RouteShortener
{
    private const int MinSpan = 80, MaxSpan = 400, MinReach = 96;
    private const int CellWidth = PhysicsParams.WALKING_SPEED, CellHeight = 5;
    private const int Columns = (Map.WIDTH + CellWidth - 1) / CellWidth;
    private const int Rows = (Map.HEIGHT + CellHeight - 1) / CellHeight;
    private const int Unknown = int.MaxValue;
    private const int MinSaving = 20;
    private readonly record struct Fold(int Departure, int Return, int Rank);
    private readonly record struct Segment(List<Input> Inputs, State End);
    internal int DetourCandidates { get; private set; }
    internal int DetourAttempts { get; private set; }
    internal int DetourStates { get; private set; }
    internal int DetourStart { get; private set; }
    internal int DetourReturn { get; private set; }
    internal int DetourArrival { get; private set; }
    internal bool TailRebuilt { get; private set; }
    private int[] cells = [];
    private int[] distances = [];
    private int[] queue = [];
    private static int Cell(State s) => s.RoundedY / CellHeight * Columns + s.X / CellWidth;

    // A loose grid steers proposals. A cell is traversable if at least one
    // pixel is free. Never infer solvability from these optimistic distances.
    private void BuildCells()
    {
        cells = new int[Columns * Rows];
        distances = new int[cells.Length];
        queue = new int[cells.Length];
        for (int y = 0; y < Map.HEIGHT; y++)
        {
            if ((y & 31) == 0) token.ThrowIfCancellationRequested();
            int row = y / CellHeight * Columns;
            for (int x = 0; x < Map.WIDTH; x++)
                if ((map.Collision[x, y] & (CollisionType.Killer | CollisionType.Solid)) == 0)
                    cells[row + x / CellWidth] = Unknown;
        }
    }

    // One seed gives a distance to the return platform. For the suffix,
    // seed every original frame with its remaining duration. Moving away
    // from the old route costs two, so a new XA can follow nearby pixels
    // without needing to match any original state.
    private void Guide(int from, int to, int radius)
    {
        Array.Copy(cells, distances, cells.Length);
        PriorityQueue<int, int>? heap = from == to ? null : new();
        int head = 0, tail = 0;
        for (int frame = to; frame >= from; frame--)
        {
            int cell = Cell(path[frame]);
            int cost = 1 + to - frame;
            if (distances[cell] != 0 && distances[cell] <= cost) continue;
            distances[cell] = cost;
            if (heap == null) queue[tail++] = cell;
            else heap.Enqueue(cell, cost);
        }

        int iterations = 0;
        while (true)
        {
            if ((iterations++ & 1023) == 0) token.ThrowIfCancellationRequested();
            int at, cost;
            if (heap == null)
            {
                if (head == tail) break;
                at = queue[head++];
                cost = distances[at];
                if (cost > radius) break;
                cost++;
            }
            else
            {
                if (!heap.TryDequeue(out at, out cost)) break;
                if (distances[at] != cost) continue;
                cost += 2;
            }
            int x = at % Columns, y = at / Columns;
            for (int col = Math.Max(0, x - 1); col <= Math.Min(Columns - 1, x + 1); col++)
                for (int row = Math.Max(0, y - 1); row <= Math.Min(Rows - 1, y + 1); row++)
                {
                    int nextCell = row * Columns + col;
                    if (distances[nextCell] <= cost) continue;
                    distances[nextCell] = cost;
                    if (heap == null) queue[tail++] = nextCell;
                    else heap.Enqueue(nextCell, cost);
                }
        }
    }

    private bool Launch(int i)
    {
        if ((moves[i] & Input.Jump) == 0) return false;
        State s = path[i];
        if (s.VSpeed == 0 && (s.Flags & Bools.CanDJump) != 0) return true;
        // Include jumps taking off on contact, before the speed reaches zero.
        return (Player.PrepareUpdateContext(s, map).JumpCollision &
            (CollisionType.Solid | CollisionType.Platform)) != 0;
    }

    private List<Fold> FindFolds()
    {
        var folds = new List<Fold>();
        // Scan both directions symmetrically. Reuse a single reverse fill
        // for all plausible departure frames ending at the same launch.
        int fills = 0;
        for (int j = count - 1; j >= first + MinSpan && fills < 48; j--)
        {
            if ((j & 255) == 0) token.ThrowIfCancellationRequested();
            if (!Launch(j)) continue;
            State b = path[j];
            bool filled = false;
            int min = b.X, max = b.X;
            for (int i = j - 1; i >= Math.Max(first, j - MaxSpan); i--)
            {
                State a = path[i];
                min = Math.Min(min, a.X);
                max = Math.Max(max, a.X);
                int span = j - i, dx = Math.Abs(b.X - a.X);
                if (span < MinSpan || dx > 128 || Math.Abs(a.Y - b.Y) > 176 ||
                    Math.Max(Math.Min(a.X, b.X) - min, max - Math.Max(a.X, b.X)) < MinReach ||
                    !Launch(i)) continue;
                if (!filled)
                {
                    if (cells.Length == 0) BuildCells();
                    Guide(j, j, MaxSpan / 2);
                    fills++;
                    filled = true;
                }
                int distance = distances[Cell(a)];
                if (distance <= 0 || distance > 1 + span / 2) continue;
                int slack = span - (distance - 1);
                if (slack < 48) continue;
                folds.Add(new(i, j, slack - dx));
            }
        }
        folds.Sort((a, b) => (b.Rank, b.Return, b.Departure).CompareTo((a.Rank, a.Return, a.Departure)));
        return folds;
    }

    private int StartBefore(int departure)
    {
        // By the last grounded frame a usable landing fraction can be gone.
        // Give the preceding jump a chance to change the approach.
        for (int i = departure - 1; i >= Math.Max(first, departure - 50); i--)
            if ((moves[i] & Input.Jump) != 0) return i;
        return Math.Max(first, departure - 24);
    }

    internal List<Input> Replan(int limit, bool screen = true, bool checkFlight = true, bool checkVines = true, bool checkDescent = true)
    {
        token.ThrowIfCancellationRequested();
        if (!valid || count - first <= MinSpan || limit <= 0) return moves.ToList();
        score = Measure(moves, count);
        var choices = FindFolds();
        DetourCandidates = choices.Count;
        int lastStart = -1, lastReturn = -1;
        foreach (var fold in choices)
        {
            if (DetourStates >= limit || DetourAttempts + Skipped >= 2) break;
            int start = StartBefore(fold.Departure);
            int end = fold.Return;
            if (start == lastStart && Math.Abs(lastReturn - end) < 12) continue;
            (lastStart, lastReturn) = (start, end);
            if (screen && Screen(start, fold, checkFlight, checkVines, checkDescent) is not (ScreenResult.Try or ScreenResult.Unmodelled))
                continue;
            DetourAttempts++;
            int allowance = Math.Min(limit - DetourStates, Math.Max(1, limit / 3));
            Guide(end, end, MaxSpan + 50);
            Segment? bridge = Plan(path[start], path[end], end - start - MinSaving, allowance, Destination.Nearby);
            if (bridge == null) continue;
            int arrival = start + bridge.Value.Inputs.Count;
            var candidate = moves.Take(start).Concat(bridge.Value.Inputs).ToList();
            var joined = candidate.Concat(moves.Skip(end).Take(count - end)).ToList();
            bool accepted = Polish(joined, start);
            if (!accepted && DetourStates < limit)
            {
                // A faster turn can leave us on a different horizontal phase.
                // Look for a physical way back to the next launch's X. Never
                // set the position, velocity or phase directly.
                State resume = bridge.Value.End;
                int anchor = end;
                if (resume.X % CellWidth != path[end].X % CellWidth)
                {
                    int nextLaunch = end + 1;
                    while (nextLaunch < count && nextLaunch <= end + MaxSpan && !Launch(nextLaunch)) nextLaunch++;
                    if (nextLaunch < count && nextLaunch <= end + MaxSpan)
                    {
                        Guide(nextLaunch, nextLaunch, MaxSpan);
                        int maxLength = Math.Min(count - arrival - MinSaving, nextLaunch - end + 30);
                        var align = Plan(resume, path[nextLaunch], maxLength,
                            Math.Min(limit - DetourStates, Math.Max(1, limit / 3)), Destination.ExactX);
                        if (align is Segment correction)
                        {
                            anchor = nextLaunch;
                            resume = correction.End;
                            candidate.AddRange(correction.Inputs);
                            accepted = Polish(candidate.Concat(moves.Skip(anchor).Take(count - anchor)).ToList(), start);
                        }
                    }
                }
                if (!accepted && DetourStates < limit)
                {
                    Guide(anchor, count, 0);
                    int remaining = count - candidate.Count - MinSaving;
                    var tail = Plan(resume, finish, Math.Min(remaining, count - anchor + 26),
                        limit - DetourStates, Destination.Goal);
                    if (tail is Segment ending)
                    {
                        candidate.AddRange(ending.Inputs);
                        TailRebuilt = accepted = Polish(candidate, start);
                    }
                }
            }
            if (!accepted) continue;
            DetourStart = start;
            DetourReturn = end;
            DetourArrival = arrival;
            break;
        }
        token.ThrowIfCancellationRequested();
        return moves.Take(count).ToList();
    }

    private enum Destination { Nearby, ExactX, Goal }

    private Segment? Plan(State origin, State target, int maxFrames, int allowance, Destination destination)
    {
        var open = new BucketQueue();
        var links = new PathLinkStore();
        links.ReserveRootSentinel();
        var seen = new HashSet<ulong>(Math.Min(100_000, allowance));
        var grid = new StateGrid(4, 4);
        var neighbors = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        bool ignoreFacing = !map.HasVines;
        open.Push(new(origin, 0), 0, 1, 1);
        int expanded = 0;
        while (open.TryPop(out var node, out var cost))
        {
            if ((expanded++ & 1023) == 0) token.ThrowIfCancellationRequested();
            State s = node.State;
            if (destination == Destination.Goal ? Finish(s, target) :
                Math.Abs(s.X - target.X) <= (destination == Destination.ExactX ? 0 : BridgeRadius) && s.RoundedY == target.RoundedY && s.VSpeed == 0 && !map.OnWarp(s))
                return new Segment(SearchOutput.GetInputs(node.NodeIndex, links), s);
            if (cost >= maxFrames || map.OnWarp(s)) continue;
            int n = map.HasApples ?
                PlayerNode.GetNeighborCandidates<AppleMap>(s, map, neighbors, false, ignoreFacing, mode, grid: grid, suppressNudges: true) :
                PlayerNode.GetNeighborCandidates<StaticMap>(s, map, neighbors, false, ignoreFacing, mode, grid: grid, suppressNudges: true);
            for (int i = 0; i < n; i++)
            {
                ref readonly var item = ref neighbors[i];
                // Search proposals at coarse resolution, always keeping the
                // actual X, clock, velocity and full-precision coordinates.
                if (!seen.Add(item.Key)) continue;
                DetourStates++;
                if (seen.Count >= allowance) return null;
                int distance = distances[Cell(item.State)];
                if (distance is 0 or Unknown) continue;
                if (destination == Destination.ExactX && item.State.X % CellWidth == target.X % CellWidth)
                    distance = Math.Max(1, distance - 12);
                int link = links.Add(node.NodeIndex, item.Input);
                open.Push(new(item.State, link), cost + 1, (uint)distance, 3);
            }
        }
        return null;
    }

    private bool Polish(List<Input> route, int start)
    {
        if (route.Count == 0 || route.Count > count - MinSaving) return false;
        route.CopyTo(trial);
        if (!Trace(start, route.Count, count - route.Count, path, next, mode, finish)) return false;
        var simpler = InputSimplifier.Simplify(route, path[0], map, goal, mode, start, token);
        var refined = new RouteRefiner(simpler, path[0], alternate[0], map, goal, mode, start, token,
            preserveGoalX: true).Run();
        var result = new RouteShortener(refined, path[0], alternate[0], map, goal, mode, start, token).Run();
        // A prefix, a bridge and a suffix are merely proposals. The original
        // checks for key actions, alternate precision, clock and exit still
        // apply to the whole candidate and fall back to the solved route.
        if (result.Count > count - MinSaving || !result.Take(start).SequenceEqual(moves.Take(start))) return false;
        result.CopyTo(trial);
        return TryEdit(start, result.Count, count - result.Count) || EaseTurns(result, start);
    }

    // A shortcut may add immediate left-right reversals while cutting many
    // frames. First turn opposing steps into a pause. At a wall it can also
    // be worth spending a few of the saved frames to separate the presses.
    private bool EaseTurns(List<Input> route, int start)
    {
        Score current = Measure(route.ToArray(), route.Count);
        if (current.Reversals <= score.Reversals) return false;
        int tries = 0;
        for (int round = 0; round < 6 && current.Reversals > score.Reversals; round++)
        {
            bool changed = false;
            for (int pass = 0; pass <= 1 && !changed; pass++)
                for (int i = route.Count - 1; i > start && !changed; i--)
                {
                    if (((route[i - 1] ^ route[i]) & Arrows) != Arrows) continue;
                    for (int len = 2; len <= 8 && !changed; len++)
                    {
                        if (tries >= 512) return false;
                        if (pass == 1)
                        {
                            if (route.Count + len > count - MinSaving) break;
                            var candidate = new List<Input>(route);
                            candidate.InsertRange(i, Enumerable.Repeat(Input.Neutral, len));
                            changed = Accept(candidate);
                            continue;
                        }
                        for (int left = 0; left <= len && !changed; left++)
                        {
                            int at = i - left;
                            if (at < start || at + len > route.Count) continue;
                            var candidate = new List<Input>(route);
                            for (int j = at; j < at + len; j++) candidate[j] &= ~Arrows;
                            changed = Accept(candidate);
                        }
                    }
                }
            if (!changed) return false;
        }
        route.CopyTo(trial);
        return TryEdit(start, route.Count, count - route.Count);

        bool Accept(List<Input> suggestion)
        {
            token.ThrowIfCancellationRequested();
            if (++tries > 512) return false;
            suggestion.CopyTo(trial);
            var updated = Measure(trial, suggestion.Count);
            if (updated.Reversals >= current.Reversals || updated.KeyTaps > current.KeyTaps ||
                updated.Taps > current.Taps || updated.Horizontal > current.Horizontal ||
                updated.Actions > current.Actions || updated.Extra > current.Extra) return false;
            int cut = count - suggestion.Count;
            if (!Trace(start, suggestion.Count, cut, path, next, mode, finish)) return false;
            if (checkOther && !Trace(start, suggestion.Count, cut, alternate, nextAlt, other, finishAlt)) return false;
            if (timed && (SafeStarts(next, start, suggestion.Count, cut) & protectedTicks) != protectedTicks) return false;
            current = updated;
            route = suggestion;
            return true;
        }
    }
}
