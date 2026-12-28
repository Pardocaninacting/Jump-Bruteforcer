namespace Jump_Bruteforcer;

/// <summary>Refine a single solution without reopening the map search or adding frames.</summary>
internal static class InputSimplifier
{
    private const Input Arrows = Input.Left | Input.Right;
    private const Input Horizontal = Arrows | Input.NudgeLeft | Input.NudgeRight;
    // Anchor long routes periodically so memory depends on a short stretch of
    // movement, even on an open map. A stretch must reconnect to the next one.
    private const int Window = 128;

    // Count actual key actions. A reversal releases one arrow and presses the
    // other. Jump and release are events, so holding an arrow through either
    // does not split the horizontal run. Prefer idle to holding an unused key.
    internal readonly record struct Effort(int Actions, int HorizontalRuns, int Runs, int Held)
        : IComparable<Effort>
    {
        public Effort Append(Input previous, Input input, bool first)
        {
            int actions = System.Numerics.BitOperations.PopCount((uint)(((previous ^ input) & Arrows) | (input & ~Arrows)));
            return new(Actions + actions,
                HorizontalRuns + (first || ((previous ^ input) & Horizontal) != 0 ? 1 : 0),
                Runs + (first || previous != input ? 1 : 0),
                Held + ((input & Arrows) != 0 ? 1 : 0));
        }

        public int CompareTo(Effort other) =>
            (Actions, HorizontalRuns, Runs, Held).CompareTo((other.Actions, other.HorizontalRuns, other.Runs, other.Held));
    }

    internal static Effort Measure(IReadOnlyList<Input> inputs)
    {
        Effort score = default;
        for (int i = 0; i < inputs.Count; i++)
            score = score.Append(i == 0 ? Input.Neutral : inputs[i - 1], inputs[i], i == 0);
        return score;
    }

    private readonly record struct Arrival(State State, Input Input, Effort Score, int Link);

    // The two apple masks differ only in lethality. At a fixed frame, preserving
    // both phases whenever the original move survives both keeps every valid
    // starting tick without simulating 30 clocks at each DP transition.
    private static bool SurvivesOtherPhase(State state, Input input, CollisionMap map, PhysicsMode physics)
    {
        byte other = AppleClock.IsB(state.AppleTick) ? AppleClock.FixedA : AppleClock.FixedB;
        return Player.Update(state with { AppleTick = other }, input, map, physics).HasValue;
    }

    internal static List<Input> Simplify(List<Input> inputs, State root, CollisionMap map,
        (int x, int y) goal, PhysicsMode physics, int prefix, CancellationToken cancellation,
        IReadOnlySet<(int Depth, Input Mask)>? exclusions = null, bool exactEnd = false)
    {
        if (prefix >= inputs.Count) return inputs;
        var result = new List<Input>(inputs);
        var current = new List<Arrival>();
        var next = new List<Arrival>();
        var links = new List<PathLink>();
        var winners = new Dictionary<(int X, bool Facing, Input Direction, int VineSpeed), int>();
        State reference = root;
        bool timed = map.HasApples && root.AppleTick < AppleClock.Period;
        bool hasWarp = map.goalPixels.Count != 0;
        // The alignment hand-off is part of the result shown in the UI.
        for (int i = 0; i < prefix; i++)
        {
            if (Player.Update(reference, inputs[i], map, physics) is not State step) return inputs;
            reference = step;
        }

        for (int start = prefix; start < inputs.Count; start += Window)
        {
            int end = Math.Min(inputs.Count, start + Window);
            links.Clear();
            current.Clear();
            current.Add(new(reference, start == 0 ? Input.Neutral : result[start - 1], default, -1));
            for (int i = start; i < end; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                bool both = timed && SurvivesOtherPhase(reference, inputs[i], map, physics);
                if (Player.Update(reference, inputs[i], map, physics) is not State target) return inputs;
                reference = target;
                bool warpFinish = i == inputs.Count - 1 && hasWarp && map.OnWarp(target);
                next.Clear();
                winners.Clear();
                foreach (var parent in current)
                {
                    foreach (Input direction in PlayerNode.inputs)
                    {
                        Input input = (inputs[i] & ~Arrows) | direction;
                        if (Player.Update(parent.State, input, map, physics) is not State state || !Player.IsAlive(state))
                            continue;
                        // Fix the exact vertical trajectory and timing. Keeping the last
                        // arrow in the key is essential at walls, where idle and held
                        // reach the same pixel but have different continuation costs.
                        if (state.Y != target.Y || state.VSpeed != target.VSpeed ||
                            ((state.Flags ^ target.Flags) & ~Bools.FacingRight) != 0) continue;
                        if (both && !SurvivesOtherPhase(parent.State, input, map, physics)) continue;
                        if (warpFinish)
                        {
                            if (!map.SameWarp(target, state)) continue;
                        }
                        else
                        {
                            if (hasWarp && map.OnWarp(state)) continue;
                            if (i + 1 == end && (end == inputs.Count && !exactEnd
                                ? !map.ReachesGoal(state, goal)
                                : state.X != target.X || (map.HasVines &&
                                    (state.Flags != target.Flags || state.VineInput != target.VineInput || state.VineSpeed != target.VineSpeed)))) continue;
                        }

                        var key = (state.X, map.HasVines && (state.Flags & Bools.FacingRight) != 0, direction, state.VineSpeed);
                        var score = parent.Score.Append(parent.Input, input, i == 0);
                        if (winners.TryGetValue(key, out int index))
                        {
                            int link = next[index].Link;
                            if (score.CompareTo(next[index].Score) >= 0) continue;
                            links[link] = new(parent.Link, input);
                            next[index] = new(state, input, score, link);
                        }
                        else
                        {
                            winners.Add(key, next.Count);
                            next.Add(new(state, input, score, links.Count));
                            links.Add(new(parent.Link, input));
                        }
                    }
                }
                if (next.Count == 0) return inputs;
                (current, next) = (next, current);
            }
            int best = current.MinBy(a => a.Score).Link;
            for (int i = end - 1; i >= start; i--)
            {
                result[i] = links[best].Input;
                best = links[best].ParentIndex;
            }
        }

        if (!exactEnd) SimplifyVertical(result, root, map, physics, prefix, timed, cancellation, exclusions);
        return Measure(result).CompareTo(Measure(inputs)) < 0 ? result : inputs;
    }

    private static void SimplifyVertical(List<Input> inputs, State root, CollisionMap map,
        PhysicsMode physics, int prefix, bool timed, CancellationToken cancellation,
        IReadOnlySet<(int Depth, Input Mask)>? exclusions)
    {
        const Input vertical = Input.Jump | Input.Release;
        var path = new State[inputs.Count + 1];
        path[0] = root;
        for (int i = 0; i < inputs.Count; i++)
            path[i + 1] = Player.Update(path[i], inputs[i], map, physics)!.Value;
        bool warpFinish = map.OnWarp(path[^1]);
        for (int i = prefix; i < inputs.Count; i++)
        {
            if ((inputs[i] & vertical) == 0) continue;
            cancellation.ThrowIfCancellationRequested();
            // A superfluous hop on the destination platform can come with
            // several releases. Drop the whole tail together, never leaving
            // an orphan release or trading a standing finish for a fly-by.
            if (inputs.Count - i <= Window)
            {
                if (Replay(i, tail: true) == inputs.Count)
                {
                    ClearTail(i);
                    return;
                }
                // Delay a final jump into the warp. Pick the middle of the
                // widest valid interval, keeping alternative-route exclusions.
                if (warpFinish && inputs.Count - i <= 32 && (inputs[i] & Input.Jump) != 0)
                {
                    int best = -1, width = 0, run = 0;
                    for (int press = i; press < inputs.Count; press++)
                    {
                        bool allowed = exclusions?.Contains((press + 1, Input.Jump)) != true;
                        run = allowed && Replay(i, tail: true, press) == inputs.Count ? run + 1 : 0;
                        if (run <= width) continue;
                        width = run;
                        best = press - run / 2;
                    }
                    if (best >= 0)
                    {
                        ClearTail(i);
                        inputs[best] |= Input.Jump;
                        return;
                    }
                }
            }
            if ((inputs[i] & Input.Release) == 0) continue;
            int rejoined = Replay(i, tail: false);
            if (rejoined < 0) continue;
            inputs[i] &= ~Input.Release;
            // Start the next trial on the known path.
            i = rejoined - 1;
        }

        void ClearTail(int from)
        {
            for (int j = from; j < inputs.Count; j++) inputs[j] &= ~vertical;
        }

        int Replay(int from, bool tail, int press = -1)
        {
            State state = path[from];
            for (int j = from; j < Math.Min(inputs.Count, from + Window); j++)
            {
                Input input = tail ? inputs[j] & ~vertical : j == from ? inputs[j] & ~Input.Release : inputs[j];
                if (j == press) input |= Input.Jump;
                if (Player.Update(state, input, map, physics) is not State step || !Player.IsAlive(step)) return -1;
                if (map.OnWarp(step) && (j != inputs.Count - 1 || !warpFinish)) return -1;
                if (timed && !SurvivesOtherPhase(state, input, map, physics) &&
                    SurvivesOtherPhase(path[j], inputs[j], map, physics)) return -1;
                state = step;
                if (!tail && state == path[j + 1]) return j + 1;
            }
            if (!tail) return -1;
            State end = path[^1];
            if (warpFinish) return map.SameWarp(end, state) ? inputs.Count : -1;
            if (state == end) return inputs.Count;
            bool landed = end.VSpeed != 0 && state.VSpeed == 0 && state.X == end.X &&
                state.RoundedY == end.RoundedY && (state.Flags & Bools.CanDJump) != 0 &&
                (Player.PrepareUpdateContext(state, map).JumpCollision &
                    (CollisionType.Solid | CollisionType.Platform)) != 0;
            return landed ? inputs.Count : -1;
        }
    }
}
