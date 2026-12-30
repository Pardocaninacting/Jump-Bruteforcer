namespace Jump_Bruteforcer;

/// <summary>
/// Try shorter input sequences after fixed-length refinement. Local search is
/// approximate, but every accepted edit must still pass the original physics.
/// </summary>
internal sealed partial class RouteShortener
{
    private const Input Arrows = Input.Left | Input.Right;
    private const Input Vertical = Input.Jump | Input.Release;
    private readonly Input[] moves, trial;
    private readonly State[] path, alternate, next, nextAlt;
    private readonly CollisionMap map;
    private readonly PhysicsMode mode, other;
    private readonly (int x, int y) goal;
    private readonly int first;
    private readonly CancellationToken token;
    private readonly bool timed, checkOther, valid;
    private readonly uint protectedTicks;
    private readonly State finish, finishAlt;
    private Score score;
    private int count;
    private int budget = int.MaxValue;
    internal int Steps { get; private set; }
    internal int Cuts { get; private set; }

    internal RouteShortener(List<Input> source, State root, State otherRoot, CollisionMap map,
        (int x, int y) goal, PhysicsMode mode, int prefix, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        this.map = map;
        this.goal = goal;
        this.mode = mode;
        this.token = token;
        other = mode == PhysicsMode.Double ? PhysicsMode.Float32 : PhysicsMode.Double;
        count = source.Count;
        // Alignment metadata includes the first jump after the setup.
        first = prefix > 0 ? prefix + 1 : 0;
        moves = source.ToArray();
        trial = new Input[count];
        path = new State[count + 1];
        alternate = new State[count + 1];
        next = new State[count + 1];
        nextAlt = new State[count + 1];
        path[0] = root;
        alternate[0] = otherRoot;
        timed = map.HasApples && root.AppleTick < AppleClock.Period;
        valid = Original(path, mode) && !source.Skip(first).Any(i => (i & ~(Arrows | Vertical)) != 0);
        if (!valid) return;
        finish = path[count];
        checkOther = Original(alternate, other);
        finishAlt = alternate[count];
        if (timed) protectedTicks = SafeStarts(path, 0, 0, 0);
    }

    private bool Original(State[] states, PhysicsMode physics)
    {
        for (int i = 0; i < count; i++)
        {
            if ((Steps++ & 511) == 0) token.ThrowIfCancellationRequested();
            if (Player.Update(states[i], moves[i], map, physics) is not State s || !Player.IsAlive(s) ||
                i + 1 < count && map.OnWarp(s)) return false;
            states[i + 1] = s;
        }
        return map.ReachesGoal(states[count], goal);
    }

    // Each bit identifies a start tick. A splice moves the entire suffix in
    // time, even when its geometry is identical. Recheck its shifted phases.
    private static readonly uint[] PhaseB = Enumerable.Range(0, AppleClock.Period)
        .Select(f => Enumerable.Range(0, AppleClock.Period).Aggregate(0u, (mask, tick) =>
            AppleClock.IsB(AppleClock.At(tick, f)) ? mask | 1u << tick : mask)).ToArray();

    private uint SafeStarts(State[] trace, int start, int join, int cut)
    {
        uint mask = (1u << AppleClock.Period) - 1;
        for (int i = start; i < count - cut; i++)
        {
            var s = trace[i];
            bool isB = AppleClock.IsB(s.AppleTick);
            var tick = isB ? AppleClock.FixedA : AppleClock.FixedB;
            uint b = PhaseB[i % AppleClock.Period];
            uint opposite = isB ? ~b : b;
            if ((opposite & mask) == 0) continue;
            if (Steps >= budget) return 0;
            if ((Steps++ & 511) == 0) token.ThrowIfCancellationRequested();
            if (!Player.Update(s with { AppleTick = tick }, i < join ? trial[i] : moves[i + cut], map, mode).HasValue)
                mask &= ~opposite;
        }
        return mask;
    }

    private bool Finish(State s, State reference)
    {
        if (map.OnWarp(reference)) return map.SameWarp(reference, s);
        if (map.OnWarp(s) || !map.ReachesGoal(s, goal) || Math.Abs(s.X - goal.x) > Math.Abs(reference.X - goal.x)) return false;
        return reference.VSpeed != 0 || s.VSpeed == 0 && s.X == reference.X &&
            ((s.Flags ^ reference.Flags) & ~Bools.FacingRight) == 0;
    }

    // New input [start, join) resumes at old input join + cut. Only identical
    // states, including exact Y, speed, flags and tick, allow cached replay.
    private bool Trace(int start, int join, int cut, State[] old, State[] trace, PhysicsMode physics, State end)
    {
        State s = trace[start] = old[start];
        for (int i = start; i < count - cut; i++)
        {
            if (Steps >= budget) return false;
            if ((Steps++ & 511) == 0) token.ThrowIfCancellationRequested();
            if (Player.Update(s, i < join ? trial[i] : moves[i + cut], map, physics) is not State t ||
                !Player.IsAlive(t) || i + 1 < count - cut && map.OnWarp(t)) return false;
            s = trace[i + 1] = t;
            if (i + 1 >= join && s == old[i + 1 + cut])
            {
                Array.Copy(old, i + 1 + cut, trace, i + 1, count - cut - i);
                return true;
            }
        }
        return Finish(s, end);
    }

    private readonly record struct Score(int Actions, int Extra, int Taps, int KeyTaps, int Reversals, int Horizontal);

    // Nudges are confined to the immutable prefix. Count singles only when
    // both neighbors exist, matching the per-route comparison metric.
    private static Score Measure(Input[] a, int length)
    {
        int h = 0, events = 0, repeats = 0, taps = 0, keys = 0, reversals = 0;
        bool held = false, changed = false;
        Input last = 0;
        for (int i = 0; i < length; i++)
        {
            Input step = a[i];
            int delta = System.Numerics.BitOperations.PopCount((uint)((last ^ step) & Arrows));
            if (changed && delta != 0 && i >= 2)
            {
                taps++;
                if ((last & Arrows) != 0) keys++;
            }
            if (delta == 2) reversals++;
            changed = delta != 0;
            last = step;
            h += delta;
            if ((step & Input.Jump) != 0)
            {
                events++;
                held = true;
            }
            if ((step & Input.Release) != 0)
            {
                events++;
                if (!held) repeats++;
                held = false;
            }
        }
        return new(h + events, repeats, taps, keys, reversals, h);
    }

    private bool TryEdit(int start, int join, int cut)
    {
        if (start < first || count - cut <= 0 || count - cut < first || Steps >= budget ||
            cut < 0 || cut == 0 && changedAt == null) return false;
        if (!Trace(start, join, cut, path, next, mode, finish)) return false;
        Array.Copy(moves, trial, start);
        Array.Copy(moves, join + cut, trial, join, count - join - cut);
        var newScore = Measure(trial, count - cut);
        if (newScore.Actions > score.Actions || cut == 0 && newScore.Actions == score.Actions ||
            newScore.Extra > score.Extra ||
            newScore.Taps > score.Taps || newScore.KeyTaps > score.KeyTaps ||
            newScore.Reversals > score.Reversals || newScore.Horizontal > score.Horizontal) return false;
        if (checkOther && !Trace(start, join, cut, alternate, nextAlt, other, finishAlt)) return false;
        if (timed && (SafeStarts(next, start, join, cut) & protectedTicks) != protectedTicks) return false;
        if (scanningFloors && !AcceptReturn(start, count-cut)) return false;
        count -= cut;
        Array.Copy(next, start, path, start, count - start + 1);
        if (checkOther) Array.Copy(nextAlt, start, alternate, start, count - start + 1);
        Array.Copy(trial, moves, count);
        score = newScore;
        if (changedAt != null) Touch(start, join, cut);
        if (cut > 0) Cuts++;
        return true;
    }

    // Remove equal durations from the two input tracks. Their cut points
    // can differ, e.g. walk sooner while still waiting to release a jump.
    private void Split(int window, int max)
    {
        for (int i = count - 1; i >= first && Steps < budget; i--)
        {
            if (i >= count || changedAt != null && !Active(i)) continue;
            for (int cut = Math.Min(max, count - i); cut > 0 && Steps < budget; cut--)
            {
                if (i + cut < count && ((moves[i] ^ moves[i + cut]) & Arrows) == 0) continue;
                if (path[i].X != path[i + cut].X) continue;
                if (TryEdit(i, i, cut)) break;
                bool changed = false;
                for (int r = 1; r <= window && Steps < budget; r++)
                {
                    int j = i - r;
                    if (j >= first && ((moves[j] ^ moves[j + cut]) & Vertical) != 0)
                    {
                        for (int k = j; k < i; k++) trial[k] = (moves[k] & Arrows) | (moves[k + cut] & Vertical);
                        if (TryEdit(j, i, cut)) { changed = true; break; }
                    }
                    j = i + r;
                    if (j + cut <= count && ((moves[j - 1] ^ moves[j - 1 + cut]) & Vertical) != 0)
                    {
                        for (int k = i; k < j; k++) trial[k] = (moves[k + cut] & Arrows) | (moves[k] & Vertical);
                        if (TryEdit(i, j, cut)) { changed = true; break; }
                    }
                }
                if (changed) break;
            }
        }
    }

    private static int VerticalEvents(Input act) => System.Numerics.BitOperations.PopCount((uint)(act & Vertical));

    private static readonly Input[] Actions =
        (from jump in new[] { Input.Neutral, Input.Jump, Input.Release, Vertical }
         from direction in new[] { Input.Neutral, Input.Left, Input.Right }
         select direction | jump).ToArray();

    private readonly record struct Node(State State, int Parent, Input Input, int Cost, int Horizontal, int Rank) : IComparable<Node>
    {
        public int CompareTo(Node b) => Rank.CompareTo(b.Rank);
    }

    private static int ArrowChanges(Input a, Input b) => System.Numerics.BitOperations.PopCount((uint)((a ^ b) & Arrows));

    // Follow several nearby positions on the old trajectory. The beam
    // proposes a join ahead of the current frame. TryEdit replays the rest.
    private void Advance(int width, int size, int interval, int maxGain, int offset)
    {
        var kids = new Node[width * Actions.Length];
        var parents = new Node[width];
        var links = new (int, Input)[width * size];
        var slots = new Dictionary<(int, int, int, Bools, Input), int>();
        for (int start = Math.Max(first, count - interval - offset); start >= first && Steps < budget; start = Math.Max(first, start - interval))
        {
            int lastFrame = Math.Min(start + size + maxGain, count);
            if (start < count - 1 && (changedAt == null || Active(start) &&
                Math.Abs(path[lastFrame].X - path[start].X) < (lastFrame - start) * 3)) Solve(start);
            if (start == first) break;
        }
        void Solve(int start)
        {
            Input prior = start > 0 ? moves[start - 1] : 0;
            int current = 1;
            parents[0] = new(path[start], 0, prior, 0, 0, 0);
            int seen = start, h = 0, v = 0;
            for (int f = 0; f < size && start + f + 1 < count && Steps < budget; f++)
            {
                token.ThrowIfCancellationRequested();
                int i = start + f + 1;
                int end = Math.Min(i + maxGain, count);
                while (seen < end)
                {
                    h += ArrowChanges(seen == start ? prior : moves[seen - 1], moves[seen]);
                    v += VerticalEvents(moves[seen++]);
                }
                slots.Clear();
                int used = 0;
                for (int p = 0; p < current; p++)
                {
                    var b = parents[p];
                    for (int a = 0; a < Actions.Length && Steps < budget; a++)
                    {
                        Input action = Actions[a];
                        if (changedAt != null && (action & Vertical) == Input.Release &&
                            (b.State.Flags & Bools.InvertedGravity) == 0 && b.State.VSpeed >= 0) continue;
                        int dh = ArrowChanges(b.Input, action), cost = b.Cost + VerticalEvents(action) + dh, arrow = b.Horizontal + dh;
                        if (arrow > h + 1 || cost > v + h + 1) continue;
                        Steps++;
                        if (Player.Update(b.State, action, map, mode) is not State s || !Player.IsAlive(s)) continue;
                        if (map.ReachesGoal(s, goal))
                        {
                            if (Finish(s, finish) && Join(p, action, count)) return;
                            if (map.OnWarp(s)) continue;
                        }
                        int best = int.MaxValue;
                        for (int j = end; j >= i; j--)
                        {
                            ref readonly var t = ref path[j];
                            int dx = Math.Abs(s.X - t.X);
                            // The corridor and rank prune proposals only. Neither
                            // the proximity test nor the coarse key accepts an edit.
                            if (dx > 17) continue;
                            double dy = Math.Abs(s.Y - t.Y);
                            if (dy > 32) continue;
                            double dv = Math.Abs(s.VSpeed - t.VSpeed);
                            if (j > i && dx == 0 && dy < 1.5 && (dv < 0.65 || j < count && (moves[j] & Input.Jump) != 0))
                            {
                                if (Join(p, action, j)) return;
                            }
                            int dist = dx * 8 + (int)(dy * 4 + dv * 9) - (j - i) * 14;
                            if (((s.Flags ^ t.Flags) & Bools.CanDJump) != 0) dist += 9;
                            if (dist < best) best = dist;
                        }
                        if (best == int.MaxValue) continue;
                        int rank = best + cost * 14 + arrow * 8;
                        var key = (s.X, (int)Math.Round(s.Y * .75), (int)Math.Round(s.VSpeed), s.Flags & ~Bools.FacingRight, action & Arrows);
                        if (slots.TryGetValue(key, out int k))
                        {
                            if (kids[k].Rank <= rank) continue;
                        }
                        else slots.Add(key, k = used++);
                        kids[k] = new(s, p, action, cost, arrow, rank);
                    }
                }
                if (used == 0) return;
                Array.Sort(kids, 0, used);
                current = Math.Min(width, used);
                Array.Copy(kids, parents, current);
                for (int j = 0; j < current; j++) links[f * width + j] = (parents[j].Parent, parents[j].Input);
                bool Join(int p, Input action, int j)
                {
                    trial[i - 1] = action;
                    for (int k = f - 1; k >= 0; k--) (p, trial[start + k]) = links[k * width + p];
                    return TryEdit(start, i, j - i);
                }
            }
        }
    }

    internal List<Input> Run()
    {
        token.ThrowIfCancellationRequested();
        if (!valid || first >= count - 1) return new(moves);
        score = Measure(moves, count);
        // Bound extra physics calls per editable frame, with a hard ceiling
        // for long maps. A budget stop retains only completed edits.
        budget = Steps + (int)Math.Min(1_400_000L, 1200L * (count - first));
        Split(window: 36, max: 12);
        Advance(width: 24, size: 56, interval: 29, maxGain: 14, offset: 0);
        Advance(width: 19, size: 30, interval: 13, maxGain: 8, offset: 4);
        Split(window: 36, max: 12);
        token.ThrowIfCancellationRequested();
        return moves.Take(count).ToList();
    }
}
