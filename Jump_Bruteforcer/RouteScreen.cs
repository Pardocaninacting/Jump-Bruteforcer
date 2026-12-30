namespace Jump_Bruteforcer;

internal sealed partial class RouteShortener
{
    internal enum ScreenResult { Try, Unmodelled, Time, Turn, Phase, SameClimb, Flight, Landing, Ascent, Descent }
    internal readonly record struct Assessment(int Start, int Departure, int Return,
        int Whole, int Local, int Landing, int PhaseMask, int PhaseSteps, ScreenResult Result, int Flight, int Reference);
    private const int BridgeRadius = 9;
    private PlatformReach? platforms;
    private readonly List<Assessment> checks = new(2);
    internal IReadOnlyList<Assessment> Checks => checks;
    internal int SkippedForTime { get; private set; }
    internal int SkippedForTurn { get; private set; }
    internal int SkippedForPhase { get; private set; }
    internal int SkippedForFlight { get; private set; }
    internal int SkippedForLanding { get; private set; }
    internal int SkippedForAscent { get; private set; }
    internal int SkippedForDescent { get; private set; }
    internal int Skipped => SkippedForTime + SkippedForTurn + SkippedForPhase + SkippedForFlight + SkippedForLanding + SkippedForAscent + SkippedForDescent;

    private ScreenResult Screen(int start, Fold fold, bool checkFlight, bool checkVines, bool checkDescent)
    {
        int end = fold.Return;
        State s = path[start], t = path[end];
        int flight = -1, reference = -1;
        int whole = -1, local = -1, landing = -1, mask = 0, phaseSteps = -1;
        ScreenResult Record(ScreenResult result)
        {
            checks.Add(new(start, fold.Departure, end, whole, local, landing, mask, phaseSteps, result, flight, reference));
            switch (result)
            {
                case ScreenResult.Descent: SkippedForDescent++; break;
                case ScreenResult.Ascent: SkippedForAscent++; break;
                case ScreenResult.Flight: SkippedForFlight++; break;
                case ScreenResult.Landing: SkippedForLanding++; break;
                case ScreenResult.Time: SkippedForTime++; break;
                case ScreenResult.Turn: SkippedForTurn++; break;
                case ScreenResult.SameClimb:
                case ScreenResult.Phase: SkippedForPhase++; break;
            }
            return result;
        }

        if (map.HasVines && (!checkVines || s.VineSpeed is not (0 or -3 or 3 or -15 or 15)))
            return Record(ScreenResult.Unmodelled);
        platforms ??= new PlatformReach(map, token);
        if (!platforms.Supported || ((s.Flags | t.Flags) &
            (Bools.ParentInvertedGravity | Bools.InvertedGravity)) != 0)
            return Record(ScreenResult.Unmodelled);

        // Sanity check the relaxation against the known route. A failure to
        // account for the old bridge invalidates the estimate, not the route.
        int span = end - start;
        whole = platforms.Steps(s, t, BridgeRadius);
        if (whole > span) return Record(ScreenResult.Unmodelled);
        int available = span - MinSaving;
        if (whole > available) return Record(ScreenResult.Time);

        // The original detector calls an excursion of MinReach a long turn.
        // Prefer shortcuts that remove it. A smaller time gain around a
        // still-long turn may be missed, so the user can bypass this screen.
        int left = Math.Min(s.X, Math.Min(path[fold.Departure].X, t.X)) - MinReach + 1;
        int right = Math.Max(s.X, Math.Max(path[fold.Departure].X, t.X)) + MinReach - 1;
        local = platforms.Steps(s, t, BridgeRadius, left, right);
        if (local > available) return Record(ScreenResult.Turn);

        // The next ranked pair may simply end a few steps after the same
        // climb. Only group it when the departure and the kept prefix match
        // and the intervening walk or hop stays over the same clear ledge
        // without changing XA. Do not group a transfer to a different shelf.
        if (checks.Count > 0 && checks[^1] is { Result: ScreenResult.Phase } prior &&
            prior.Departure == fold.Departure && prior.Start == start && prior.Landing <= end)
        {
            State shelf = path[prior.Landing];
            bool same = t.RoundedY == shelf.RoundedY;
            for (int i = prior.Landing; same && i <= end; i++)
            {
                State at = path[i];
                same = at.RoundedY <= shelf.RoundedY && at.X % CellWidth == shelf.X % CellWidth &&
                    OnSameLedge(shelf.X, at.X, shelf.RoundedY);
                for (int row = at.RoundedY; same && row < shelf.RoundedY; row++)
                    same = (map.Collision[at.X, row] & (CollisionType.Solid | CollisionType.Killer)) == 0;
            }
            if (same)
            {
                (landing, mask, phaseSteps) = (prior.Landing, prior.PhaseMask, prior.PhaseSteps);
                return Record(ScreenResult.SameClimb);
            }
        }

        // A round trip to the same ledge may be supplying XA for the next
        // ascent. Keep searching if the phase can be obtained nearby, if a
        // different phase can fly the same jump, or if evidence is missing.
        if (!map.HasApples && map.Platforms.Count == 0 && s.X % CellWidth != t.X % CellWidth &&
            s.RoundedY == t.RoundedY && OnSameLedge(s.X, t.X, t.RoundedY))
        {
            (mask, landing) = FlightPhases(end);
            if (mask != 0 && (mask & (1 << (s.X % CellWidth))) == 0)
            {
                // Do not borrow a wall above the destination of the climb
                // as a source of alignment for starting that very climb.
                phaseSteps = platforms.Steps(s, t, BridgeRadius, left, right,
                    mask, path[landing].RoundedY + 1);
                if (phaseSteps > available) return Record(ScreenResult.Phase);
            }
        }
        if (checkFlight)
        {
            // FindFolds selected an actual launch. Jumping on contact may
            // restore the air jump and overwrite the incoming velocity in a
            // single frame. Do not compare those pre-jump flags directly.
            if (MovingPlatformContact(s, t, moves[end], path[end + 1], map, mode))
                return Record(ScreenResult.Landing);

            flight = platforms.Fly(s, t, BridgeRadius, left, right, available);
            if (flight < 0) return Record(ScreenResult.Unmodelled);
            bool separated = flight <= available && map.HasVines &&
                !platforms.CheckAscent(map, s, t, BridgeRadius, left, right).Possible;
            bool drop = checkDescent && flight <= available && !map.HasVines && !map.HasApples &&
                !map.JtoolPhysics && t.RoundedY > s.RoundedY;
            if (separated || drop)
            {
                // The original path is a counterexample to geometric
                // separation if it never left the proposed corridor.
                bool outside = false;
                for (int f = start; f <= end && !outside; f++)
                    outside = path[f].X < left || path[f].X > right;
                if (separated && !outside) return Record(ScreenResult.Unmodelled);
                drop = drop && outside && platforms.Descent(map, s, t, BridgeRadius, left, right).Result ==
                    PlatformReach.Passage.Separated;
            }
            if (flight > available || separated || drop)
            {
                // The speed and clearance estimates merge states. If even the
                // known path cannot get through, prefer the physical search.
                reference = platforms.Fly(s, t, 0, 0, Map.WIDTH - 1, span);
                if (reference < 0 || reference > span) return Record(ScreenResult.Unmodelled);
                if (drop) return Record(ScreenResult.Descent);
                return Record(separated ? ScreenResult.Ascent : ScreenResult.Flight);
            }
        }
        return Record(ScreenResult.Try);
    }

    // Plan(Nearby) currently requires VSpeed == 0 on this rounded row.
    // Jumping from the body of a one-way platform can be legal even when
    // there is no resting place here. This screen is only about that plan.
    internal static bool MovingPlatformContact(State start, State launch, Input input, State next,
        CollisionMap map, PhysicsMode mode)
    {
        if (launch.VSpeed == 0 || map.HasVines || map.Platforms.Count == 0 ||
            (input & Input.Jump) == 0 ||
            (Player.PrepareUpdateContext(launch, map).JumpCollision & CollisionType.Platform) == 0)
            return false;
        int row = launch.RoundedY;
        if (row <= 0 || row >= Map.HEIGHT - 1 ||
            (start.VSpeed == 0 && start.RoundedY == row && Math.Abs(start.X - launch.X) <= BridgeRadius))
            return false;

        // Require an observed takeoff that genuinely resets motion. Probe
        // states are never used as a replacement for a route or a search seed.
        State stopped = launch with { VSpeed = 0, Flags = launch.Flags & ~Bools.CanDJump };
        if (Player.Update(stopped, input, map, mode) != next ||
            Player.Update(stopped with { Flags = stopped.Flags | Bools.CanDJump }, input, map, mode) != next)
            return false;

        int lo = Math.Max(0, launch.X - BridgeRadius), hi = Math.Min(Map.WIDTH - 1, launch.X + BridgeRadius);
        for (int x = lo; x <= hi; x++)
        {
            // Include head contacts and nearby wall collisions. Keep the
            // planner in case they can produce a stationary bridge.
            if (((map.Collision[x, row + 1] | map.Collision[x, row - 1]) & CollisionType.Solid) != 0)
                return false;
        }
        foreach (var platform in map.Platforms)
            if (platform.bbox is not { } box ||
                (platform.Y - 9 == row && box.rect.Left <= hi && box.rect.Right >= lo))
                return false;
        return true;
    }

    private bool OnSameLedge(int a, int b, int row)
    {
        if ((uint)(row + 1) >= Map.HEIGHT || row < 0) return false;
        for (int x = Math.Min(a, b); x <= Math.Max(a, b); x++)
        {
            if ((map.Collision[x, row] & (CollisionType.Solid | CollisionType.Killer)) != 0 ||
                (map.Collision[x, row + 1] & CollisionType.Solid) == 0) return false;
        }
        return true;
    }

    // Hold the following jump's vertical schedule fixed, not its horizontal
    // inputs. Propagate a mask of originating phases at each exact X. With
    // vines and timed maps excluded, facing has no effect on future motion.
    // A zero mask is inconclusive. Never manufacture an input from this test.
    internal (int mask, int landing) FlightPhases(int start)
    {
        if (!valid || start < 0 || start >= count || map.HasApples || map.HasVines ||
            map.Platforms.Count != 0 || !Launch(start)) return (0, -1);
        State takeoff = path[start];
        int y = takeoff.RoundedY;
        if (!OnSameLedge(takeoff.X, takeoff.X, y)) return (0, -1);
        int landing = start + 1;
        while (landing <= count && landing <= start + MinSpan)
        {
            State at = path[landing];
            if (at.VSpeed >= 0 && OnSameLedge(at.X, at.X, at.RoundedY)) break;
            landing++;
        }
        if (landing > count || landing > start + MinSpan || path[landing].RoundedY >= y) return (0, -1);

        var current = new byte[Map.WIDTH];
        var nextMask = new byte[Map.WIDTH];
        int lo = Math.Max(0, takeoff.X - BridgeRadius), hi = Math.Min(Map.WIDTH - 1, takeoff.X + BridgeRadius);
        for (int x = lo; x <= hi; x++)
            if (OnSameLedge(x, takeoff.X, y)) current[x] = (byte)(1 << (x % CellWidth));

        for (int f = start; f < landing; f++)
        {
            token.ThrowIfCancellationRequested();
            Array.Clear(nextMask);
            int nextLo = Map.WIDTH, nextHi = -1;
            State required = path[f + 1];
            for (int x = lo; x <= hi; x++)
            {
                if (current[x] == 0) continue;
                State at = path[f] with { X = x };
                for (int dir = 0; dir < 3; dir++)
                {
                    Input input = (moves[f] & Vertical) | (Input)dir;
                    if (Player.Update(at, input, map, mode) is not State step || !Player.IsAlive(step) ||
                        step.Y != required.Y || step.VSpeed != required.VSpeed ||
                        ((step.Flags ^ required.Flags) & ~Bools.FacingRight) != 0 ||
                        (f + 1 < count && map.OnWarp(step))) continue;
                    nextMask[step.X] |= current[x];
                    nextLo = Math.Min(nextLo, step.X);
                    nextHi = Math.Max(nextHi, step.X);
                }
            }
            if (nextHi < nextLo) return (0, -1);
            (nextMask, current) = (current, nextMask);
            (lo, hi) = (nextLo, nextHi);
        }
        int phases = 0;
        for (int x = lo; x <= hi; x++)
            if (current[x] != 0 && OnSameLedge(path[landing].X, x, path[landing].RoundedY))
                phases |= current[x];
        return (phases & (1 << (takeoff.X % CellWidth))) != 0 ? (phases, landing) : (0, -1);
    }
}
