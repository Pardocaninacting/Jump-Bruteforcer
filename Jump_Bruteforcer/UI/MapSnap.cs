namespace Jump_Bruteforcer.UI;

internal readonly record struct MapSnapResult(MapPick Pick, bool Snapped, bool Unavailable);

internal static class MapSnap
{
    private const int Radius = 32;

    internal static MapSnapResult Start(CollisionMap map, MapPick source, bool enabled)
    {
        if (!enabled || Free(map, source.X, source.StartY))
            return new(source, false, false);

        MapPick? best = null;
        (double Distance, int SameX, int Down, int X, double Y) bestKey = default;
        for (int x = Math.Max(0, source.X - Radius); x <= Math.Min(Map.WIDTH - 1, source.X + Radius); x++)
        {
            int firstRow = Math.Max(0, (int)Math.Floor(source.StartY - Radius) - 1);
            int lastRow = Math.Min(Map.HEIGHT - 1, (int)Math.Ceiling(source.StartY + Radius));
            for (int row = firstRow; row <= lastRow; row++)
            {
                Consider(x, row);
                double floorY = row + (float)PhysicsParams.GRAVITY;
                if ((map.GetCollisionTypes(x, row + 1, false) & CollisionType.Solid) == 0)
                    continue;
                var next = new PlayerNode(x, floorY, 0).NewState(Input.Neutral, map)?.State;
                if (next is State state && state.X == x && state.Y == floorY && state.VSpeed == 0)
                    Consider(x, floorY);
            }
        }
        return best is MapPick pick ? new(pick, true, false) : new(source, false, true);

        void Consider(int x, double y)
        {
            if (!Free(map, x, y)) return;
            double dx = x - source.X, dy = y - source.StartY;
            double distance = dx * dx + dy * dy;
            if (distance > Radius * Radius) return;
            var key = (distance, x == source.X ? 0 : 1, y > source.StartY ? 1 : 0, x, y);
            if (best != null && key.CompareTo(bestKey) >= 0) return;
            best = new(x, y);
            bestKey = key;
        }
    }

    private static bool Free(CollisionMap map, int x, double y) =>
        (uint)x < Map.WIDTH && y >= 0 && y < Map.HEIGHT && Math.Round(y) < Map.HEIGHT &&
        map.GetHighestPriorityCollisionType(x, (int)Math.Round(y), false) == CollisionType.None;
}
