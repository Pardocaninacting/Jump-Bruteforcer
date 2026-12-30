namespace Jump_Bruteforcer;

// Extra work on an already solved route. Each accepted change marks a
// neighborhood for the next pass. No additional map search is performed.
internal sealed partial class RouteShortener
{
    internal readonly record struct ExtraResult(List<Input> Inputs, int Steps, int Passes, bool Changed);

    // Measure work in simulated frames, not elapsed milliseconds. Fast
    // searches pay less, and running under a debugger yields the same macro.
    internal static ExtraResult Repeat(List<Input> original, State root, State alternateRoot,
        CollisionMap map, (int x, int y) goal, PhysicsMode mode, int prefix, int visited,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Preserve the alignment setup and the launch input itself.
        int locked = prefix > 0 ? prefix + 1 : 0;
        int length = original.Count - locked;
        if (length < 4 || original.Count == 0) return new(original, 0, 0, false);
        var initial = Measure(original.ToArray(), original.Count);
        if (initial.Actions < 3) return new(original, 0, 0, false);
        // Editor setup and any final full replays are outside this work limit.
        int cap = (int)Math.Min(900_000L, Math.Min(1000L * length, 16L * length + visited / 9));
        int iterations = length < 72 ? 1 : 4;
        var vertical = new RouteRefiner(original, root, alternateRoot, map, goal, mode, locked, token, true);
        var result = vertical.Revisit(cap * 2 / 5, iterations);
        int steps = vertical.Steps, passes = vertical.Revisits;
        // A short window can free a cluster of jumps which the larger
        // windows must preserve. Compare the two legal edits from the
        // same starting trajectory before changing the duration.
        if (length >= 72 && initial.Extra >= 4 && initial.Extra * 40 >= length && steps < cap / 2)
        {
            var second = new RouteRefiner(original, root, alternateRoot, map, goal, mode, locked, token, true);
            var compact = second.Compact(Math.Min(120 * length, cap / 2 - steps));
            steps += second.Steps;
            passes += second.Revisits;
            if (InputSimplifier.Measure(compact).CompareTo(InputSimplifier.Measure(result)) < 0)
                result = compact;
        }
        if (steps < cap)
        {
            var trim = new RouteShortener(result, root, alternateRoot, map, goal, mode, prefix, token);
            result = trim.Adapt(cap - steps, iterations, length >= 72);
            steps += trim.Steps;
            passes += trim.Passes;
        }
        var final = Measure(result.ToArray(), result.Count);
        if (result.Count > original.Count || final.Actions > initial.Actions ||
            final.Extra > initial.Extra || final.Taps > initial.Taps ||
            final.KeyTaps > initial.KeyTaps || final.Reversals > initial.Reversals ||
            final.Horizontal > initial.Horizontal ||
            result.Count == original.Count && final.Actions == initial.Actions)
            return new(original, steps, passes, false);
        return new(result, steps, passes, true);
    }

    private int Passes { get; set; }
    private int Edits { get; set; }
    private int[]? changedAt;

    private void Touch(int start, int join, int cut)
    {
        Edits++;
        if (cut > 0) Array.Copy(changedAt!, join + cut, changedAt!, join, count - join);
        int l = Math.Max(first, start - 40);
        Array.Fill(changedAt!, Passes, l, Math.Min(count, join + 40) - l);
    }

    private bool Active(int i) => changedAt![i] >= Passes - 1;

    private List<Input> Adapt(int units, int rounds, bool longer)
    {
        token.ThrowIfCancellationRequested();
        if (!valid || first + 1 >= count || units <= 0) return new(moves);
        changedAt = new int[count];
        score = Measure(moves, count);
        int last = Steps + units;
        for (int pass = 1; pass <= rounds && Steps < last; pass++)
        {
            Passes = pass;
            int before = Edits;
            int allow = last - Steps;
            // Reserve most of the remaining work for joint edits. The
            // larger beam is worthwhile only on longer, busier routes.
            budget = Steps + allow / 4;
            ThinJumps();
            ThinArrows();
            Split(36, 12);
            MergeJumps();
            budget = last;
            if (longer)
            {
                Advance(10, 38, 20, 11, pass * 6);
                if (Steps < budget && (Edits > before || score.Extra >= 4))
                    Advance(24, 56, 29, 14, 0);
            }
            if (Edits == before) break;
        }
        token.ThrowIfCancellationRequested();
        return moves.Take(count).ToList();
    }

    // Work from the front: the primary beam walks backwards and can
    // run out of work before reaching a noisy launch sequence.
    private void MergeJumps()
    {
        for (int i = first; i < count && Steps < budget; i++)
        {
            if ((moves[i] & Input.Jump) == 0 || !Active(i)) continue;
            int end = i, cost = 0;
            while (end < count && end - i < 48)
            {
                if (end > i && (moves[end] & Input.Jump) != 0) break;
                cost += VerticalEvents(moves[end++]);
            }
            if (cost < 3) continue;
            int early = i;
            while (early > Math.Max(first, i - 6) && (moves[early - 1] & Vertical) == 0) early--;
            bool changed = Replace(-1, -1);
            for (int p = 0; p < 13 && !changed && Steps < budget; p++)
            {
                int press = i + ((p & 1) == 0 ? -p / 2 : (p + 1) / 2);
                if (press < early || press >= end) continue;
                if (Replace(press, -1)) break;
                for (int r = press; r < Math.Min(end, press + 15) && Steps < budget; r++)
                    if (Replace(press, r)) { changed = true; break; }
            }
            bool Replace(int press, int release)
            {
                int start = press < 0 ? i : Math.Min(i, press);
                for (int f = start; f < end; f++) trial[f] = moves[f] & Arrows;
                if (press >= 0) trial[press] |= Input.Jump;
                if (release >= 0) trial[release] |= Input.Release;
                return TryEdit(start, end, 0);
            }
        }
    }

    private void ThinJumps()
    {
        for (int i = first; i < count && Steps < budget; i++)
        {
            Input key = moves[i] & Vertical;
            if (key == 0 || !Active(i)) continue;
            trial[i] = moves[i] & Arrows;
            if (TryEdit(i, i + 1, 0)) continue;
            if (key == Vertical)
            {
                trial[i] = moves[i] & ~Input.Release;
                if (TryEdit(i, i + 1, 0)) continue;
                trial[i] = moves[i] & ~Input.Jump;
                if (TryEdit(i, i + 1, 0)) continue;
            }
            if ((key & Input.Jump) == 0) continue;
            int end = i + 1, cost = VerticalEvents(key);
            while (end < count && end - i < 30 && (moves[end] & Input.Jump) == 0)
                cost += VerticalEvents(moves[end++]);
            if (cost < 2) continue;
            while (end > i + 1 && (moves[end - 1] & Vertical) == 0) end--;
            if (end == i + 1) continue;
            if (Rewrite(-1, -1) || Rewrite(i, -1)) continue;
            if (cost >= 3)
            {
                for (int r = 0; r < Math.Min(12, end - i) && Steps < budget; r++)
                    if (Rewrite(i, i + r)) break;
            }

            bool Rewrite(int press, int release)
            {
                for (int j = i; j < end; j++) trial[j] = moves[j] & Arrows;
                if (press >= 0) trial[press] |= Input.Jump;
                if (release >= 0) trial[release] |= Input.Release;
                return TryEdit(i, end, 0);
            }
        }
    }

    private void ThinArrows()
    {
        for (int i = first; i < count && Steps < budget; i++)
        {
            if (i > first && ((moves[i - 1] ^ moves[i]) & Arrows) == 0 || !Active(i)) continue;
            var previous = i == 0 ? Input.Neutral : moves[i - 1] & Arrows;
            int runs = 0, dx = 0;
            for (int j = i; j < count && j - i < 50 && Steps < budget; j++)
            {
                var key = moves[j] & Arrows;
                dx += key == Input.Right ? 1 : key == Input.Left ? -1 : 0;
                if (j + 1 < count && (moves[j + 1] & Arrows) == key) continue;
                int end = j + 1;
                var after = end < count ? moves[end] & Arrows : Input.Neutral;
                if (++runs > 4) break;
                if (Try(previous, i, end) || after != previous && Try(after, i, end)) break;
                if (runs < 2) continue;
                int len = Math.Abs(dx);
                var walk = dx > 0 ? Input.Right : Input.Left;
                if (Try(walk, i, i + len) || len > 0 && Try(walk, end - len, end)) break;

                bool Try(Input direction, int from, int to)
                {
                    for (int f = i; f < end; f++)
                        trial[f] = (moves[f] & Vertical) | (f >= from && f < to ? direction : 0);
                    return TryEdit(i, end, 0);
                }
            }
        }
    }
}
