using System.Numerics;

namespace Jump_Bruteforcer;

/// <summary>
/// Improve an already verified Auto route at fixed duration. A local search may use
/// approximate keys to suggest an edit. Only an exact replay can commit that edit.
/// </summary>
internal sealed class RouteRefiner
{
    private const Input Arrows = Input.Left | Input.Right;
    private const Input Vertical = Input.Jump | Input.Release;
    private readonly int count, prefix;
    private readonly Input[] inputs, trial;
    private readonly CollisionMap map;
    private readonly (int x, int y) goal;
    private readonly PhysicsMode mode, other;
    private readonly State[] path, alternate, next, nextAlt;
    private readonly bool[]? both;
    private readonly bool keepAlternate, valid, preserveGoalX;
    private readonly CancellationToken token;
    private int limit;
    internal int Steps { get; private set; }

    internal RouteRefiner(List<Input> source, State root, State otherRoot, CollisionMap map,
        (int x, int y) goal, PhysicsMode mode, int prefix, CancellationToken token, bool preserveGoalX = false)
    {
        this.map = map;
        this.goal = goal;
        this.mode = mode;
        this.prefix = prefix;
        this.preserveGoalX = preserveGoalX;
        this.token = token;
        token.ThrowIfCancellationRequested();
        count = source.Count;
        inputs = source.ToArray();
        trial = source.ToArray();
        other = mode == PhysicsMode.Double ? PhysicsMode.Float32 : PhysicsMode.Double;
        path = new State[count + 1];
        alternate = new State[count + 1];
        next = new State[count + 1];
        nextAlt = new State[count + 1];
        path[0] = root;
        alternate[0] = otherRoot;
        limit = int.MaxValue;
        valid = Trace(0, count, mode, path, path) == count && map.ReachesGoal(path[count], goal);
        keepAlternate = Trace(0, count, other, alternate, alternate) == count && map.ReachesGoal(alternate[count], goal);
        if (valid && map.HasApples && root.AppleTick < AppleClock.Period)
        {
            // Apple phases differ only in lethality. Preserve every phase
            // that was safe at each frame, hence every valid starting tick.
            both = new bool[count];
            for (int i = 0; i < count; i++) both[i] = SurvivesBoth(path[i], inputs[i]);
        }
    }

    private bool SurvivesBoth(State s, Input action)
    {
        Steps++;
        byte tick = AppleClock.IsB(s.AppleTick) ? AppleClock.FixedA : AppleClock.FixedB;
        return Player.Update(s with { AppleTick = tick }, action, map, mode).HasValue;
    }

    // [start,end) is the edited interval. A different fractional Y can
    // matter hundreds of frames later. Rejoin only on full state equality.
    private int Trace(int start, int end, PhysicsMode physics, State[] reference, State[] trace)
    {
        State s = trace[start] = reference[start];
        for (int i = start; i < count; i++)
        {
            if ((Steps++ & 511) == 0) token.ThrowIfCancellationRequested();
            if (Steps > limit || Player.Update(s, trial[i], map, physics) is not State step ||
                !Player.IsAlive(step) || (i + 1 < count && map.OnWarp(step))) return -1;
            s = trace[i + 1] = step;
            if (i + 1 >= end && s == reference[i + 1]) return i + 1;
        }
        State last = reference[count];
        if (map.OnWarp(last)) return map.SameWarp(last, s) ? count : -1;
        if (map.OnWarp(s) || !map.ReachesGoal(s, goal)) return -1;
        if (preserveGoalX && Math.Abs(s.X - goal.x) > Math.Abs(last.X - goal.x)) return -1;
        if (last.VSpeed == 0 && (s.VSpeed != 0 || last.X != s.X ||
            ((s.Flags ^ last.Flags) & ~Bools.FacingRight) != 0)) return -1;
        return count;
    }

    private bool TryEdit(int start, int end)
    {
        int a = Trace(start, end, mode, path, next);
        if (a >= 0 && KeepsAppleTiming(start, a))
        {
            int b = keepAlternate ? Trace(start, end, other, alternate, nextAlt) : 0;
            if (b >= 0)
            {
                Array.Copy(next, start + 1, path, start + 1, a - start);
                if (keepAlternate) Array.Copy(nextAlt, start + 1, alternate, start + 1, b - start);
                if (revisit != null)
                {
                    int left = Math.Max(prefix, start - 36);
                    Array.Fill(revisit, sweep, left, Math.Min(count, end + 36) - left);
                    Rewrites++;
                }
                Array.Copy(trial, start, inputs, start, end - start);
                return true;
            }
        }
        Array.Copy(inputs, start, trial, start, end - start);
        return false;
    }

    private bool KeepsAppleTiming(int start, int end)
    {
        if (both == null) return true;
        for (int i = start; i < end; i++)
            if (both[i] && !SurvivesBoth(next[i], trial[i])) return false;
        return true;
    }

    private int[]? revisit;
    private int sweep;
    internal int Revisits => sweep;
    private int Rewrites { get; set; }

    // A dense cluster can straddle a boundary on the first scan. Stagger
    // the next window and only expand around recent edits or such clusters.
    internal List<Input> Revisit(int units, int rounds)
    {
        token.ThrowIfCancellationRequested();
        if (!valid || count - prefix < 4 || units <= 0) return new(inputs);
        revisit = new int[count];
        limit = Steps + units;
        for (int i = 0; i < rounds && Steps < limit; i++)
        {
            int saved = Rewrites;
            sweep++;
            if (i == 0) SearchWindows(Channels.Vertical, 36, 16, 6);
            else if (i == 1) SearchWindows(Channels.Vertical, 28, 22, 0);
            else if (i == 2) SearchWindows(Channels.Vertical, 60, 32, 0);
            else SearchWindows(Channels.Vertical, 30, 16, 11);
            if (Rewrites == saved && i >= 2) break;
        }
        return new(inputs);
    }

    internal List<Input> Compact(int units)
    {
        if (!valid || units <= 0) return new(inputs);
        limit = Steps + units;
        revisit = new int[count];
        sweep = 1;
        SearchWindows(Channels.Vertical, 24, 18, 6);
        if (Rewrites > 0 && Steps < limit)
        {
            sweep++;
            SearchWindows(Channels.Vertical, 36, 16, 0);
        }
        return new(inputs);
    }

    internal List<Input> Run()
    {
        if (!valid || prefix >= count) return new(inputs);
        // Deterministic simulation allowances, independent of CPU speed and
        // the main A* budget. Reserve work for the last, joint pass.
        int length = count - prefix;
        limit = Steps + (int)Math.Min(1_050_000L, 800L * length);
        for (int jumps = 3; jumps >= 1 && Steps < limit; jumps--)
            ReplaceJumps(jumps, jumps == 2 ? 6 : 10);
        limit += (int)Math.Min(720_000L, 540L * length);
        SearchWindows(Channels.Vertical, 60, 32, 0);
        SearchWindows(Channels.Vertical, 60, 20, 20);
        SearchWindows(Channels.Horizontal, 40, 12, 0);
        SearchWindows(Channels.Both, 28, 16, 0);
        SearchWindows(Channels.Both, 24, 22, 9);
        token.ThrowIfCancellationRequested();
        return new(inputs);
    }

    private static int Change(Input a, Input b) => BitOperations.PopCount((uint)((a ^ b) & Arrows));
    private static int Events(Input action) => BitOperations.PopCount((uint)(action & Vertical));

    private int NextJump(int index)
    {
        int i = index + 1;
        while (i < count && (inputs[i] & Input.Jump) == 0) i++;
        return i;
    }

    // Try a walk, a single press, then a press and one release. Horizontal
    // keys remain intact. No edit moves inputs across the alignment handoff.
    private void ReplaceJumps(int jumps, int slack)
    {
        for (int i = count - 1; i >= prefix && Steps < limit; i--)
        {
            if ((inputs[i] & Input.Jump) == 0) continue;
            int end = NextJump(i);
            for (int j = 1; j < jumps && end < count && end - i < 38; j++) end = NextJump(end);
            if (end - i > 120) continue;
            int cost = 0;
            for (int j = i; j < end; j++) cost += Events(inputs[j]);
            if (Attempt(-1, -1)) continue;
            int first = i;
            while (first > Math.Max(prefix, i - slack) && (inputs[first - 1] & Vertical) == 0) first--;
            bool found = false;
            for (int actions = 1; actions <= 2 && actions < cost && !found; actions++)
            {
                for (int offset = 0; offset <= 2 * slack && !found && Steps < limit; offset++)
                {
                    // Search outwards from the original press, preferring small changes.
                    int press = i + ((offset & 1) == 0 ? -offset / 2 : (offset + 1) / 2);
                    if (press < first || press >= end) continue;
                    if (actions == 1) found = Attempt(press, -1);
                    else
                        for (int release = press; release < Math.Min(end, press + 23) && !found && Steps < limit; release++)
                            found = Attempt(press, release);
                }
            }

            bool Attempt(int press, int release)
            {
                int start = press < 0 ? i : Math.Min(i, press);
                for (int j = start; j < end; j++) trial[j] &= ~Vertical;
                if (press >= 0) trial[press] |= Input.Jump;
                if (release >= 0) trial[release] |= Input.Release;
                return TryEdit(start, end);
            }
        }
    }

    private enum Channels { Vertical, Horizontal, Both }

    private readonly record struct Branch(State State, int Parent, Input Action, int Cost,
        int Horizontal, int Taps, bool Changed, int Rank) : IComparable<Branch>
    {
        public int CompareTo(Branch other) => Rank.CompareTo(other.Rank);
    }

    // Start with the original path at each overlapping window. Keep a small
    // beam of alternatives close to that path. No full-map queue is opened.
    private void SearchWindows(Channels channels, int size, int width, int offset)
    {
        if (Steps >= limit || count - offset <= prefix) return;
        bool vertical = channels == Channels.Vertical;
        int choices = vertical ? 4 : channels == Channels.Horizontal ? 3 : 12;
        var parents = new Branch[width];
        var children = new Branch[width * choices];
        var links = new (int Parent, Input Action)[size * width];
        var slots = new Dictionary<(int X, int Y, int V, Bools Flags, Input Direction), int>();
        for (int end = count - offset; end > prefix + 2 && Steps < limit;)
        {
            int start = Math.Max(prefix, end - size);
            if (vertical && start > prefix)
            {
                int first = start;
                int bound = start + (size >= 36 ? 16 : size / 3);
                while (first < bound && (inputs[first] & Input.Jump) == 0) first++;
                if (first < bound) start = Math.Max(start, first - 3);
            }
            Input before = start == 0 ? Input.Neutral : inputs[start - 1];
            bool prior = start > 1 && Change(inputs[start - 2], before) != 0;
            var original = Measure(inputs, start, end, before, prior);
            if ((revisit == null || revisit[start] >= sweep - 1 || revisit[end - 1] >= sweep - 1 ||
                sweep <= 3 && original.Actions - original.Arrows >= 2 * sweep + 1) &&
                (vertical ? original.Actions - original.Arrows >= 3 : original.Arrows > 2 || original.Taps > 0))
                Solve();
            if (start == prefix) break;
            end = start + (vertical ? Math.Min(12, size / 3) : size / 3);

            void Solve()
            {
                int live = 1;
                parents[0] = new(path[start], 0, before, 0, 0, 0, prior, 0);
                for (int i = start; i < end; i++)
                {
                    var target = path[i + 1];
                    slots.Clear();
                    int used = 0;
                    token.ThrowIfCancellationRequested();
                    for (int p = 0; p < live; p++)
                    {
                        var b = parents[p];
                        for (int a = 0; a < choices; a++)
                        {
                            Input action = channels switch
                            {
                                Channels.Vertical => (inputs[i] & Arrows) | (Input)(a << 2),
                                Channels.Horizontal => (inputs[i] & Vertical) | (Input)a,
                                _ => (Input)((a % 3) | ((a / 3) << 2))
                            };
                            int delta = Change(b.Action, action);
                            int h = b.Horizontal + delta;
                            int cost = b.Cost + delta + Events(action);
                            int taps = b.Taps + (i >= 2 && b.Changed && delta != 0 ? 1 : 0);
                            if (h > original.Arrows || taps > original.Taps || cost > original.Actions) continue;
                            if (Steps >= limit) return;
                            Steps++;
                            if (Player.Update(b.State, action, map, mode) is not State s ||
                                !Player.IsAlive(s) || (i + 1 < count && map.OnWarp(s))) continue;
                            int dx = Math.Abs(s.X - target.X);
                            double dy = Math.Abs(s.Y - target.Y);
                            if (dx > (vertical ? 6 : 18) || dy > 26) continue;
                            // Ranking only guides pruning. Measure both seams and
                            // check the complete input sequence before accepting.
                            int rank = cost * 72 + h * 24 + taps * 45 + dx * 9 +
                                (int)(dy * (vertical ? 5 : 9) + Math.Abs(s.VSpeed - target.VSpeed) * 13);
                            if (((s.Flags ^ target.Flags) & Bools.CanDJump) != 0) rank += 16;
                            var key = (s.X, (int)(s.Y * 0.65), (int)Math.Round(s.VSpeed * 1.25),
                                map.HasVines ? s.Flags : s.Flags & ~Bools.FacingRight, action & Arrows);
                            if (slots.TryGetValue(key, out int slot))
                            {
                                if (children[slot].Rank <= rank) continue;
                            }
                            else slots.Add(key, slot = used++);
                            children[slot] = new(s, p, action, cost, h, taps, delta != 0, rank);
                        }
                    }
                    if (used == 0) return;
                    Array.Sort(children, 0, used);
                    live = Math.Min(width, used);
                    Array.Copy(children, parents, live);
                    for (int j = 0; j < live; j++)
                        links[(i - start) * width + j] = (parents[j].Parent, parents[j].Action);
                }
                for (int j = 0; j < live && Steps < limit; j++)
                {
                    int p = j;
                    for (int i = end - 1; i >= start; i--)
                        (p, trial[i]) = links[(i - start) * width + p];
                    var score = Measure(trial, start, end, before, prior);
                    if (score.Actions <= original.Actions && score.Arrows <= original.Arrows &&
                        score.Taps <= original.Taps && score.Extra <= original.Extra &&
                        (score.Actions < original.Actions || score.Taps < original.Taps && score.Runs <= original.Runs))
                    {
                        if (TryEdit(start, end)) return;
                    }
                    else Array.Copy(inputs, start, trial, start, end - start);
                }
            }
        }
    }

    // A direction change at end belongs to this edit, as do single-frame
    // runs on both sides. A release may refer to a press outside the window.
    private (int Actions, int Arrows, int Taps, int Runs, int Extra) Measure(
        Input[] route, int start, int end, Input previous, bool changed)
    {
        int arrows = 0, events = 0, taps = 0, runs = 0, extra = 0;
        bool held = false;
        for (int i = start - 1; i >= 0; i--)
        {
            if ((route[i] & Vertical) == 0) continue;
            held = (route[i] & Vertical) == Input.Jump;
            break;
        }
        for (int i = start; i < Math.Min(count, end + 2); i++)
        {
            int delta = Change(previous, route[i]);
            if (delta != 0 && changed && i >= 2) taps++;
            changed = delta != 0;
            previous = route[i];
            if (i <= end)
            {
                arrows += delta;
                if (changed) runs++;
            }
            if (i >= end) continue;
            events += Events(route[i]);
            if ((route[i] & Input.Jump) != 0) held = true;
            if ((route[i] & Input.Release) != 0)
            {
                if (!held) extra++;
                held = false;
            }
        }
        for (int i = end; i < count; i++)
        {
            if ((route[i] & Vertical) == 0) continue;
            if (!held && (route[i] & Vertical) == Input.Release) extra++;
            break;
        }
        return (events + arrows, arrows, taps, runs, extra);
    }
}
