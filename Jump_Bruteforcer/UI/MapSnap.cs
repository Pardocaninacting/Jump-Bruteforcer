namespace Jump_Bruteforcer.UI;

internal readonly record struct MapSnapResult(MapPick Pick, bool Snapped, bool Unavailable);

internal static class MapSnap
{
    internal const int Radius = 32;

    internal static MapSnapResult Start(CollisionMap map, MapPick source, bool enabled, PhysicsMode physics = PhysicsMode.Double) =>
        Resolve(map, new MapPick(source.X, physics.Store(source.StartY)), enabled, goal: false, physics);

    internal static MapSnapResult Goal(CollisionMap map, MapPick source, bool enabled) =>
        Resolve(map, new MapPick(source.X, source.GoalRow), enabled, goal: true);

    private static MapSnapResult Resolve(CollisionMap map, MapPick source, bool enabled, bool goal, PhysicsMode physics = PhysicsMode.Double)
    {
        if (!enabled || (source.ValidStart && Available(source.X, source.StartRow)))
            return new(source, false, false);

        MapPick? best = null;
        (double Distance, int SameX, int Down, int X, double Y) bestKey = default;
        int firstRow = Math.Max(0, (int)Math.Floor(source.StartY - Radius));
        int lastRow = Math.Min(Map.HEIGHT - 1, (int)Math.Ceiling(source.StartY + Radius));
        for (int x = Math.Max(0, source.X - Radius); x <= Math.Min(Map.WIDTH - 1, source.X + Radius); x++)
        {
            for (int row = firstRow; row <= lastRow; row++)
            {
                if (!Available(x, row)) continue;
                Consider(x, row, floor: false);
                if (!goal && row < source.StartY && map.GetCollisionTypes(x, row + 1, false).HasFlag(CollisionType.Solid))
                    Consider(x, physics.Store(row + (float)PhysicsParams.GRAVITY), floor: true);
            }
        }
        return best is MapPick pick ? new(pick, true, false) : new(source, false, true);

        bool Available(int x, int row)
        {
            var types = map.GetCollisionTypes(x, row, false);
            return types == CollisionType.None ||
                (goal && (types & (CollisionType.Warp | CollisionType.Solid | CollisionType.Killer)) == CollisionType.Warp);
        }

        void Consider(int x, double y, bool floor)
        {
            double dx = x - source.X, dy = y - source.StartY;
            double distance = dx * dx + dy * dy;
            if (distance > Radius * Radius) return;
            var key = (distance, x == source.X ? 0 : 1, y > source.StartY ? 1 : 0, x, y);
            if (best != null && key.CompareTo(bestKey) >= 0) return;
            if (floor)
            {
                var next = new PlayerNode(x, y, 0, physics: physics).NewState(Input.Neutral, map)?.State;
                if (next is not State state || state.X != x || state.Y != y || state.VSpeed != 0) return;
            }
            best = new(x, y);
            bestKey = key;
        }
    }
}
