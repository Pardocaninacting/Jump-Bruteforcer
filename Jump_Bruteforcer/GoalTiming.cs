namespace Jump_Bruteforcer;

// Frames count inputs already consumed. Never append an idle frame just to test
// for a landing. A coordinate can match while the kid is still falling.
internal readonly record struct GoalTiming(int Arrival, int? Settled, bool Warp = false)
{
    internal static GoalTiming? Observe(GoalTiming? prior, in State state, int frame,
        CollisionMap map, (int X, int Y) goal)
    {
        if (prior is { Settled: not null } or { Warp: true } || !map.ReachesGoal(state, goal))
            return prior;
        if (map.OnWarp(state))
            return prior ?? new GoalTiming(frame, null, Warp: true);

        var hit = prior ?? new GoalTiming(frame, null);
        if (state.VSpeed != 0 || (state.Flags & Bools.CanDJump) == 0) return hit;
        bool inverted = (state.Flags & Bools.InvertedGravity) != 0;
        if (inverted != ((state.Flags & Bools.ParentInvertedGravity) != 0)) return hit;
        int down = inverted ? -1 : 1;
        bool supported = (state.Flags & Bools.OnPlatform) != 0 ||
            (map.GetCollisionTypes(state.X, state.Y + down, inverted, state.AppleTick) & CollisionType.Solid) != 0;
        return supported ? hit with { Settled = frame } : hit;
    }
}
