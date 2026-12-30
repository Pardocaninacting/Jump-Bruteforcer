namespace Jump_Bruteforcer;

// Can a shortcut enter the high shelf from below? Test only the forced
// beginning of the last air jump. False means the projected X sets have
// separated even when every intervening horizontal pixel is allowed.
internal sealed partial class PlatformReach
{
    internal readonly record struct Ascent(bool Possible, int EarliestRow, int Bands, int Held,
        int Leftmost, int Rightmost, int ExitLeft, int ExitRight);
    internal Ascent CheckAscent(CollisionMap map, State start, State goal, int radius, int left, int right)
    {
        token.ThrowIfCancellationRequested();
        var unknown = new Ascent(true, -1, 0, 0, -1, -1, -1, -1);
        int g = goal.RoundedY;
        left = Math.Max(left, 0);
        right = Math.Min(right, Width - 1);
        if (!Supported || map.HasApples || start.X < left || start.X > right || goal.X < left || goal.X > right ||
            ((start.Flags | goal.Flags) & (Bools.ParentInvertedGravity | Bools.InvertedGravity)) != 0)
            return unknown;
        int firstRow = start.RoundedY - Lift(Math.Max(start.VSpeed, -PhysicsParams.MAX_VSPEED)) - 1;
        int lastRow = g + AirLift + 1;
        firstRow = Math.Min(firstRow, lastRow + 1);
        if (firstRow <= g || g < AirLift || lastRow + 12 >= Height) return unknown;
        var pixels = map.Collision;
        const int jumpProbe = 4;
        int groundRise = Lift(PhysicsParams.SJUMP_VSPEED);
        // Even an already launched actor can press jump when their feet
        // touch a block or the body of a platform. Give them that renewal.
        for (int x = left; x <= right; x++)
        {
            if ((x & 31) == 0) token.ThrowIfCancellationRequested();
            for (int row = 0; row < Height; row++)
            {
                if (map.HasVines && map.GetVineDistances(x, row) != default) return unknown;
                var cell = pixels[x, row];
                if ((cell & Special) != 0) return unknown;
                if ((cell & (Water | CollisionType.CatharsisWater)) != 0)
                {
                    if (row <= g) return unknown;
                    firstRow = Math.Min(firstRow, row - groundRise - jumpProbe - 1);
                }
                if (row <= lastRow + 12 && (cell & CollisionType.Platform) != 0) return unknown;
                if (row <= g) continue;
                if ((cell & CollisionType.Solid) != 0 && (pixels[x, row - 1] & CollisionType.Solid) == 0 && row > g + 1)
                    firstRow = Math.Min(firstRow, row - 2);
                if ((cell & Blocked) != 0) continue;
                bool foot = row + 1 < Height && (pixels[x, row + 1] & CollisionType.Solid) != 0 ||
                    row + 2 < Height && (pixels[x, row + 2] & CollisionType.Solid) != 0;
                for (int p = 1; p <= jumpProbe && row + p < Height && !foot; p++)
                    foot = (pixels[x, row + p] & CollisionType.Platform) != 0;
                if (foot) firstRow = Math.Min(firstRow, row - groundRise - 1);
            }
        }
        if (firstRow <= g + 1 || firstRow > lastRow) return unknown;
        const double tolerance = 0.02;
        int highest = Math.Max(0, firstRow - AirLift - 1);
        int width = right - left + 1;
        var reached = new bool[width];
        var next = new bool[width];
        int held = int.MaxValue, leftmost = Width, rightmost = -1, exitLeft = Width, exitRight = -1;
        for (int launch = firstRow; launch <= lastRow; launch++)
        {
            token.ThrowIfCancellationRequested();
            Array.Fill(reached, true);
            // One-pixel intervals of possible takeoff heights. A rounded
            // cell is included whenever either adjacent interval touches it.
            double shift = 0, speed = PhysicsParams.DJUMP_VSPEED;
            int steps = 0;
            while (speed < 0)
            {
                double best = launch + shift - tolerance;
                // Stop at the first frame for which releasing might allow
                // a successful ascent, or a full step could reach the shelf.
                if (best - Lift(speed * PhysicsParams.RELEASE_MULTIPLIER) <= g + 0.5 ||
                    best + speed + PhysicsParams.GRAVITY <= g + 0.5) break;
                speed += PhysicsParams.GRAVITY;
                shift += speed;
                int lo = (int)Math.Ceiling(launch + shift - 0.5 - tolerance);
                int hi = (int)Math.Floor(launch + shift + 1.5 + tolerance);
                int n = 0;
                Array.Clear(next);
                for (int j = 0; j < Math.Min(width, Walk); j++) n += reached[j] ? 1 : 0;
                for (int i = 0; i < width; i++)
                {
                    if (i + Walk < width) n += reached[i + Walk] ? 1 : 0;
                    if (i > Walk) n -= reached[i - Walk - 1] ? 1 : 0;
                    if (n == 0) continue;
                    for (int y = lo; y <= hi; y++)
                        if ((pixels[i + left, y] & Blocked) == 0) { next[i] = true; break; }
                }
                (reached, next) = (next, reached);
                steps++;
            }
            if (steps == 0) return unknown;
            held = Math.Min(held, steps);
            // Relax the rest of the ascent into horizontal components.
            // Any surface at or above the target could provide a new jump.
            // With no lift left, descending out of this band cannot help.
            int bottom = (int)Math.Ceiling(launch + shift + 1.5 + tolerance);
            int last = -Width, begin = -1;
            bool seen = false, exit = false;
            for (int i = 0; i < width; i++)
            {
                int x = i + left;
                bool open = false, floor = false;
                for (int y = highest; y <= bottom; y++)
                {
                    if ((pixels[x, y] & Blocked) == 0) open = true;
                    if (y <= g && (pixels[x, y] & CollisionType.Solid) == 0 &&
                        (pixels[x, y + 1] & CollisionType.Solid) != 0) floor = true;
                }
                if (!open && !floor) continue;
                if (x - last > Walk) { begin = x; seen = exit = false; }
                last = x;
                if (reached[i])
                {
                    leftmost = Math.Min(leftmost, x);
                    rightmost = Math.Max(rightmost, x);
                    seen = true;
                }
                if (Math.Abs(x - goal.X) <= radius || floor) exit = true;
                if (seen && exit) return unknown;
                if (exit)
                {
                    exitLeft = Math.Min(exitLeft, begin);
                    exitRight = Math.Max(exitRight, x);
                }
            }
        }
        return new(false, firstRow, lastRow - firstRow + 1, held, leftmost, rightmost, exitLeft, exitRight);
    }
}
