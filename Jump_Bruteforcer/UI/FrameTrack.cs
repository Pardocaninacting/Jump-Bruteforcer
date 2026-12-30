using static Jump_Bruteforcer.UI.UiText;
using Jump_Bruteforcer.Precision;
using System.Globalization;
using System.Windows;
using static Jump_Bruteforcer.Input;

namespace Jump_Bruteforcer.UI;

internal enum FrameFilter { JumpOrRelease, Press, Release, Both, Change, XAlignChange }

/// <summary>Frame zero is the starting state. Each following index is the end of one input frame.</summary>
internal sealed class FrameTrack
{
    private readonly IReadOnlyList<Input> inputs;
    public IList<Point> Points { get; }
    public AlignmentResult? Alignment { get; }
    public GoalTiming? Timing { get; }
    public PhysicsMode Physics { get; }
    private readonly byte? appleStart;
    internal byte? AppleTick => appleStart is byte start ? AppleClock.At(start, Math.Max(0, Frame - 1)) : null;
    public (float Min, float Max) RestBand { get; }
    private readonly string label;
    private readonly SolutionCandidate? candidate;
    public string Label => candidate?.FormatLabel(Current) ?? label;
    public string ReferenceLabel { get; } = "";
    public int Count => inputs.Count;
    public int Frame { get; private set; }
    public Input Keys(int frame) => frame == 0 ? Neutral : inputs[frame - 1];
    public Input[] Lanes { get; }
    public int[] Events { get; private set; } = Array.Empty<int>();
    public FrameFilter Filter { get; private set; }
    public int EventsReached
    {
        get
        {
            int index = Array.BinarySearch(Events, Frame);
            return index < 0 ? ~index : index + 1;
        }
    }

    public int Next(int direction)
    {
        int index = EventsReached;
        if (direction < 0)
        {
            index--;
            if (index >= 0 && Events[index] == Frame) index--;
        }
        return (uint)index < Events.Length ? Events[index] : 0;
    }

    internal FrameTrack(SolutionCandidate route)
        : this(route.Inputs, route.Points, "")
    {
        candidate = route;
        Timing = route.Timing;
        Physics = route.Physics;
        appleStart = route.AppleStart;
        ReferenceLabel = $"#{route.Index}  {route.Frames}f" + (route.FrameDelta > 0 ? $" (+{route.FrameDelta}f)" : "");
    }

    internal FrameTrack(AlignmentResult result, int x, AlignmentColumn column, string notation)
        : this(result.Inputs, result.Frames.Select(f => new Point(x, f.Y)).ToArray(), notation)
    {
        Physics = PhysicsMode.Float32;
        Alignment = result;
        float target = result.Frames[^1].Y;
        int arrival = result.Frames.FindIndex(f => f.Y == target);
        int settled = result.Frames.FindIndex(f => f.Y == target && f.AtRest);
        Timing = new GoalTiming(arrival, settled < 0 ? null : settled);
        RestBand = FindRestBand(column, result.Frames[^1].Y);
    }

    internal FrameTrack(PhaseTrail prefix,string label)
        : this(prefix.Keys!,prefix.Points!,label) { Physics=prefix.Physics; }

    internal FrameTrack(IReadOnlyList<Input> keys, IList<Point> points, string label)
    {
        if (keys.Count + 1 != points.Count)
            throw InvalidArgument("Error.Inputs");
        inputs = keys;
        Points = points;
        this.label = label;
        Lanes = keys.Any(k => (k & (NudgeLeft | NudgeRight)) != 0)
            ? new[] { Left, Right, Jump, Input.Release, NudgeLeft, NudgeRight }
            : new[] { Left, Right, Jump, Input.Release };
        SetFilter(FrameFilter.JumpOrRelease);
    }

    public void Seek(int frame) => Frame = Math.Clamp(frame, 0, Count);

    public int XAlign(int frame) => CoordinateText.XAlign((int)Points[frame].X);

    // A route can cross itself or wait in place. Prefer the closest time on a tie.
    internal int NearestFrame(IList<Point> positions, Point cursor)
    {
        int nearest = Frame;
        double distance = double.MaxValue;
        for (int i = 0; i < positions.Count; i++)
        {
            double d = (cursor - positions[i]).LengthSquared;
            if (d < distance || (d == distance && Math.Abs(i - Frame) < Math.Abs(nearest - Frame)))
            {
                nearest = i;
                distance = d;
            }
        }
        return nearest;
    }

    public bool TryResolveFrame(string text, out int frame)
    {
        frame = Frame;
        var value = text.AsSpan().Trim();
        if (value.IsEmpty) return false;
        char prefix = value[0];
        bool relative = prefix is '+' or '-' or '−';
        if (relative || prefix is 'F' or 'f') value = value[1..];
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return false;
        long destination = relative ? Frame + (prefix == '+' ? (long)number : -number) : number;
        if (destination < 0 || destination > Count) return false;
        frame = (int)destination;
        return true;
    }

    public void SetFilter(FrameFilter filter)
    {
        Filter = filter;
        Events = Enumerable.Range(1, Count).Where(i => filter switch
        {
            FrameFilter.Press => (Keys(i) & Jump) != 0,
            FrameFilter.Release => (Keys(i) & Input.Release) != 0,
            FrameFilter.Both => (Keys(i) & (Jump | Input.Release)) == (Jump | Input.Release),
            FrameFilter.Change => Keys(i) != Keys(i - 1),
            FrameFilter.XAlignChange => XAlign(i) != XAlign(i - 1),
            _ => (Keys(i) & (Jump | Input.Release)) != 0
        }).ToArray();
    }

    // Nonnegative floats have monotonically increasing bit patterns. Within one rounded
    // row, ground contact becomes stable once gravity would move the player into the floor.
    private static (float, float) FindRestBand(AlignmentColumn column, float target)
    {
        float row = MathF.Round(target);
        int low = BitConverter.SingleToInt32Bits(Math.Max(0, row - .5f));
        int high = BitConverter.SingleToInt32Bits(row + .5f);
        int hit = BitConverter.SingleToInt32Bits(target);
        bool InBand(int bits)
        {
            float y = BitConverter.Int32BitsToSingle(bits);
            return MathF.Round(y) == row && column.Stable(y);
        }
        int right = hit;
        while (low < right)
        {
            int mid = low + (right - low) / 2;
            if (InBand(mid)) right = mid;
            else low = mid + 1;
        }
        while (hit < high)
        {
            int mid = hit + (high - hit + 1) / 2;
            if (InBand(mid)) hit = mid;
            else high = mid - 1;
        }
        return (BitConverter.Int32BitsToSingle(low), BitConverter.Int32BitsToSingle(high));
    }
}
