using System.Buffers;

namespace Jump_Bruteforcer;

internal sealed partial class PlatformReach
{
    // Tenths of a pixel keep gravity, both jumps and normal terminal speed
    // integral. Bounds include the half-pixel at either end of a rounded row.
    private const int Scale = 10, Half = Scale / 2;
    private const int Gravity = (int)(Scale * PhysicsParams.GRAVITY);
    private const int Terminal = (int)(Scale * PhysicsParams.MAX_VSPEED);
    private const int Single = (int)(Scale * PhysicsParams.SJUMP_VSPEED);
    private const int DoubleJump = (int)(Scale * PhysicsParams.DJUMP_VSPEED);
    private const int Speeds = 2 + 2 * Terminal / Gravity;
    private readonly record struct Flight(int Id, int Top, int Bottom, int Speed, bool Air, int Time);
    private readonly Queue<Flight> pending = new();
    private readonly bool constrainRise;
    internal int Visits { get; private set; }

    // A second, optional screen after Steps. Track the best height for each
    // velocity band, separately before and after spending the double jump.
    // This relaxation can both merge and invent states. Uncertain cases must
    // keep the actual planner, including when the reference flight fails.
    internal int Fly(State start, State goal, int radius, int left, int right, int limit, int mask = 7, bool allowClipping = true)
    {
        token.ThrowIfCancellationRequested();
        Visits = 0;
        if (!Supported || runs.Count > 32_768 || (uint)start.X >= Width || start.X < left || start.X > right ||
            (uint)goal.X >= Width || limit < 0) return -1;
        pending.Clear();
        int length = 2 * Speeds * runs.Count;
        short[] high = ArrayPool<short>.Shared.Rent(length);
        try
        {
            high.AsSpan(0, length).Fill(short.MaxValue);
            for (int i = first[start.X]; i < first[start.X + 1]; i++)
            {
                Run run = runs[i];
                if (run.Top > start.RoundedY || run.Bottom < start.RoundedY) continue;
                int v = (int)Math.Floor(Scale * Math.Clamp(start.VSpeed, -PhysicsParams.MAX_VSPEED, PhysicsParams.MAX_VSPEED));
                // The starting state already includes its previous motion.
                Enqueue(i, (int)Math.Floor(start.Y * Scale), (int)Math.Ceiling(start.Y * Scale),
                    v, (start.Flags & Bools.CanDJump) != 0, 0);
                break;
            }
            while (pending.TryDequeue(out var a))
            {
                if ((Visits++ & 511) == 0) token.ThrowIfCancellationRequested();
                if (Visits > 300_000) return -1;
                Run run = runs[a.Id];
                if (Math.Abs(run.X - goal.X) <= radius && goal.RoundedY * Scale + Half >= a.Top &&
                    goal.RoundedY <= run.Bottom && (mask & (1 << (run.X % Walk))) != 0) return a.Time;
                if (a.Time >= limit) continue;

                // Drop to a reachable foothold for free. Contact can restore
                // the jump before the actor settles, even with Air == false.
                if (run.LastReset * Scale + Half >= a.Top)
                    Advance(a, Math.Max(a.Top, Math.Min(run.Reset, run.LastReset) * Scale - Half), run.LastReset * Scale + Half, Single, true);
                if (boosts?[a.Id] is { } contact)
                    foreach (var b in contact)
                    {
                        var to = runs[b.Target];
                        if (a.Top > b.Bottom * Scale + Half || to.X < left || to.X > right) continue;
                        int y = Math.Max(a.Top, b.Top * Scale - Half);
                        // Generously keep both the impulse and an air jump.
                        Offer(b.Target, y - Terminal + Gravity, b.Bottom * Scale + Half,
                            -Terminal + Gravity, true, a.Time + 1);
                    }
                if (a.Air) Advance(a, a.Top, run.Bottom * Scale + Half, DoubleJump, false);
                Advance(a, a.Top, a.Bottom, a.Speed, a.Air);
            }
            return Unreached;
        }
        finally
        {
            ArrayPool<short>.Shared.Return(high);
        }

        void Advance(Flight a, int top, int bottom, int speed, bool air)
        {
            int v = Math.Min(Terminal, speed) + Gravity;
            int height = top + v;
            // In-place ascent matters when emerging from a vertical shaft.
            if (v < 0) Offer(a.Id, height, bottom, v, air, a.Time + 1);
            for (int i = links[a.Id]; i < links[a.Id + 1]; i++)
            {
                Edge e = edges[i];
                if (e.LastRow * Scale + Half < top) continue;
                Run b = runs[e.Target];
                if (b.X < left || b.X > right) continue;
                Offer(e.Target, height, Math.Min(bottom, e.LastRow * Scale + Half), v, air, a.Time + 1);
            }
        }

        void Offer(int id, int height, int from, int v, bool air, int time)
        {
            Run r = runs[id];
            int ceiling = r.Top * Scale - Half, bottom = r.Bottom * Scale + Half;
            int top = Math.Max(ceiling, height);
            if (top > bottom)
            {
                if (r.LastReset < 0 || top > bottom + v) return;
                top = r.Bottom * Scale - Half;
                v = 0;
                air = true;
            }
            // A low passage cannot store full upward speed for its exit.
            // Allow one velocity band of slack. Snapping onto one-way
            // platforms or moving through water can break this relation.
            if (allowClipping && constrainRise && v < 0)
            {
                v = Math.Min(0, Math.Max(v, ceiling - from - Gravity));
                if (v < 0) bottom = Math.Min(bottom, from + v + Gravity);
            }
            Enqueue(id, top, bottom, v, air, time);
        }

        void Enqueue(int id, int top, int bottom, int v, bool air, int time)
        {
            int offset = (id * 2 + (air ? 1 : 0)) * Speeds;
            int key = offset + (v + Terminal) / Gravity;
            if (high[key] <= top) return;
            // Earlier arrivals with more lift can cover slower bands.
            for (int j = key; j < offset + Speeds && high[j] > top; j++) high[j] = (short)top;
            pending.Enqueue(new(id, top, bottom, v, air, time));
        }
    }
}
