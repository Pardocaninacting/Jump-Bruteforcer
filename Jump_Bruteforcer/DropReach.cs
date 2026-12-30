using System.Buffers;

namespace Jump_Bruteforcer;

internal sealed partial class PlatformReach
{
    // A column can be reachable, yet impossible to leave slowly enough.
    // Keep both ends of the Y interval for each speed and jump resource.
    // No time limit is imposed on this relaxation. Only a drained queue
    // may exclude a direct connection. A limit or ambiguity keeps the plan.
    internal enum Passage { Unknown, Open, Separated }
    internal readonly record struct DropCheck(Passage Result, int Visits, int Deepest, int LeftAir, int RightAir);
    private struct Envelope { internal int Top, Bottom; internal bool Seen, Pending; }
    private readonly record struct Resource(int Floor, int Last, int WaterTop, int WaterBottom, int Head, int Landing);
    private const int Unit = 1000, BandSize = 100, Slack = 101;
    private const int Tick = Gravity, TerminalBand = Terminal, JumpBand = Single, AirBand = DoubleJump;
    private const int Bins = 2 * TerminalBand + Tick + 1;
    private const int Stride = Bins * 2;

    internal DropCheck Descent(CollisionMap map, State start, State goal, int radius, int left, int right,
        int visitLimit = 75_000)
    {
        token.ThrowIfCancellationRequested();
        left = Math.Max(0, left);
        right = Math.Min(Width - 1, right);
        int visits = 0, deepest = -1, airLeft = Width, airRight = -1;
        DropCheck Result(Passage outcome) => new(outcome, visits, deepest, airLeft, airRight);
        if (!Supported || map.HasApples || map.HasVines || map.JtoolPhysics ||
            start.X < left || start.X > right || goal.X < left || goal.X > right ||
            ((start.Flags | goal.Flags) & (Bools.ParentInvertedGravity | Bools.InvertedGravity)) != 0 ||
            !double.IsFinite(start.VSpeed) || !double.IsFinite(start.Y)) return Result(Passage.Unknown);

        int origin = first[left], size = first[right + 1] - origin;
        if (size is <= 0 or > 4096) return Result(Passage.Unknown);
        var resource = new Resource[size];
        var usedFloor = new bool[size];
        var grid = map.Collision;
        for (int i = 0; i < size; i++)
        {
            if ((i & 63) == 0) token.ThrowIfCancellationRequested();
            var r = runs[origin + i];
            int floor = Height + 1, last = -1, upper = Height + 1, lower = -1;
            int x = r.X;
            for (int y = r.Top; y <= Math.Min(Height - 1, r.Bottom + 1); y++)
            {
                var flags = grid[x, y];
                if ((flags & (CollisionType.Water2 | CollisionType.CatharsisWater)) != 0)
                {
                    upper = Math.Min(upper, y - 1);
                    lower = y;
                }
                if ((flags & (CollisionType.Solid | CollisionType.Water1 | CollisionType.Water3 | CollisionType.Platform)) == 0)
                    continue;
                floor = Math.Min(floor, y - ((flags & CollisionType.Platform) != 0 ? 4 : 1));
                last = y;
            }
            // Both the probe and snap can lie outside the colliding rows.
            foreach (var p in map.Platforms)
            {
                if (p.bbox is not { } b) return Result(Passage.Unknown);
                if (x < b.rect.Left || x > b.rect.Right || b.rect.Top - 4 > r.Bottom || b.rect.Bottom < r.Top)
                    continue;
                floor = Math.Min(floor, Math.Min(p.Y - 9, (int)b.rect.Top - 4));
                last = Math.Max(last, (int)b.rect.Bottom);
            }
            // Collision resolution may stop vertical motion at the first
            // solid in the old column, then finish in an adjacent one.
            // Only the final position must avoid the intermediate killers.
            // Search across a whole possible step on both sides of the run.
            int head = -1, landing = -1;
            for (int y = r.Top - 1; y >= Math.Max(0, r.Top - 9); y--)
                if ((grid[x, y] & CollisionType.Solid) != 0) { head = (y + 1) * Unit; break; }
            for (int y = r.Bottom + 1; y <= Math.Min(Height - 1, r.Bottom + 10); y++)
                if ((grid[x, y] & CollisionType.Solid) != 0) { landing = (y - 1) * Unit; break; }

            resource[i] = new(Math.Max(r.Top, floor) * Unit - 500, Math.Min(r.Bottom, last) * Unit + 500,
                upper * Unit - 500, lower * Unit + 500, head, landing);
        }

        int length = size * Stride;
        var bounds = ArrayPool<Envelope>.Shared.Rent(length);
        var pending = new Queue<int>();
        bool arrived = false;
        try
        {
            Array.Clear(bounds, 0, length);
            for (int id = first[start.X]; id < first[start.X + 1]; id++)
            {
                if (runs[id].Top > start.RoundedY || runs[id].Bottom < start.RoundedY) continue;
                Offer(id, (int)Math.Floor(start.Y * Unit), (int)Math.Ceiling(start.Y * Unit),
                    (int)Math.Round(Math.Clamp(start.VSpeed, -PhysicsParams.MAX_VSPEED, PhysicsParams.MAX_VSPEED) * Scale), start.Flags.HasFlag(Bools.CanDJump));
            }
            if (pending.Count == 0) return Result(Passage.Unknown);
            while (pending.TryDequeue(out int key))
            {
                if (arrived) return Result(Passage.Open);
                if ((visits & 255) == 0) token.ThrowIfCancellationRequested();
                if (visits >= visitLimit) return Result(Passage.Unknown);
                visits++;
                int index = key / Stride, id = index + origin, band = key % Stride;
                bool air = band >= Bins;
                int v = band % Bins - TerminalBand;
                ref var env = ref bounds[key];
                env.Pending = false;
                int top = env.Top, bottom = env.Bottom;
                var hit = resource[index];

                // Gravity advances by four bands. Rounding a release adds
                // at most 0.05 and keeps 45% of the previous error. The
                // extra 0.001 px includes Float32 position storage.
                Move(id, top, bottom, Math.Min(v, TerminalBand) + Tick, air);
                if (v <= 0) Move(id, top, bottom, Released(v), air);
                if (air || top <= hit.WaterBottom && bottom >= hit.WaterTop)
                {
                    Move(id, top, bottom, AirBand + Tick, false);
                    Move(id, top, bottom, Released(AirBand), false);
                }
                // Water 2 can cap falling speed and allows a jump there.
                // It cannot replenish a spent jump for later use on land.
                if (top <= hit.WaterBottom && bottom >= hit.WaterTop)
                    Offer(id, hit.WaterTop, hit.WaterBottom, 20, air);

                if (!usedFloor[index])
                {
                    usedFloor[index] = true;
                    // Generously make every support in this run available.
                    if (hit.Floor <= hit.Last)
                    {
                        Move(id, hit.Floor, hit.Last, JumpBand + Tick, true);
                        Move(id, hit.Floor, hit.Last, Released(JumpBand), true);
                        Stop(id, hit.Floor - Unit, hit.Last, true);
                    }
                    if (hit.Landing >= 0)
                        Stop(id, hit.Landing - 1500, hit.Landing + 500, true);
                }
                if (hit.Head >= 0 && top <= hit.Head + 10000)
                    Stop(id, hit.Head - 500, hit.Head + 1500, air);
            }
            return Result(arrived ? Passage.Open : Passage.Separated);
        }
        finally
        {
            ArrayPool<Envelope>.Shared.Return(bounds);
        }

        static int Released(int v) => (int)Math.Round(v * PhysicsParams.RELEASE_MULTIPLIER) + Tick;

        void Stop(int id, int top, int bottom, bool air)
        {
            Offer(id, top, bottom, 0, air);
            for (int n = links[id]; n < links[id + 1]; n++)
                Offer(edges[n].Target, top, bottom, 0, air);
        }
        void Move(int id, int top, int bottom, int speed, bool air)
        {
            int a = top + speed * BandSize - Slack, b = bottom + speed * BandSize + Slack;
            Offer(id, a, b, speed, air);
            for (int n = links[id]; n < links[id + 1]; n++)
                Offer(edges[n].Target, a, b, speed, air);
        }
        void Offer(int id, int top, int bottom, int speed, bool air)
        {
            if ((uint)(id - origin) >= size) return;
            var r = runs[id];
            top = Math.Max(top, r.Top * Unit - 500);
            bottom = Math.Min(bottom, r.Bottom * Unit + 500);
            if (top > bottom) return;
            int key = (id - origin) * Stride + (air ? Bins : 0) + TerminalBand + speed;
            ref var b = ref bounds[key];
            if (b.Seen)
            {
                if (top >= b.Top && bottom <= b.Bottom) return;
                top = Math.Min(top, b.Top);
                bottom = Math.Max(bottom, b.Bottom);
            }
            b.Seen = true;
            b.Top = top;
            b.Bottom = bottom;
            if (!b.Pending) { b.Pending = true; pending.Enqueue(key); }
            deepest = Math.Max(deepest, bottom);
            if (air) { airLeft = Math.Min(airLeft, r.X); airRight = Math.Max(airRight, r.X); }
            // Any arrival speed or jump status may be useful, even when
            // the current planner would only accept a stationary one.
            if (Math.Abs(r.X - goal.X) <= radius && top <= goal.RoundedY * Unit + 500 &&
                bottom >= goal.RoundedY * Unit - 500 && goal.RoundedY >= r.Top && goal.RoundedY <= r.Bottom)
                arrived = true;
        }
    }
}
