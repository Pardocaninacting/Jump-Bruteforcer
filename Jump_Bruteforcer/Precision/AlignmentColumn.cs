namespace Jump_Bruteforcer.Precision;

/// <summary>
/// Normal-gravity vertical movement at one X. Only the landing solver uses the
/// binary32 write-backs measured in the Jtool experiments. No global mode flags.
/// </summary>
internal sealed class AlignmentColumn
{
    private readonly CollisionType[] rows = new CollisionType[Map.HEIGHT];
    private const CollisionType Stop = CollisionType.Killer | CollisionType.Warp;
    private const float Gravity = (float)PhysicsParams.GRAVITY;

    public AlignmentColumn(CollisionMap map, int x, float start, float target)
    {
        if ((uint)x >= Map.WIDTH)
            throw new ArgumentException($"X must be between 0 and {Map.WIDTH - 1}.");
        if (!InBounds(start) || !InBounds(target))
            throw new ArgumentException("Enter finite Y coordinates inside the map.");
        if (MathF.Round(start) != MathF.Round(target))
            throw new ArgumentException("Start and target must be on the same floor.");

        for (int i = 0; i < rows.Length; i++)
            // This standalone column solver has no start clock. Only certify
            // paths that are safe regardless of when the player begins.
            rows[i] = map.PossibleCollisions(x, i);

        int floor = (int)MathF.Round(start);
        if (floor + 1 >= rows.Length || !Solid(floor + 1) || Solid(floor))
            throw new ArgumentException("Select a free position directly above a solid block.");

        // Reject mechanics this vertical model cannot simulate. An uninterrupted
        // wall thicker than the greatest upward step isolates the area above it.
        int consecutiveSolid = 0;
        for (int row = floor; row >= 0; row--)
        {
            if (Solid(row))
            {
                if (++consecutiveSolid >= 9) break;
                continue;
            }
            consecutiveSolid = 0;
            var vines = map.GetVineDistances(x, row);
            if ((rows[row] & ~Stop) != 0 || vines.Left(true) != VineDistance.FAR ||
                vines.Right(true) != VineDistance.FAR)
                throw new ArgumentException($"Unsupported object at Y={row}. Use a column without water, platforms, vines or gravity switches.");
        }
        if (!Stable(start) || !Stable(target))
            throw new ArgumentException("Both Y values must be at rest. Check the floor and the exact fractional offsets.");
    }

    private static bool InBounds(float y) => y >= 0 && y <= Map.HEIGHT - 1;
    private bool Solid(int row) => (uint)row < rows.Length && (rows[row] & CollisionType.Solid) != 0;
    public bool Ground(float y) => Solid((int)Math.Round((double)y + 1));
    public bool Stable(float y)
    {
        if (!Ground(y) || rows[(int)MathF.Round(y)] != CollisionType.None) return false;
        float next = y, speed = 0;
        return Step(ref next, ref speed, false) && next == y && speed == 0;
    }

    public static float Launch(bool ground) =>
        (float)(ground ? PhysicsParams.SJUMP_VSPEED : PhysicsParams.DJUMP_VSPEED);

    public bool Step(ref float y, ref float v, bool release)
    {
        v = Math.Min(v, (float)PhysicsParams.MAX_VSPEED);
        if (release && v < 0) v = (float)(v * PhysicsParams.RELEASE_MULTIPLIER);
        v += Gravity;

        float moved = y + v;
        int row = (int)MathF.Round(moved);
        if (Solid(row))
        {
            // Player.Update rolls back first and tests yPrevious + v in double.
            // Just below a half pixel, that test can differ from the float write.
            if (Solid((int)Math.Round((double)y + v)))
            {
                int sign = Math.Sign(v);
                while (Math.Abs(v) >= 1 && !Solid((int)Math.Round((double)y + sign)))
                {
                    y += sign;
                    v -= sign;
                }
                v = 0;
            }
            row = (int)MathF.Round(y);
        }
        else y = moved;
        return InBounds(y) && (rows[row] & Stop) == 0;
    }
}
