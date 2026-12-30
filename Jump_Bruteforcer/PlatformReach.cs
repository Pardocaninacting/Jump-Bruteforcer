namespace Jump_Bruteforcer;

// A cheap estimate for the optional shortcut search. Each vertex is a vertical
// run of free pixels at a single X. Keep X exact, including at wall contacts.
// A visit can move freely within a run up to its remaining jump height. It
// need not reproduce a takeoff speed, landing fraction or apple clock.
internal sealed partial class PlatformReach
{
    private const int Width = Map.WIDTH, Height = Map.HEIGHT;
    private const int Walk = PhysicsParams.WALKING_SPEED;
    private const CollisionType Blocked = CollisionType.Solid | CollisionType.Killer;
    private const CollisionType Water = CollisionType.Water1 | CollisionType.Water2 | CollisionType.Water3;
    private const CollisionType Special = CollisionType.GravityArrowUp | CollisionType.GravityArrowDown;
    private readonly record struct Run(int X, int Top, int Bottom, int Reset, int LastReset);
    private readonly record struct Edge(int Target, int LastRow);
    private readonly record struct Visit(int Id, int Ceiling, int Steps);

    internal const int Unreached = int.MaxValue;
    private readonly List<Run> runs = new();
    private readonly List<Edge> edges = new();
    private readonly int[] first = new int[Width + 1];
    private readonly int[] links, best;
    private readonly Queue<Visit> open = new();
    private readonly CancellationToken token;
    internal bool Supported { get; }

    // Sum the rising frames after applying gravity, with slack for the two
    // rounded endpoint rows and Float32. An earlier release cannot add lift.
    private static int Lift(double speed)
    {
        double n = Math.Floor(-speed / PhysicsParams.GRAVITY);
        return n <= 0 ? 0 : (int)Math.Ceiling(-speed * n - PhysicsParams.GRAVITY * n * (n + 1) / 2) + 1;
    }

    private static readonly int AirLift = Lift(PhysicsParams.DJUMP_VSPEED);
    private static readonly int GroundLift = Lift(PhysicsParams.SJUMP_VSPEED) + AirLift;

    internal PlatformReach(CollisionMap map, CancellationToken token)
    {
        this.token = token;
        token.ThrowIfCancellationRequested();
        links = best = [];
        bool vines = map.HasVines;
        var pixels = map.Collision;
        // Keep the previous relaxation on ordinary maps. In vine rooms
        // bound the snap separately from the two platform contact probes.
        var platformRows = new bool[Height];
        // Repeated impulses, sliding and early releases break the link
        // between clearance in a run and the speed at its exit.
        constrainRise = !vines && map.Platforms.Count == 0;
        for (int x = 0; x < Width; x++)
        {
            first[x] = runs.Count;
            if ((x & 31) == 0) token.ThrowIfCancellationRequested();
            if (map.Platforms.Count != 0)
            {
                Array.Clear(platformRows);
                foreach (var platform in map.Platforms)
                {
                    if (platform.bbox is not { } box) return;
                    if (x < box.rect.Left || x > box.rect.Right) continue;
                    if (vines)
                    {
                        AllowSnap(map, platformRows, x, platform.Y);
                        continue;
                    }
                    int from = Math.Max(0, (int)box.rect.Top - 4);
                    int to = Math.Min(Height - 1, (int)box.rect.Bottom);
                    if (from <= to) Array.Fill(platformRows, true, from, to - from + 1);
                }
            }
            for (int y = 0; y < Height;)
            {
                if ((pixels[x, y] & Special) != 0) return;
                if (!platformRows[y] && (pixels[x, y] & Blocked) != 0) { y++; continue; }
                int top = y;
                int reset = Unreached, lastReset = -1;
                while (y < Height && (platformRows[y] || (pixels[x, y] & Blocked) == 0))
                {
                    if ((pixels[x, y] & Special) != 0) return;
                    if (platformRows[y] || (pixels[x, y] & Water) != 0)
                    {
                        constrainRise = false;
                        reset = Math.Min(reset, y - 1);
                        lastReset = y;
                    }
                    if (vines && ((y + 1 < Height && (pixels[x, y + 1] & CollisionType.Platform) != 0) ||
                        (y + 4 < Height && (pixels[x, y + 4] & CollisionType.Platform) != 0)))
                    {
                        reset = Math.Min(reset, y);
                        lastReset = y;
                    }
                    y++;
                }
                if (y < Height && (pixels[x, y] & CollisionType.Solid) != 0)
                {
                    reset = Math.Min(reset, y - 1);
                    lastReset = y - 1;
                }
                // A jump reads the row below the player even when the
                // player cannot enter that row (e.g. water behind a killer).
                // Leave the first-pass geometry unchanged.
                if (y < Height && (pixels[x, y] & Water) != 0)
                {
                    lastReset = y - 1;
                    constrainRise = false;
                }
                runs.Add(new(x, top, y - 1, reset, lastReset));
            }
        }

        first[Width] = runs.Count;
        links = new int[runs.Count + 1];
        best = new int[runs.Count];
        for (int i = 0; i < runs.Count; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            links[i] = edges.Count;
            Run a = runs[i];
            for (int dx = -Walk; dx <= Walk; dx++)
            {
                int x = a.X + dx;
                if ((uint)x >= Width) continue;
                int low = a.Top, high = a.Bottom;
                if (dx != 0 && Math.Abs(dx) < Walk)
                {
                    // No new A/D presses in local search. A 1- or 2-pixel
                    // step requires a solid immediately past its destination
                    // on the ORIGINAL row, not just a spike on the new row.
                    int wall = x + Math.Sign(dx);
                    if ((uint)wall >= Width) continue;
                    while (low <= high && (pixels[wall, low] & CollisionType.Solid) == 0) low++;
                    while (low <= high && (pixels[wall, high] & CollisionType.Solid) == 0) high--;
                }
                if (low > high) continue;
                // Rows are rounded. In one normal step a state can rise at
                // most 9 rows or fall at most 10. Allow crossing a thin gap.
                for (int j = first[x]; j < first[x + 1]; j++)
                {
                    if (i == j) continue;
                    Run b = runs[j];
                    if (b.Top > high + 10) break;
                    if (b.Bottom < low - 9) continue;
                    edges.Add(new(j, Math.Min(high, b.Bottom + 9)));
                }
            }
        }
        links[runs.Count] = edges.Count;
        if (vines) AddVines(map);
        Supported = true;
    }

    // Horizontal steps to the same row and the same tolerance as the bridge
    // search. The optional rectangle describes a direct approach only.
    internal int Steps(State start, State goal, int radius, int left = 0, int right = Width - 1,
        int phases = 7, int top = 0)
    {
        token.ThrowIfCancellationRequested();
        if (!Supported || (uint)start.X >= Width || start.X < left || start.X > right ||
            start.RoundedY < top) return Unreached;
        Array.Fill(best, Unreached);
        open.Clear();
        int initial = start.RoundedY - Lift(Math.Max(start.VSpeed, -PhysicsParams.MAX_VSPEED)) -
            ((start.Flags & Bools.CanDJump) != 0 ? AirLift : 0);
        for (int i = first[start.X]; i < first[start.X + 1]; i++)
            if (runs[i].Top <= start.RoundedY && runs[i].Bottom >= start.RoundedY)
            {
                best[i] = initial;
                open.Enqueue(new(i, initial, 0));
                break;
            }
        int visits = 0;
        while (open.TryDequeue(out var visit))
        {
            if ((visits++ & 511) == 0) token.ThrowIfCancellationRequested();
            Run run = runs[visit.Id];
            int ceiling = Math.Max(top, Math.Min(visit.Ceiling, run.Reset - GroundLift));
            if (Math.Abs(goal.X - run.X) <= radius && goal.RoundedY >= Math.Max(ceiling, run.Top) &&
                goal.RoundedY <= run.Bottom && (phases & (1 << (run.X % Walk))) != 0)
                return visit.Steps;
            if (boosts?[visit.Id] is { } contact)
                foreach (var b in contact)
                {
                    var to = runs[b.Target];
                    if (ceiling > b.Bottom || to.X < left || to.X > right) continue;
                    int height = Math.Max(top, Math.Max(ceiling, b.Top) - VineLift);
                    if (height >= best[b.Target]) continue;
                    best[b.Target] = height;
                    open.Enqueue(new(b.Target, height, visit.Steps + 1));
                }
            for (int k = links[visit.Id]; k < links[visit.Id + 1]; k++)
            {
                Edge e = edges[k];
                if (e.LastRow < ceiling || best[e.Target] <= ceiling) continue;
                Run to = runs[e.Target];
                if (to.Bottom < ceiling || to.X < left || to.X > right) continue;
                best[e.Target] = ceiling;
                open.Enqueue(new(e.Target, ceiling, visit.Steps + 1));
            }
        }
        return Unreached;
    }
}
