namespace Jump_Bruteforcer.Precision;

/// <summary>A possible launch after the approach to a narrow passage. Geometry
/// can nominate a column, but the approach must supply its real arrival state.</summary>
internal sealed class LaunchApproach(int x, int row, float target)
{
    internal int X => x;
    internal int Row => row;
    internal float Target => target;
    internal LaunchPlan? Plan { get; private set; }

    // Reserve nudges for the settled approach. Avoid taking a ground jump
    // while crossing the lip either upwards or downwards, before landing.
    internal static int Filter(State state, NeighborCandidate[] neighbors, int count, CollisionMap map)
    {
        Input forbidden = Input.NudgeLeft | Input.NudgeRight;
        if (state.VSpeed != 0 && (map.GetCollisionTypes(state.X, state.Y + 1, false) & CollisionType.Solid) != 0)
            forbidden |= Input.Jump;
        int kept = 0;
        for (int i = 0; i < count; i++)
            if ((neighbors[i].Input & forbidden) == 0) neighbors[kept++] = neighbors[i];
        return kept;
    }

    internal static LaunchApproach? Locate(CollisionMap map, State start, int goalX, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (map.HasApples || map.HasVines || start.X == goalX ||
            (uint)start.X >= Map.WIDTH || (uint)goalX >= Map.WIDTH) return null;
        int direction = Math.Sign(goalX - start.X);
        int remaining = 32;
        var cells = map.Collision;
        // Work back from the goal. Look for an approach floor ending at a
        // killer and a narrow opening between two killers within a jump.
        for (int edge = goalX - direction; direction * (edge - start.X) > 0; edge -= direction)
        {
            token.ThrowIfCancellationRequested();
            for (int y = 256; y < 511; y++)
            {
                if ((cells[edge, y] & CollisionType.Killer) == 0 ||
                    !Floor(edge - direction, y) || !NarrowPassage(edge, y)) continue;
                for (int dx = 1; dx <= 32; dx++)
                {
                    int column = edge - direction * dx;
                    if ((uint)column >= Map.WIDTH || !Floor(column, y)) break;
                    if (column == start.X && y == start.RoundedY) continue;
                    if (remaining-- == 0) return null;
                    var sample = new State { X = column, Y = y, Flags = Bools.CanDJump | Bools.FacingRight };
                    if (LaunchAlignment.ProbeHeight(map, sample, goalX, token) is float height)
                        return new(column, y, height);
                }
            }
        }
        return null;

        bool Floor(int cx, int cy) => cells[cx, cy] == CollisionType.None && cells[cx, cy + 1] == CollisionType.Solid;

        bool NarrowPassage(int cx, int cy)
        {
            for (int step = 0; step <= 48 && direction * (goalX - cx) > 0; step += 3, cx += direction * 3)
            {
                int bottom = cy;
                while (bottom > cy - 80 && (cells[cx, bottom] & CollisionType.Killer) != 0) bottom--;
                if (bottom == cy || bottom == cy - 80) continue;
                int top = bottom;
                while (top >= bottom - 16 && cells[cx, top] == CollisionType.None) top--;
                if (top < bottom && top >= bottom - 16 && (cells[cx, top] & CollisionType.Killer) != 0) return true;
            }
            return false;
        }
    }

    // A neutral frame also establishes landing history in engines that cannot
    // take a ground jump on the first input after loading the room.
    internal static LaunchPlan? WaitForFloor(CollisionMap map, State root)
    {
        if ((uint)(root.RoundedY + 1) >= Map.HEIGHT ||
            map.PossibleCollisions(root.X, root.RoundedY + 1) != CollisionType.Solid) return null;
        State state = root;
        var waits = new List<Input>();
        if (!Settle(map, ref state, waits)) return null;
        if (waits.Count == 0) waits.Add(Input.Neutral);
        return new(state, waits);
    }

    private static bool Settle(CollisionMap map, ref State state, List<Input> inputs)
    {
        for (int i = 0; i <= 16; i++)
        {
            if (Player.Update(state, Input.Neutral, map, PhysicsMode.Float32) is not State next ||
                !Player.IsAlive(next) || map.OnWarp(next)) return false;
            if (next == state) return state.VSpeed == 0;
            inputs.Add(Input.Neutral);
            state = next;
        }
        return false;
    }

    private readonly HashSet<double> tried = new();
    internal bool MissedPhase { get; private set; }

    internal bool Reach(CollisionMap map, State root, SearchNode node, PathLinkStore links,
        bool simplify, CancellationToken token)
    {
        if (tried.Count >= 3 || Math.Abs(x - node.X) > 32
            || map.PossibleCollisions(node.X, row + 1) != CollisionType.Solid) return false;
        State arrival = node.State with { Flags = node.Flags & ~Bools.JumpReleased };
        if ((arrival.Flags & ~Bools.FacingRight) != Bools.CanDJump) return false;
        if (!Player.AllowNudge && (node.X - x) % PhysicsParams.WALKING_SPEED != 0)
        {
            MissedPhase = true;
            return false;
        }
        var preparation = new List<Input>();
        State state = arrival;
        if (!Settle(map, ref state, preparation) || state.RoundedY != row) return false;
        // Delay any nudge until the player is standing. Some engines ignore
        // A/D when the initial vertical collision happens in that same step.
        while (state.X != x)
        {
            int dx = x - state.X;
            int move = Math.Clamp(dx, -3, 3);
            Input input = move switch
            {
                -3 => Input.Left, -2 => Input.Left | Input.NudgeRight, -1 => Input.NudgeLeft,
                1 => Input.NudgeRight, 2 => Input.Right | Input.NudgeLeft, _ => Input.Right
            };
            if (Player.Update(state, input, map, PhysicsMode.Float32) is not State next ||
                !Player.IsAlive(next) || next.X != state.X + move || next.Y != state.Y || next.VSpeed != 0 ||
                map.PossibleCollisions(next.X, row) != CollisionType.None ||
                map.PossibleCollisions(next.X, row + 1) != CollisionType.Solid) return false;
            preparation.Add(input);
            state = next;
        }
        if (!tried.Add(state.Y)) return false;
        AlignmentColumn column;
        try { column = new AlignmentColumn(map, x, (float)state.Y, target); }
        catch (ArgumentException) { return false; }
        var alignment = RestAlignment.Find(column, (float)state.Y, target, token);
        if (alignment == null) return false;

        var prefix = SearchOutput.GetInputs(node.NodeIndex, links);
        if (simplify)
        {
            var simpler = InputSimplifier.Simplify(prefix, root, map, (arrival.X, row),
                PhysicsMode.Float32, 0, token, exactEnd: true);
            if (simpler != prefix && Replay(simpler, arrival) != null) prefix = simpler;
        }
        prefix.AddRange(preparation);
        prefix.AddRange(alignment);
        if (Replay(prefix, state with { Y = target }) is not State actual) return false;
        Plan = new(actual, prefix);
        return true;

        State? Replay(List<Input> inputs, State expected)
        {
            var current = root;
            foreach (var input in inputs)
            {
                token.ThrowIfCancellationRequested();
                if (Player.Update(current, input, map, PhysicsMode.Float32) is not State next ||
                    !Player.IsAlive(next) || map.OnWarp(next)) return null;
                current = next;
            }
            return (current with { Flags = current.Flags & ~Bools.FacingRight }) ==
                (expected with { Flags = expected.Flags & ~Bools.FacingRight }) ? current : null;
        }
    }
}
