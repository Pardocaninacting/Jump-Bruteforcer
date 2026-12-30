using static Jump_Bruteforcer.Input;

namespace Jump_Bruteforcer;

// Experimental Double-only fallback for static rooms. Anchors guide the search,
// but no state or velocity at a junction may be substituted for a reached one.
internal sealed class PrecisionCourse(CollisionMap map, (int X, int Y) goal, SearchMonitor monitor, int budget)
{
    private static readonly Input[] keys = (from v in new Input[] { Neutral, Jump, Release, Jump | Release } from h in new Input[] { Neutral, Right, Left } select h | v).ToArray();
    private CancellationToken token => monitor.Cancellation;
    // Adjustment searches can visit many exact Y values at one X. Charge their
    // simulations against the same allowance as queue entries and corridor probes.
    private bool adjusting;
    internal ushort[]? Visits { get; private set; }
    private bool ChargeAdjustment()
    {
        if (Remaining <= 0) return false;
        if ((work++ & 2047) == 0) monitor.Check(Visited);
        return true;
    }
    private int Remaining => budget - (int)work;
    internal int Visited => (int)work;
    internal int Sections => course.Count - 1;
    private bool Ground(State s) => (map.GetCollisionTypes(s.X, s.Y + 1, false) & CollisionType.Solid) != 0;
    internal bool Prepare(State root)
    {
        if (budget <= 0 || root.VSpeed != 0 || !map.onWarp(goal.X, goal.Y) || map.JtoolPhysics || map.HasApples || map.HasVines || map.Platforms.Count > 0 ||
           !Ground(root) || map.OnWarp(root) || !Player.IsAlive(root)) return false;
        course.Clear();
        work = 0;
        int candidates = 0;
        for (int y = 0; y < Map.HEIGHT - 2; y += 2)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < Map.WIDTH; x++)
            {
                const CollisionType supported = CollisionType.Killer | CollisionType.Warp | CollisionType.Solid;
                if (((map.Collision[x, y] | map.Collision[x, y + 1]) & ~supported) != 0) return false;
                if ((map.Collision[x, y + 1] & CollisionType.Killer) != 0 &&
                   (map.Collision[x, y + 2] & CollisionType.Solid) != 0 && map.Collision[x, y] == CollisionType.None) candidates++;
            }
        }
        if (candidates < 2) return false;
        Layout();
        return course.Count > 2 && course[0].Has(root, map);
    }
    internal List<Input>? Solve(State root)
    {
        if (course.Count < 2) return null;
        Visits = Search.CollectHeatMap ? new ushort[Map.WIDTH * Map.HEIGHT] : null;
        State s = root;
        var all = new List<Input>();
        // Synchronize an integral PlayerStart with a spawned player on the same floor.
        if (Ground(s) && s.Y == s.RoundedY && Player.Update(s, Neutral, map) is State settled)
        {
            s = settled; all.Add(Neutral);
        }
        for (int i = 1; i < course.Count; i++)
        {
            if (Remaining <= 0) return null;
            monitor.Begin($"Precision section {i}/{Sections}", Visited);
            var route = Get(i, s);
            if (route == null || route.Start != s || Apply(s, route.Moves) != route.End || !course[i].Has(route.End, map)) return null;
            all.AddRange(route.Moves); s = route.End;
        }
        return map.OnWarp(s) && Apply(root, all) == s ? all : null;
    }
    internal bool Verified(State root, IEnumerable<Input> moves)
    {
        if (Apply(root, moves) is not State s || !map.OnWarp(s)) return false;
        if (root.Y != root.RoundedY) return true;
        if (Player.Update(root, Neutral, map) is not State after) return false;
        return Apply(after with { VSpeed = 0 }, moves) is State other && map.SameWarp(s, other);
    }

    record Floor(int L, int R, int Y, int H, bool Half = false, bool Warp = false, bool Touch = false)
    {
        public bool In(int x) => x >= L && x <= R;
        public bool Has(State s, CollisionMap map) => Touch ? In(s.X) && Math.Abs(s.RoundedY - Y) <= 8 : Warp ? map.OnWarp(s) : In(s.X) && (Half ? s.Y == Y + .5 : s.RoundedY == Y) && (map.GetCollisionTypes(s.X, s.Y + 1, false) & CollisionType.Solid) != 0;
        public override string ToString() => Warp ? "warp" : $"{L}-{R}@{Y}{(Half ? ".5" : "")}";
    }
    private List<Floor> course = new();
    private uint[] H = null!;
    private int Dist(int x, int y) => (uint)x < Map.WIDTH && (uint)y < Map.HEIGHT ? (int)H[y * Map.WIDTH + x] : -1;
    // Order candidate floors by relaxed distance. Isolated half-pixels can reach a solid
    // at y + 1 while the origin rounds to the safe row above the spike.
    private void Layout()
    {
        H = AdmissibleDistance.Build(map, goal).Vertical;
        for (int y = 0; y < Map.HEIGHT - 2; y++) for (int i = 0; i < 2; i++)
        {
            bool half = i == 1;
            bool Match(int x) => Dist(x, y) >= 0 && (map.Collision[x, y] & (CollisionType.Solid | CollisionType.Killer)) == 0 &&
                (half ? y % 2 == 0 && (map.Collision[x, y + 1] & CollisionType.Killer) != 0 && (map.Collision[x, y + 1] & CollisionType.Solid) == 0 && (map.Collision[x, y + 2] & CollisionType.Solid) != 0
                      : (map.Collision[x, y + 1] & CollisionType.Solid) != 0);
            for (int x = 0; x < Map.WIDTH - 1; x++) if (Match(x))
            {
                int l = x; while (x + 1 < Map.WIDTH - 1 && Match(x + 1)) x++;
                int h = Math.Min(Dist(l, y), Dist(x, y));
                if (h > 1 && (half || x - l >= 8)) course.Add(new(l, x, y, h, half));
            }
        }
        // Count the half-pixel openings before coalescing adjacent regular landings.
        if (course.Count > 256 || course.Count(z => z.Half) < 2) { course.Clear(); return; }
        course = course.Where(f => !f.Half || !course.Any(p => !p.Half && p.Y == f.Y + 1 && f.L <= p.R + 2 && f.R >= p.L - 2)).OrderByDescending(f => f.H).ToList();
        var w = goal; course.Add(new(w.Item1, w.Item1, w.Item2, 0, false, true));

    }
    record Route(State Start, State End, List<Input> Moves);
    readonly record struct Branch(State S, int Prev, Input Key, ushort F, int Releases);
    private IEnumerable<int> Xs(Floor p, int residue = -1) => Enumerable.Range(p.L, p.R - p.L + 1).Where(x => residue < 0 || x % 3 == residue);
    private long work;
    // Merge approximate states for scouting only. Every selected route is replayed from the real state.
    private Route? Find(IEnumerable<State> starts, Floor dest, int limit = 300000, int grid = 10, int weight = 5, int maxFrames = 180, bool shot = false, int dir = 0, int vMax = 10, bool guided = true)
    {
        limit = Math.Min(limit, Remaining); if (limit <= 0) return null;
        var seen = new HashSet<long>(); var q = new PriorityQueue<int, long>();
        var a = new List<Branch>();
        var walls = new List<(int x, int y)>();
        if (guided && dest.L == dest.R && !dest.Warp && !dest.Touch)
        {
            for (int x = Math.Max(1, dest.L - 105); x <= Math.Min(798, dest.L + 105); x++) if (x % 3 == dest.L % 3)
            {
                int prev = -2;
                for (int y = Math.Max(0, dest.Y - 177); y <= Math.Min(607, dest.Y + 45); y++)
                {
                    if (Dist(x, y) < 0 || Math.Abs(Dist(x, y) - dest.H) > 42 || (map.Collision[x, y] & (CollisionType.Killer | CollisionType.Solid)) != 0 ||
                       ((map.Collision[x - 1, y] | map.Collision[x + 1, y]) & CollisionType.Solid) == 0) continue;
                    if (y > prev + 1) walls.Add((x, y));
                    else walls[^1] = (x, y);
                    prev = y;
                }
            }

        }

        // If there is no visible wall at this phase, try a chain of wall contacts instead.
        if (guided && dest.L == dest.R && !dest.Warp && !dest.Touch && walls.Count == 0 && starts is State[] { Length: 1 } single && single[0].X % 3 != dest.L % 3) return null;
        void Add(State s, int prev, Input k, int f)
        {
            if (a.Count >= limit) return;
            int x = s.X, y = s.RoundedY, h = Dist(x, y);
            if (h < 0) return;
            long id = ((((long)Math.Round(s.Y * grid) * 1024 + x) * 65536 + (int)Math.Round((s.VSpeed + 16) * grid)) * 4 + ((int)s.Flags & 1) * 2 + (Ground(s) ? 1 : 0));
            int r = prev < 0 ? 0 : ((k & Jump) != 0 ? 0 : a[prev].Releases) + ((k & Release) != 0 ? 1 : 0);
            if (vMax < 8) id = id * 10 + r;
            if (!seen.Add(id)) return;
            int pixel = y * Map.WIDTH + x;
            if (Visits != null && Visits[pixel] < ushort.MaxValue) Visits[pixel]++;
            int hd = Math.Max(0, h - dest.H);
            int dx = Math.Max(0, Math.Max(dest.L - x, x - dest.R)), dy = Math.Abs(y - dest.Y);
            int local = Math.Max(dx * 10 / 3, dy * 10 / (y > dest.Y ? 7 : 9));
            int heuristic = (hd * 3 + local * 7) / 10;
            if (walls.Count > 0 && s.X % 3 != dest.L % 3)
            {
                int via = int.MaxValue;
                foreach (var wall in walls)
                    via = Math.Min(via, Math.Max(Math.Abs(x - wall.x) * 10 / 3, Math.Abs(y - wall.y) * 2) + Math.Max(Math.Abs(dest.L - wall.x) * 10 / 3, Math.Abs(dest.Y - wall.y) * 2));
                heuristic = via + 20;
            }
            if (dest.Touch) heuristic = Math.Max(dx * 10 / 3, dy * 2) + dy / 3;

            int index = a.Count;
            a.Add(new(s, prev, k, (ushort)f, r));
            q.Enqueue(index, ((long)(f * 10 + weight * heuristic) << 28) + index);
        }
        foreach (var s in starts) Add(s, -1, Neutral, 0);
        Route Trace(int idx, Input key, State end)
        {
            var moves = new List<Input> { key };
            while (a[idx].Prev >= 0) { moves.Add(a[idx].Key); idx = a[idx].Prev; }
            moves.Reverse(); return new(a[idx].S, end, moves);
        }

        while (q.TryDequeue(out int n, out _) && a.Count < limit)
        {
            if ((n & 2047) == 0) monitor.Check((int)work + a.Count);
            Branch node = a[n]; State s = node.S;
            if (node.F >= maxFrames) continue;
            bool ground = Ground(s);
            foreach (var key in keys)
            {
                int step = ((int)key & 3); int sign = step == 1 ? -1 : step == 2 ? 1 : 0;
                if (dir != 0 && dir != sign) continue;
                bool press = (key & Jump) != 0;
                if (press && !ground && (s.Flags & Bools.CanDJump) == 0 || !press && (key & Release) != 0 && s.VSpeed >= 0) continue;
                if (shot && node.F == 0 && !press || !press && (key & Release) != 0 && node.Releases >= vMax) continue;
                State? maybe = Player.Update(s, key, map);
                if (maybe is State c && Player.IsAlive(c) && dest.Has(c, map)) { work += a.Count; return Trace(n, key, c); }
                if (shot && dest.Half && dest.In(s.X + 3 * sign) && !press && key < Jump && s.VSpeed >= -.4 && s.Y < dest.Y + 1 && s.Y > dest.Y - 10)
                {
                    double v = Math.Min(s.VSpeed, 9) + .4, dy = dest.Y + .5 - s.Y;
                    for (int b = 0; b < 2; b++)
                    {
                        double adjust = dy - (b == 0 ? v : Math.Round(dy));
                        if (Math.Abs(adjust) > .145 || b == 1 && Math.Round(dy) > v) continue;
                        var path = Trace(n, key, default);
                        double y = path.Start.Y + adjust;
                        if (Math.Abs(y - path.Start.Y) > .5000001) continue;

                        foreach (int dl in new[] { 0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5, 6, -6, 7, -7, 8, -8 })
                        {
                            double y0 = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(y) + dl);
                            State r = path.Start with { Y = y0 };
                            if (!Ground(r) || (map.GetCollisionTypes(r.X, r.Y, false) & (CollisionType.Solid | CollisionType.Killer)) != 0) continue;
                            if (Apply(r, path.Moves) is State t && dest.Has(t, map))
                            {
                                work += a.Count; return new(r, t, path.Moves);
                            }
                        }
                    }
                }
                if (maybe is not State z || !Player.IsAlive(z) || map.OnWarp(z)) continue;
                if (shot && Ground(z) && z.VSpeed >= 0 && !dest.Has(z, map)) continue;
                Add(z, n, key, node.F + 1);
            }
        }
        work += a.Count;
        return null;
    }
    private IEnumerable<State> Seeds(Floor p, int step, int residue)
    {
        foreach (int x in Xs(p, residue)) for (int i = 0; i < step; i++)
        {
            double y = p.Half ? p.Y + .5 : p.Y - .5 + (double)i / step;
            var z = new PlayerNode(x, y, 0).State;
            if (Ground(z) && (map.GetCollisionTypes(z.X, z.Y, false) & (CollisionType.Solid | CollisionType.Killer)) == 0) yield return z;
        }
    }

    // Single airborne span, no wall clip. Intersect the legal launch intervals as we go.
    private Route? Tunnel(Floor p, Floor g, int residue = -1, long cap = 1800000, int maxR = 2)
    {
        if (p.Half || g.Warp || p.L <= g.R && p.R >= g.L) return null;
        cap = Math.Min(cap, Remaining); if (cap <= 0) return null;
        int sign = p.R < g.L ? 1 : -1;
        var arrow = sign > 0 ? Right : Left;
        const double margin = 5e-10;
        var keys = new Input[100];
        Route? answer = null; int x0 = 0; long sim = 0;
        bool Free(int x, int y) => (uint)y < 608 && (map.Collision[x, y] & (CollisionType.Solid | CollisionType.Killer)) == 0;
        bool Test(int f, double value, double lo, double hi)
        {
            if (value < lo - margin || value > hi + margin) return false;
            double delta = value;
            for (int j = 0; j < 37; j++)
            {
                int bit = (j % 2 == 0 ? -j / 2 : (j + 1) / 2);
                double sy = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(delta) + bit);
                if (sy < p.Y - .5 || sy > p.Y + .5) continue;
                var r = new PlayerNode(x0, sy, 0).State;
                if (!Ground(r) || !Free(x0, r.RoundedY)) continue;
                var t = r;
                for (int a = 0; a < f; a++)
                {
                    if (Player.Update(t, keys[a], map) is not State u || u.X != t.X + 3 * sign || !Player.IsAlive(u)) goto failed;
                    t = u;
                }
                if (g.Has(t, map))
                {
                    var shot = new Route(r, t, keys[..f].ToList());
                    answer = shot; return true;
                }
            failed:;
            }
            return false;
        }
        bool Fly(int i, double y, double vy, int releases, bool second, double lo, double hi)
        {
            if (i >= keys.Length || sim >= cap) return false;
            int x = x0 + 3 * sign * (i + 1);
            if ((uint)x >= 800 || (sign > 0 ? x > g.R : x < g.L)) return false;
            for (int a = 0; a < 4; a++)
            {
                bool jump = (a & 1) != 0, rel = (a & 2) != 0;
                if (jump && i > 0 && !second || !jump && (i == 0 || rel && (releases >= maxR || vy >= 0))) continue;
                double speed = jump ? (i == 0 ? -8.5 : -7) : Math.Min(9, vy);
                if (rel) speed *= .45;
                speed += .4;
                keys[i] = arrow | (Input)(a << 2);
                double z = y + speed;
                if (sim >= cap) return false;
                if ((sim++ & 2047) == 0) monitor.Check((int)(work + sim));
                if (g.In(x) && speed > 0)
                {
                    if (g.Half)
                    {
                        var t = g.Y + .5;
                        if (Test(i + 1, p.Y + (t - z), lo, hi)) return true;
                        double v = t - y;
                        if (Math.Round(v) >= 0 && Math.Round(v) <= speed && Test(i + 1, p.Y + (v - Math.Round(v)), lo, hi)) return true;
                    }
                    else if (z >= g.Y - 1 && y <= g.Y + 1)
                    {
                        if (Test(i + 1, (lo + hi) * .5, lo, hi) || Test(i + 1, lo, lo, hi) || Test(i + 1, hi, lo, hi)) return true;
                    }
                }
                double l = lo, h = hi;
                int yl = (int)Math.Ceiling(z + lo - p.Y - .5 - margin), yh = (int)Math.Floor(z + hi - p.Y + .5 + margin);
                while (yl <= yh && !Free(x, yl)) yl++;
                while (yh >= yl && !Free(x, yh)) yh--;
                if (yl > yh) continue;
                l = Math.Max(l, p.Y + (yl - .5 - z));
                h = Math.Min(h, p.Y + (yh + .5 - z));
                if (l > h + margin) continue;
                if (Fly(i + 1, z, speed, (jump ? 0 : releases) + (rel ? 1 : 0), i == 0 || second && !jump, l, h)) return true;
                if (sim >= cap) break;
            }
            return false;
        }
        foreach (var x in Xs(p, residue).OrderBy(t => -sign * t))
        {
            if (sim >= cap) break;
            if (g.Half && !Xs(g).Any(u => u % 3 == x % 3)) continue;
            x0 = x;
            if (Fly(0, p.Y, 0, 0, true, p.Y - .5, p.Y + .5)) break;
        }
        work += sim;
        return answer;
    }

    record Hop(double Y, Input[] Inputs);
    // Enumerate one or two vertical jumps, retaining distinct double-precision landings.
    private List<Hop> Hops(State start, int maxR, int maxF = 75, int cap = 80000)
    {
        var path = new Input[maxF + 3]; var ends = new Dictionary<double, Hop>();
        long work = 0;
        void Add(int n, State t)
        {
            if (!ends.TryGetValue(t.Y, out var e) || e.Inputs.Length > n) ends[t.Y] = new(t.Y, path[..n]);
        }
        void Rec(State s, int i, int n, bool canJump)
        {
            if (Remaining <= 0 || i >= maxF || ends.Count > cap || work >= 2500000) return;
            for (int a = 0; a < 4; a++)
            {
                var k = (Input)(a * 4); bool press = (k & Jump) != 0, rel = (k & Release) != 0;
                if (press && !canJump || rel && !press && (n >= maxR || s.VSpeed >= 0)) continue;
                if (press && i > 0 && s.Y < start.Y - 80) continue;
                work++; if (!ChargeAdjustment()) return;
                if (Player.Update(s, k, map) is not State t || !Player.IsAlive(t) || map.OnWarp(t)) continue;
                path[i] = k;
                if (Ground(t))
                {
                    if (t.Y >= start.RoundedY - 1.5 && t.Y <= start.RoundedY + 1.5)
                    {
                        Add(i + 1, t);
                        for (int j = i + 1; j < Math.Min(i + 4, path.Length); j++)
                        {
                            if (Player.Update(t, Neutral, map) is not State u || u.Y == t.Y || !Ground(u)) break;
                            path[j] = Neutral; Add(j + 1, u); t = u;
                        }
                    }
                }
                else if (i > 0 || press) Rec(t, i + 1, (press ? 0 : n) + (rel ? 1 : 0), i == 0 || (canJump && !press));
            }
        }
        Rec(start, 0, 0, true);
        if (ends.Count <= 3) Excursions(start, ends, Math.Min(maxR, 2));
        return ends.Values.OrderBy(z => z.Inputs.Length).ToList();
    }
    // Under a low spike a stationary jump fails. Try moving sideways before returning.
    private void Excursions(State start, Dictionary<double, Hop> ends, int maxR)
    {
        Input[] path = new Input[92];
        int cost = 0;
        foreach (var side in new[] { Left, Right }) for (int width = 1; width <= 9; width++)
        {
            var back = side == Left ? Right : Left;
            void Finish(State s, int i, int left)
            {
                if (left > 0)
                {
                    for (int j = 0; j < left; j++)
                    {
                        if (Player.Update(s, back, map) is not State t) return;
                        path[i++] = back; s = t;
                    }
                }
                if (s.X != start.X) return;
                for (int j = 0; j <= 4; j++)
                {
                    if (Ground(s) && Math.Abs(s.Y - start.RoundedY) <= 1.5)
                    {
                        if (!ends.TryGetValue(s.Y, out var old) || old.Inputs.Length > i) ends[s.Y] = new(s.Y, path[..i]);
                    }
                    if (Player.Update(s, Neutral, map) is not State t || t.Y == s.Y) break;
                    path[i++] = Neutral; s = t;
                }
            }
            void Rec(State s, int i, int n, bool canJump)
            {
                if (i >= 71 || cost > 1700000) return;
                if (i >= width && s.VSpeed > 0 && s.Y > start.Y - 10 * (width + 3)) Finish(s, i, width);
                for (int v = 0; v <= 3; v++)
                {
                    var key = (Input)(v * 4) | (i < width ? side : Neutral); bool press = (key & Jump) != 0;
                    if (press && !canJump || !press && (i == 0 || v == 2 && (s.VSpeed >= 0 || n >= maxR))) continue;
                    cost++; if (!ChargeAdjustment()) return;
                    if (Player.Update(s, key, map) is not State t || !Player.IsAlive(t) || map.OnWarp(t) || Ground(t) || t.Y >= start.Y + 2) continue;
                    path[i] = key; Rec(t, i + 1, (press ? 0 : n) + (v >> 1), i == 0 || canJump && !press);
                }
            }
            Rec(start, 0, 0, true);
        }
    }
    private State? Apply(State s, IEnumerable<Input> path)
    {
        token.ThrowIfCancellationRequested();
        foreach (var k in path)
        {
            if (adjusting && !ChargeAdjustment()) return null;
            if (map.OnWarp(s) || Player.Update(s, k, map) is not State t || !Player.IsAlive(t)) return null;
            s = t;
        }
        return s;
    }

    // Match forward and reverse adjustments. A matching displacement is never sufficient by itself.
    private List<Input>? Link(State s, double target, int maxR = 3, int cap = 2400)
    {

        if (s.Y == target) return new();
        if (Remaining <= 0) return null;
        var first = Hops(s, maxR);
        if (first.Find(h => h.Y == target) is Hop found) return new(found.Inputs);
        var options = new List<(double, Input[])>();
        foreach (var h in first) options.Add((h.Y - s.Y, h.Inputs));
        if (first.Count < 5000)
        {
            foreach (var offset in new[] { -.44, -.20, .0, .20, .44 })
            {
                var p = s with { Y = s.RoundedY + offset, VSpeed = 0 };
                foreach (var h in Hops(p, maxR)) options.Add((h.Y - p.Y, h.Inputs));
            }
        }
        var dict = options.DistinctBy(k => (k.Item1, k.Item2.Length)).OrderBy(k => k.Item2.Length).ToLookup(k => (long)Math.Round(k.Item1 * 1e9));

        List<Input>? Last(double y, Input[] key)
        {
            token.ThrowIfCancellationRequested();
            foreach (var (d, tail) in dict[(long)Math.Round((target - y) * 1e9)])
            {
                if (Apply(s with { Y = y, VSpeed = 0 }, tail) is State end && end.Y == target)
                {
                    var test = key.Concat(tail).ToList();
                    if (Apply(s, test)?.Y == target) return test;
                }
            }
            return null;
        }
        foreach (var h in first) if (Last(h.Y, h.Inputs) is { } a) return a;
        var seen = new Dictionary<double, (Input[], Input[])>();

        if (Remaining <= 0) return null;
        foreach (var h in first.Take(cap))
        {
            if (seen.Count > 360000) break;
            if (Remaining <= 0) return null;
            foreach (var h2 in Hops(s with { Y = h.Y, VSpeed = 0 }, maxR))
            {
                if (!seen.TryAdd(h2.Y, (h.Inputs, h2.Inputs))) continue;
                if (!dict.Contains((long)Math.Round((target - h2.Y) * 1e9))) continue;
                if (Last(h2.Y, h.Inputs.Concat(h2.Inputs).ToArray()) is { } b) return b;
            }

        }
        if (Remaining > 0 && cap > 0 && first.Count < 3200)
        {
            var opt = options.DistinctBy(a => a.Item1).OrderBy(a => a.Item2.Length).ToArray();
            IEnumerable<(double y, Input[] ks)> Back(double y)
            {
                foreach (var (dy, ks) in opt)
                {
                    double val = y - dy;
                    if (val < s.RoundedY - .5 || val >= s.RoundedY + .5) continue;
                    var u = s with { Y = val, VSpeed = 0 };
                    if (!Ground(u) || (map.GetCollisionTypes(u.X, u.Y, false) & (CollisionType.Solid | CollisionType.Killer)) != 0) continue;
                    if (Apply(u, ks)?.Y == y) yield return (val, ks);
                }
            }
            var ends = Back(target).ToList();

            var extra = new Dictionary<double, (Input[], Input[])>();
            foreach (var (y, last) in ends)
            {
                foreach (var (z, b) in Back(y))
                {
                    if (seen.TryGetValue(z, out var head))
                    {
                        var path = head.Item1.Concat(head.Item2).Concat(b).Concat(last).ToList();
                        if (Apply(s, path)?.Y == target) return path;
                    }
                    extra.TryAdd(z, (b, last));
                }
                if (extra.Count > 260000) break;
            }

            foreach (var (dy, ks) in opt)
            {
                if (ks[0] < Jump) continue;
                double val = target;
                for (int k = 1; k <= 12; k++)
                {
                    val -= dy;
                    if (val < s.RoundedY - .5 || val >= s.RoundedY + .5) break;
                    if (seen.TryGetValue(val, out var pair))
                    {
                        var route = pair.Item1.Concat(pair.Item2).Concat(Enumerable.Repeat(ks, k).SelectMany(q => q)).ToList();
                        if (Apply(s, route)?.Y == target) return route;
                    }
                }
            }
            // Try repeatedly applying a well-behaved short hop to the real state before the two final adjustments.
            foreach (var firstHop in first)
            {
                var u = s; List<Input> prefix = new();
                for (int k = 0; k < 9; k++)
                {
                    var v = Apply(u, firstHop.Inputs);
                    if (v == null || v.Value.Y == u.Y || !Ground(v.Value)) break;
                    u = v.Value; prefix.AddRange(firstHop.Inputs);
                    if (extra.TryGetValue(u.Y, out var end))
                    {
                        var route = prefix.Concat(end.Item1).Concat(end.Item2).ToList();
                        if (Apply(s, route)?.Y == target) return route;
                    }
                    foreach (var (dy, ks) in opt)
                    {
                        if (!extra.TryGetValue(u.Y + dy, out var part)) continue;
                        var route = prefix.Concat(ks).Concat(part.Item1).Concat(part.Item2).ToList();
                        if (Apply(s, route)?.Y == target) return route;
                    }
                }
            }
            foreach (var (y, tail) in extra.Take(8000))
            {
                token.ThrowIfCancellationRequested();
                foreach (var (dy, ks) in opt)
                {
                    if (!seen.TryGetValue(y - dy, out var head)) continue;
                    var path = head.Item1.Concat(head.Item2).Concat(ks).Concat(tail.Item1).Concat(tail.Item2).ToList();
                    if (Apply(s, path)?.Y == target) return path;
                }
            }
        }

        return null;
    }

    record Face(int From, int X, int Y);
    // A wall may set XA even when the destination row no longer touches the wall.
    private List<Face> Faces(Floor p)
    {
        List<Face> walls = new();
        bool Solid(int x, int y) => (map.Collision[x, y] & CollisionType.Solid) != 0;
        for (int x = Math.Max(3, p.L - 28); x <= Math.Min(797, p.R + 28); x++)
            foreach (var dx in new[] { -2, 2, -1, 1 })
            {
                for (int y = Math.Max(9, p.Y - 165); y <= Math.Min(598, p.Y + 8); y++)
                {
                    if (Solid(x, y) || !Solid(x - Math.Sign(dx), y) || Dist(x + dx, y) < 0 ||
                      Math.Abs(Dist(x + dx, y) - p.H) > (p.R - p.L) / 3 + 17) continue;
                    if (!Enumerable.Range(y - 8, 17).Any(z => Dist(x, z) >= 0)) continue;
                    if (walls.Any(w => w.X == x && w.From == (x + dx) % 3 && Math.Abs(w.Y - y) <= 16)) continue;
                    walls.Add(new((x + dx) % 3, x, y));
                }
            }
        return walls;
    }
    private List<Input>? ChangeXA(State start, Floor p, Floor target)
    {
        var choices = Faces(p);
        var attempts = 0;
        List<Input>? Go(State s, List<Input> path, int used)
        {
            int phase = s.X % 3;
            if (phase == target.L % 3)
            {
                foreach (var g in new[] { 6, 12 })
                    if (Find(new[] { s }, target, 600000, g, 4, 140, false, 0, 2) is Route done)
                        return path.Concat(done.Moves).ToList();
                return null;
            }
            if (Remaining <= 0) return null;
            foreach (var point in choices.Where(t => t.From == phase && (used & (1 << (t.X % 3))) == 0)
               .OrderByDescending(t => t.X % 3 == target.L % 3).ThenBy(t => Math.Abs(t.X - s.X) + Math.Abs(t.Y - s.Y)))
            {
                foreach (var k in new[] { 1, 2, 8 })
                {
                    if (attempts++ >= 20) return null;
                    var touch = new Floor(point.X, point.X, point.Y, 0, false, false, true);
                    if (Find(new[] { s }, touch, 550000, k == 1 ? 6 : 10, 5, 128, false, 0, k) is not Route mid) continue;

                    if (Go(mid.End, path.Concat(mid.Moves).ToList(), used | 1 << phase) is { } final) return final;
                }
            }
            return null;
        }
        return Go(start, new(), 0);
    }

    private List<Input>? Walk(State start, Floor p, int x)
    {
        var s = start; var path = new List<Input>();
        while (s.X != x)
        {
            if (path.Count > 120 || !p.In(s.X)) return null;
            Input k = x > s.X ? Right : Left;
            if (Player.Update(s, k, map) is not State t || t.X == s.X || Math.Abs(t.Y - p.Y) > 1.5) return null;
            s = t; path.Add(k);
        }
        return path;
    }
    // To turn back underneath an upper floor, step off its far edge first.
    // Otherwise the horizontal estimate can keep the queue on top of the wall.
    private Route? Drop(State start, Floor platform, Floor target, Input side)
    {
        List<Input> path = new();
        State state = start;
        for (int j = 0; j <= (platform.R - platform.L) / 3 + 2; j++)
        {
            if (Player.Update(state, side, map) is not State next || next.X == state.X || !Player.IsAlive(next)) return null;
            path.Add(side);
            state = next;
            if (platform.In(state.X) || Ground(state)) continue;
            for (int k = 0; k < 12; k++)
            {
                if (Player.Update(state, Neutral, map) is not State falling || !Player.IsAlive(falling) || Ground(falling)) break;
                path.Add(Neutral);
                state = falling;
            }
            if (Find(new[] { state }, target, 160000, 6, 4, 180, false, 0, 1) is not Route down) return null;
            path.AddRange(down.Moves);
            return new(start, down.End, path);
        }
        return null;
    }
    // Search from the current landing first or infer a launch interval in a straight corridor.
    private Route? Get(int i, State start)
    {
        var p = course[i - 1]; var g = course[i];

        Route? Connect(Route shot)
        {

            var path = Walk(start, p, shot.Start.X);
            if (path == null)
            {
                var x = shot.Start.X;
                var local = new Floor(x, x, p.Y, Dist(x, p.Y));
                if (Find(new[] { start }, local, 110000, 8, 3, 100, false, 0, 1, false) is Route easy) path = easy.Moves;
                if (path == null) foreach (int r in new[] { 1, 2, 8 })
                {
                    if (Find(new[] { start }, local, 900000, 8, 5, 100, false, 0, r) is Route u) { path = u.Moves; break; }
                }
                if (path == null) path = ChangeXA(start, p, local);
                if (path == null) { return null; }
            }
            if (Apply(start, path) is not State z || !Ground(z)) return null;
            if (Apply(z, shot.Moves) is State free && g.Has(free, map)) return new(start, free, path.Concat(shot.Moves).ToList());

            List<Input>? align;
            adjusting = true;
            try
            {
                align = Link(z, shot.Start.Y, 2, 0) ?? Link(z, shot.Start.Y, 3, 0) ?? Link(z, shot.Start.Y, 4, 800);
            }
            finally { adjusting = false; }
            if (align == null) return null;
            path.AddRange(align);
            path.AddRange(shot.Moves);
            if (Apply(start, path) is State t && g.Has(t, map)) return new(start, t, path);
            return null;
        }
        if (i > 1 && !p.Half && !g.Half && g.Y - p.Y >= 48)
        {
            var prior = course[i - 2];
            Input side = prior.R < p.L && g.R < p.L ? Right : prior.L > p.R && g.L > p.R ? Left : Neutral;
            if (side != Neutral && Drop(start, p, g, side) is Route descent) return descent;
        }
        if (!p.Half && Tunnel(p, g, -1, 85000) is Route straight)
        {
            if ((g.Half || start.X % 3 == straight.Start.X % 3 || Math.Abs(straight.Start.Y - p.Y) > .48) && Connect(straight) is Route v) return v;
            if (g.Half || Math.Abs(straight.Start.Y - p.Y) > .48) return null;
        }
        if (!g.Half)
        {
            foreach (var (grid, weight, max, rel) in new[] { (6, 4, 450000, 1), (10, 5, 500000, 2), (8, 3, 1400000, 8), (12, 8, 850000, 3) })
            {
                if (Find(new[] { start }, g, max, grid, weight, 200, false, 0, rel) is Route r) return r;
            }
        }
        if (!p.Half)
        {
            if (!g.Half && p.R - p.L >= 60)
            {
                foreach (int res in new[] { start.X % 3, -1 })
                {
                    var src = Seeds(p, 5, res);
                    if (Find(src, g, 500000, 10, 5, 180, false) is Route first && Connect(first) is Route next) return next;
                }
            }
            foreach (var (cnt, grid, weight, max, r) in new[] { (-1, 50, 4, 650000, 1), (10, 6, 4, 450000, 2), (10, 10, 4, 950000, 3), (10, 8, 3, 1600000, 8) })
            {
                var src = Seeds(p, Math.Abs(cnt), -1);
                if (cnt < 0) src = src.Where(s => s.Y == p.Y - .5);
                if (Find(src, g, max, grid, weight, 170, true, 0, r) is Route shot && Connect(shot) is Route v) return v;
            }
        }
        return null;
    }
}
