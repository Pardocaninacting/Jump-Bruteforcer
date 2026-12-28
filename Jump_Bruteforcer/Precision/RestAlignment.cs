using System.Numerics;

namespace Jump_Bruteforcer.Precision;

// Bounded preparation for a passage, when repeated releases are allowed.
// Each jump ends at rest, so only the exact float height crosses a boundary.
internal static class RestAlignment
{
    private sealed record Link(Link? Parent, uint Cuts, int End, int Actions);

    internal static List<Input>? Find(AlignmentColumn column, float start, float target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (start == target) return new();
        var layer = new Dictionary<float, Link> { [start] = new(null, 0, 0, 0) };
        var seen = new HashSet<float>();
        const int maxWork = 8_000_000;
        int work = 0;
        for (int jumps = 1; jumps <= 3 && layer.Count != 0; jumps++)
        {
            seen.UnionWith(layer.Keys);
            var next = new Dictionary<float, Link>();
            foreach (var (height, parent) in layer)
            {
                Explore(height, AlignmentColumn.Launch(true), 0, 0, 0);
                if (work >= maxWork) break;

                void Explore(float y, float v, int frame, uint cuts, int count)
                {
                    while (frame < 96 && work < maxWork)
                    {
                        if ((++work & 4095) == 0) token.ThrowIfCancellationRequested();
                        if (v < 0 && count < 4 && frame < 32)
                        {
                            float cutY = y, cutV = v;
                            if (column.Step(ref cutY, ref cutV, true))
                                Explore(cutY, cutV, frame + 1, cuts | (1u << frame), count + 1);
                        }
                        if (!column.Step(ref y, ref v, false)) return;
                        frame++;
                        if (v != 0 || !column.Stable(y)) continue;
                        if (seen.Contains(y) || MathF.Round(y) != MathF.Round(target)) return;
                        int end = parent.End + frame, actions = parent.Actions + count + 1;
                        if (!next.TryGetValue(y, out var old) || (end, actions).CompareTo((old.End, old.Actions)) < 0)
                            next[y] = new(parent, cuts, end, actions);
                        return;
                    }
                }
            }
            if (next.TryGetValue(target, out var win))
            {
                var inputs = new Input[win.End];
                for (var step = win; step.Parent != null; step = step.Parent)
                {
                    inputs[step.Parent.End] |= Input.Jump;
                    for (uint mask = step.Cuts; mask != 0; mask &= mask - 1)
                        inputs[step.Parent.End + BitOperations.TrailingZeroCount(mask)] |= Input.Release;
                }
                return inputs.ToList();
            }
            if (work >= maxWork) break;
            layer = next;
        }
        return null;
    }
}
