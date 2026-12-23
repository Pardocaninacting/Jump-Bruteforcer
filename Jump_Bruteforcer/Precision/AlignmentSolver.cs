using static Jump_Bruteforcer.Input;

namespace Jump_Bruteforcer.Precision;

internal sealed record AlignmentJump(int Number, string Kind, int Press, int Release, int End, double EndY)
{
    public string ExactEndY => AlignmentSolver.FormatY(EndY);
}
internal readonly record struct AlignmentFrame(float Y, float Speed, bool AtRest);
internal sealed record AlignmentResult(List<Input> Inputs, List<AlignmentJump> Jumps, List<AlignmentFrame> Frames)
{
    // The last wait is already shown as the frame of the stable landing.
    public string Notation(bool restOnly)
    {
        var parts = new List<string>();
        int previousRelease = 0;
        foreach (var jump in Jumps)
        {
            if (!restOnly && previousRelease > 0)
                parts.Add($"{jump.Press - previousRelease}p");
            parts.Add($"{jump.Release - jump.Press + 1}f");
            previousRelease = jump.Release;
        }
        return string.Join(restOnly ? " → " : " ", parts);
    }
}
internal readonly record struct AlignmentProgress(int Presses, int Explored);

/// <summary>
/// Each layer costs one press, including air jumps. A node means "press on the
/// next frame", never just "arrive at this Y". That press overwrites velocity,
/// and the floor probe determines which jump it is. Only enqueue legal presses
/// after a release, so the exact binary32 Y is a sufficient key in this model.
/// </summary>
internal static class AlignmentSolver
{
    // For map coordinates >= 1, binary32 has at most 23 fractional digits.
    internal static string FormatY(double value) =>
        value.ToString("F23", System.Globalization.CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
    private sealed record Link(Link? Parent, int Hold, int Frames);

    public static AlignmentResult? Solve(CollisionMap map, int x, float start, float target,
        bool restOnly = false, CancellationToken cancellation = default,
        IProgress<AlignmentProgress>? progress = null)
    {
        cancellation.ThrowIfCancellationRequested();
        var column = new AlignmentColumn(map, x, start, target);
        if (start == target) return new(new(), new(), new() { new(start, 0, true) });

        var visited = new HashSet<float>();
        var current = new Dictionary<float, Link> { [start] = new(null, 0, 0) };
        var next = new Dictionary<float, Link>();
        for (int depth = 1; current.Count != 0; depth++)
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Report(new(depth, visited.Count));
            visited.UnionWith(current.Keys);
            Link? win = null;
            int processed = 0;
            foreach (var (launchY, parent) in current)
            {
                if ((processed++ & 255) == 0) cancellation.ThrowIfCancellationRequested();
                bool first = column.Ground(launchY);
                float apexY = launchY, apexV = AlignmentColumn.Launch(first);
                // Reuse the uncut ascent. Once speed becomes nonnegative, all
                // later release times give the same trajectory with less freedom.
                for (int hold = 1; ; hold++)
                {
                    float y = apexY, v = apexV;
                    float previousStop = float.NaN;
                    for (int frame = hold; ; frame++)
                    {
                        if (!column.Step(ref y, ref v, frame == hold)) break;
                        // A rounded contact can alternate between zero and +gravity
                        // at the same height. No new launch is gained by repeating it.
                        if (v == 0 && y == previousStop) break;
                        if (v == 0) previousStop = y;
                        int elapsed = parent.Frames + frame;
                        bool stable = v == 0 && column.Stable(y);
                        if (stable && y == target)
                        {
                            if (win == null || elapsed < win.Frames) win = new(parent, hold, elapsed);
                            break;
                        }
                        if (win == null && (restOnly ? stable : first || column.Ground(y)) &&
                            !visited.Contains(y) && (!next.TryGetValue(y, out var old) || elapsed < old.Frames))
                        {
                            next[y] = new(parent, hold, elapsed);
                        }
                        if (stable) break;
                    }
                    if (apexV >= 0 || !column.Step(ref apexY, ref apexV, false)) break;
                }
            }
            if (win != null) return Replay(column, start, target, win, restOnly);
            (current, next) = (next, current);
            next.Clear();
        }
        return null;
    }

    private static AlignmentResult Replay(AlignmentColumn column, float start, float target,
        Link end, bool restOnly)
    {
        var path = new Stack<Link>();
        for (var node = end; node.Parent != null; node = node.Parent) path.Push(node);
        var keys = new List<Input>(end.Frames);
        var jumps = new List<AlignmentJump>();
        var frames = new List<AlignmentFrame>(end.Frames + 1) { new(start, 0, true) };
        float y = start, v = 0;
        bool doubleAvailable = true;
        foreach (var link in path)
        {
            bool ground = column.Ground(y), stable = v == 0 && column.Stable(y);
            if ((!ground && !doubleAvailable) || (restOnly && !stable))
                throw new InvalidOperationException("Invalid launch during replay.");
            int press = keys.Count + 1, release = press + link.Hold - 1;
            v = AlignmentColumn.Launch(ground);
            doubleAvailable = ground;
            for (int t = press; t <= link.Frames; t++)
            {
                keys.Add((t == press ? Jump : Neutral) | (t == release ? Release : Neutral));
                if (!column.Step(ref y, ref v, t == release))
                    throw new InvalidOperationException($"Replay stopped at frame {t}.");
                frames.Add(new(y, v, v == 0 && column.Stable(y)));
            }
            jumps.Add(new(jumps.Count + 1, stable ? "Ground" : ground ? "Early" : "Double",
                press, release, link.Frames, y));
        }
        if (y != target || v != 0 || !column.Stable(y))
            throw new InvalidOperationException("Replay did not stabilize at the target.");
        return new(keys, jumps, frames);
    }
}
