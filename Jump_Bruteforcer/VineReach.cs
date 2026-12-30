namespace Jump_Bruteforcer;

internal sealed partial class PlatformReach
{
    // These edges are deliberately optimistic. The true step can require a
    // particular facing, a fresh key press, or a latched jump. None of the
    // projected states are ever passed to Player or used to emit an input.
    private const int VineStep = 15;
    private static readonly int VineLift = Lift(-PhysicsParams.MAX_VSPEED) + AirLift;
    private readonly record struct Boost(int Target, int Top, int Bottom);
    private List<Boost>?[]? boosts;

    private void AddVines(CollisionMap map)
    {
        boosts = new List<Boost>?[runs.Count];
        for (int i = 0; i < runs.Count; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            Run run = runs[i];
            int firstLeft = Height, firstRight = Height, lastLeft = -1, lastRight = -1;
            for (int y = run.Top; y <= run.Bottom; y++)
            {
                var v = map.GetVineDistances(run.X, y);
                if (v == default) continue;
                // Legacy right vines only fire on an edge. When a held key
                // can carry speed through a GMS contact, allow either sign.
                if (map.JtoolVines || v.RightFacingLeft == VineDistance.EDGE || v.RightFacingRight == VineDistance.EDGE)
                {
                    firstLeft = Math.Min(firstLeft, y);
                    lastLeft = y;
                }
                if (map.JtoolVines || v.LeftFacingLeft != VineDistance.FAR || v.LeftFacingRight != VineDistance.FAR)
                {
                    firstRight = Math.Min(firstRight, y);
                    lastRight = y;
                }
            }
            if (lastLeft < 0 && lastRight < 0) continue;
            var edgesHere = boosts[i] = new();
            for (int dx = -VineStep; dx <= VineStep; dx++)
            {
                int x = run.X + dx;
                if ((uint)x >= Width) continue;
                // Allow sliding, in-place contact and full boosts. A clipped
                // boost can change XA only against an actual solid wall.
                int low = dx < -Walk ? firstLeft : dx > Walk ? firstRight : Math.Min(firstLeft, firstRight);
                int high = dx < -Walk ? lastLeft : dx > Walk ? lastRight : Math.Max(lastLeft, lastRight);
                if (low > high) continue;
                if (dx != 0 && Math.Abs(dx) != Walk && Math.Abs(dx) != VineStep)
                {
                    int wall = x + Math.Sign(dx);
                    if ((uint)wall >= Width) continue;
                    while (low <= high && (map.Collision[wall, low] & CollisionType.Solid) == 0) low++;
                    while (low <= high && (map.Collision[wall, high] & CollisionType.Solid) == 0) high--;
                }
                for (int j = first[x]; j < first[x + 1]; j++)
                {
                    Run dest = runs[j];
                    int top = Math.Max(low, dest.Top - 10), bottom = Math.Min(high, dest.Bottom + 9);
                    if (top <= bottom) edgesHere.Add(new(j, top, bottom));
                }
            }
        }
    }

    // A platform can snap the player onto its upper surface, but a box
    // embedded entirely in solids does not cut a tunnel through those solids.
    private static void AllowSnap(CollisionMap map, bool[] rows, int x, int platformY)
    {
        int target = platformY - 9;
        if ((uint)target >= Height) return;
        int bottom = Math.Min(Height - 1, platformY + (int)Math.Ceiling((PhysicsParams.MAX_VSPEED + PhysicsParams.GRAVITY) / 2));
        var obstacle = map.JtoolPhysics ? CollisionType.Solid : Blocked;
        for (int y = bottom; y > target; y--)
        {
            if ((map.Collision[x, y] & obstacle) != 0) continue;
            Array.Fill(rows, true, target, y - target + 1);
            break;
        }
    }
}
