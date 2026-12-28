using static Jump_Bruteforcer.PhysicsParams;

namespace Jump_Bruteforcer.Precision;

internal sealed record LaunchPlan(State State, List<Input> Prefix);

/// <summary>
/// Optional straight-flight probe. It proposes a height, never a solution.
/// Require a unique furthest landing, a legal prefix and an exact hand-off.
/// </summary>
internal static class LaunchAlignment
{
    private const int Scale = 32768; // binary32 lattice within [256, 512)
    private const int BandLimit = 1_000_000;
    private const PhysicsMode Mode = PhysicsMode.Float32;

    internal static LaunchPlan? Find(CollisionMap map, State start, int goalX, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (start.VSpeed != 0 || start.X == goalX || map.HasVines) return null;
        State ready = start;
        var prefix = new List<Input>();
        while (true)
        {
            var next = Player.Update(ready, Input.Neutral, map, Mode);
            if (next is State wait && (wait with { AppleTick = ready.AppleTick }) == ready) break;
            if (next is not State s || !Player.IsAlive(s) || s.X != start.X || prefix.Count >= 16) return null;
            prefix.Add(Input.Neutral);
            ready = s;
        }

        int row = ready.RoundedY;
        if (row is < 256 or >= 511 || ready.Flags != start.Flags ||
            map.PossibleCollisions(start.X, row) != CollisionType.None ||
            map.PossibleCollisions(start.X, row + 1) != CollisionType.Solid) return null;

        if (ProbeHeight(map, ready, goalX, token) is not float target) return null;
        if (ready.Y != target)
        {
            AlignmentResult? result;
            try
            {
                result = AlignmentSolver.Solve(map, start.X, (float)ready.Y, target, cancellation: token);
            }
            catch (ArgumentException) // The column contains an unsupported mechanic.
            {
                return null;
            }
            if (result == null) return null;
            prefix.AddRange(result.Inputs);
        }
        if (prefix.Count == 0) return null;
        State actual = start;
        foreach (Input input in prefix)
        {
            if (Player.Update(actual, input, map, Mode) is not State next || !Player.IsAlive(next)) return null;
            actual = next;
        }
        return actual == (start with { Y = target, AppleTick = actual.AppleTick }) ? new(actual, prefix) : null;
    }

    internal static float? ProbeHeight(CollisionMap map, State ready, int goalX, CancellationToken token)
    {
        // Check stability with the same collision rollback as the route search.
        int row = ready.RoundedY;
        int first = -1, last = -1;
        for (int k = row * Scale; k < row * Scale + Scale / 2; k++)
        {
            if ((k & 1023) == 0) token.ThrowIfCancellationRequested();
            State candidate = ready with { Y = k / (double)Scale };
            if (Player.Update(candidate, Input.Neutral, map, Mode) is not State wait ||
                (wait with { AppleTick = candidate.AppleTick }) != candidate) continue;
            if (first < 0) first = k;
            else if (last + 1 != k) return null;
            last = k;
        }
        if (first < 0) return null;
        return FindUniqueHeight(map, ready.X, goalX, first, last, token) / (float)Scale;
    }

    private static int? FindUniqueHeight(CollisionMap map, int startX, int goalX, int first, int last, CancellationToken token)
    {
        int direction = Math.Sign(goalX - startX);
        int best = 0, bands = 0;
        int? height = null;
        bool incomplete = false;
        // Round-to-even commutes with shifts by an even number of ULPs.
        // Keep the two parities separate, including at an exact half pixel.
        for (int lo = first; lo <= Math.Min(first + 1, last); lo++)
            Scan(startX, lo, last - ((last - lo) & 1), 0, 0, true, 0);
        return incomplete ? null : height;

        void Scan(int x, int lo, int hi, int shift, float speed, bool air, int cuts)
        {
            int nx = x + direction * WALKING_SPEED;
            if (incomplete || direction * (goalX - x) <= 0 || (uint)nx >= Map.WIDTH) return;
            if (++bands > BandLimit) { incomplete = true; return; }
            if ((bands & 1023) == 0) token.ThrowIfCancellationRequested();
            bool initial = x == startX;
            for (int jump = initial ? 1 : 0; jump <= (air ? 1 : 0); jump++)
            {
                float launch = jump == 1 ? (float)(initial ? SJUMP_VSPEED : DJUMP_VSPEED)
                    : Math.Clamp(speed, -(float)MAX_VSPEED, (float)MAX_VSPEED);
                for (int release = 0; release <= (cuts < 3 && launch < 0 ? 1 : 0); release++)
                {
                    float v = (release == 1 ? (float)(launch * RELEASE_MULTIPLIER) : launch) + (float)GRAVITY;
                    float low = lo / (float)Scale + v, high = hi / (float)Scale + v;
                    if (low < 256 || high >= 512) continue;
                    int delta = (int)(low * Scale) - lo;
                    if ((int)(high * Scale) != hi + delta) { incomplete = true; return; }

                    for (int a = lo + delta, b; a <= hi + delta; a = b + 2)
                    {
                        int row = (int)Math.Round(a / (double)Scale);
                        b = Math.Min(hi + delta, row * Scale + Scale / 2 - (row & 1));
                        b -= (b - a) & 1;
                        var mask = map.Collision[nx, row];
                        if ((mask & CollisionType.Killer) != 0) continue;
                        if ((mask & CollisionType.Warp) != 0 || ((mask & CollisionType.Solid) != 0 && v > 0))
                        {
                            int distance = Math.Abs(nx - startX);
                            int origin = a - shift - delta;
                            if (distance > best) { best = distance; height = origin; }
                            if (distance == best && (a != b || height != origin)) height = null;
                        }
                        else if (mask == CollisionType.None)
                            Scan(nx, a, b, shift + delta, v, air && (initial || jump == 0), cuts + release);
                    }
                }
            }
        }
    }
}
