namespace Jump_Bruteforcer.UI;

// The main cursor always uses the active route's frame numbers. The reference is read-only.
internal sealed class RouteComparison
{
    public FrameTrack Reference { get; }
    public int Offset { get; }
    public int? FirstInput { get; }
    public int? FirstPosition { get; }
    public int? ReferenceFrame(int frame) =>
        (uint)(frame + Offset) <= Reference.Count ? frame + Offset : null;

    public RouteComparison(FrameTrack active, FrameTrack reference, int offset)
    {
        Reference = reference;
        Offset = offset;
        // Outside the overlap a route has no sample, not a neutral input or a held position.
        for (int a = Math.Max(0, -offset); a <= Math.Min(active.Count, reference.Count - offset); a++)
        {
            int b = a + offset;
            if (a > 0 && b > 0 && active.Keys(a) != reference.Keys(b)) FirstInput ??= a;
            if (active.Points[a] != reference.Points[b]) FirstPosition ??= a;
            if (FirstInput != null && FirstPosition != null) break;
        }
    }

    public static int[] Offsets(FrameTrack active, FrameTrack reference)
    {
        static IEnumerable<int> Presses(FrameTrack track) =>
            Enumerable.Range(1, track.Count).Where(i => (track.Keys(i) & Input.Jump) != 0);
        return Presses(active).Zip(Presses(reference), (a, b) => b - a).Prepend(0).ToArray();
    }
}
