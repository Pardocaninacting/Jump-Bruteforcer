using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;
using System.Windows;
using static Jump_Bruteforcer.Input;

namespace TestBrute;

public class TestFrameTrack
{
    [Fact]
    public void GoalContactAndLandingMayHaveTheSameCoordinates()
    {
        // The collision check probes the projected Y before resolving back to the surface.
        var floor = Enumerable.Range(88, 32).ToDictionary(y => (484, y), _ => CollisionType.Solid);
        var map = new CollisionMap(floor, null);
        var goal = (483,87); // Use the same one-pixel tolerance as the search.
        var falling = new PlayerNode(484, 87.21, 3, Bools.None).State;
        var hit = GoalTiming.Observe(null, falling, 831, map, goal);
        Assert.Equal(new GoalTiming(831, null), hit);
        var landed = Player.Update(falling, Neutral, map, PhysicsMode.Double)!.Value;
        Assert.Equal(falling.Y, landed.Y);
        Assert.Equal(new GoalTiming(831,832), GoalTiming.Observe(hit, landed, 832, map, goal));
        Assert.Equal(new GoalTiming(0,0), GoalTiming.Observe(null, landed, 0, map, goal));
        Assert.Equal(hit, GoalTiming.Observe(hit, landed with { X = 486 }, 832, map, goal));
        Assert.Equal(hit, GoalTiming.Observe(hit, landed with { Flags = Bools.None }, 832, map, goal));
    }

    [Fact]
    public void GoalTimingChecksSupportGravityAndWarpEntry()
    {
        var map = new CollisionMap(new() { [(100,102)] = CollisionType.Solid, [(200,100)] = CollisionType.Warp }, null);
        var goal = (100,100);
        var apex = new PlayerNode(100,100,0).State;
        Assert.Equal(new GoalTiming(1,null), GoalTiming.Observe(null, apex, 1, map, goal));
        var platform = apex with { Flags = apex.Flags | Bools.OnPlatform };
        Assert.Equal(new GoalTiming(1,1), GoalTiming.Observe(null, platform, 1, map, goal));
        var inverted = apex with { Flags = apex.Flags | Bools.InvertedGravity | Bools.ParentInvertedGravity };
        Assert.Equal(new GoalTiming(1,1), GoalTiming.Observe(null, inverted, 1, map, goal));
        Assert.Equal(new GoalTiming(1,null,true), GoalTiming.Observe(null, apex with { X = 200 }, 1, map, goal));
    }

    [Fact]
    public void XAlignEventsFollowPositionsEvenWhenTheKeysDoNotChange()
    {
        var points = new[] { 313, 316, 316, 318, 315, 317 }.Select(x => new Point(x, 567)).ToArray();
        var track = new FrameTrack(new[] { Right, Right, Right, Left, Right }, points, "");
        track.SetFilter(FrameFilter.XAlignChange);
        Assert.Equal(1, track.XAlign(0));
        Assert.Equal(new[] { 3, 5 }, track.Events);
        Assert.Equal(3, track.Next(1));
        track.Seek(3);
        Assert.Equal(0, track.XAlign(3));
        Assert.Equal(5, track.Next(1));
        track.Seek(5);
        Assert.Equal(2, track.XAlign(5));
        Assert.Equal(3, track.Next(-1));
    }

    [Fact]
    public void ComparisonFindsDifferentHeightsInTheSameCollisionRow()
    {
        var a = new FrameTrack(new[] { Neutral }, new Point[] { new(), new(410, 407.4f) }, "");
        var b = new FrameTrack(new[] { Neutral }, new Point[] { new(), new(410, 407.4) }, "");
        var comparison = new RouteComparison(a, b, 0);
        Assert.Equal(1, comparison.FirstPosition);
        Assert.Null(comparison.FirstInput);
    }

    [Fact]
    public void ComparisonAlignsJumpPressesWithoutMovingEitherCursor()
    {
        var a = new FrameTrack(new[] { Jump | Release, Right, Jump, Neutral },
            new Point[] { new(), new(0, 1), new(1, 1), new(1, 2), new(1, 3) }, "");
        var b = new FrameTrack(new[] { Neutral, Jump | Release, Left, Jump },
            new Point[] { new(), new(), new(0, 1), new(-1, 1), new(-1, 2) }, "");
        a.Seek(2);
        b.Seek(4);
        Assert.Equal(new[] { 0, 1, 1 }, RouteComparison.Offsets(a, b));
        Assert.Equal(new[] { 0, -1, -1 }, RouteComparison.Offsets(b, a));
        var aligned = new RouteComparison(a, b, 1);
        Assert.Equal(2, aligned.FirstInput);
        Assert.Equal(2, aligned.FirstPosition);
        Assert.Equal(3, aligned.ReferenceFrame(2));
        Assert.Null(aligned.ReferenceFrame(4));
        Assert.Null(new RouteComparison(b, a, -1).ReferenceFrame(0));
        Assert.Equal((2, 4), (a.Frame, b.Frame));
    }

    [Fact]
    public void ComparisonDistinguishesKeysFromPositionsWithinOverlap()
    {
        var a = new FrameTrack(new[] { Left, Neutral }, new Point[3], "");
        var b = new FrameTrack(new[] { Right }, new Point[2], "");
        var comparison = new RouteComparison(a, b, 0);
        Assert.Equal(1, comparison.FirstInput);
        Assert.Null(comparison.FirstPosition);
        Assert.Null(comparison.ReferenceFrame(2));
        Assert.Null(new RouteComparison(a, a, 0).FirstInput);
        Assert.Equal(new[] { 0 }, RouteComparison.Offsets(a, b));
    }

    [Fact]
    public void InspectingRepeatedPositionsPrefersTheCurrentVisit()
    {
        var points = new[] { new Point(1, 2), new Point(4, 2), new Point(1, 2), new Point(1, 3) };
        var track = new FrameTrack(new Input[3], points, "");
        Assert.Equal(0, track.NearestFrame(points, new Point(1, 2)));
        track.Seek(3);
        Assert.Equal(2, track.NearestFrame(points, new Point(1, 2)));
        Assert.Equal(1, track.NearestFrame(points, new Point(3.9, 2)));
    }

    [Fact]
    public void FrameEntryAcceptsOffsetsAndRejectsInvalidDestinations()
    {
        var track = new FrameTrack(new Input[100], new Point[101], "");
        track.Seek(90);
        foreach (var (text, expected) in new[] { ("0", 0), ("F092", 92), (" f33 ", 33), ("+10", 100), ("-90", 0) })
        {
            Assert.True(track.TryResolveFrame(text, out int frame));
            Assert.Equal(expected, frame);
        }
        foreach (string text in new[] { "101", "-91", "+11", "F-2", "3.1", "", "+2147483647" })
            Assert.False(track.TryResolveFrame(text, out _));
        Assert.Equal(90, track.Frame);
    }

    [Fact]
    public void EventNavigationSkipsTheCurrentMatchAndCountsOnlyPastOrCurrentEvents()
    {
        var track = new FrameTrack(new[] { Jump, Neutral, Release, Neutral }, new Point[5], "");
        var expected = new[] { (0, 0, 1), (1, 0, 3), (1, 1, 3), (2, 1, 0), (2, 3, 0) };
        for (int i = 0; i < expected.Length; i++)
        {
            track.Seek(i);
            Assert.Equal(expected[i], (track.EventsReached, track.Next(-1), track.Next(1)));
        }
    }

    [Fact]
    public void ZeroIsTheInitialStateAndEachInputNeedsAnEndPoint()
    {
        var points = new[] { new Point(385, 343) };
        var track = new FrameTrack(Array.Empty<Input>(), points, "");
        track.Seek(100);
        Assert.Equal(0, track.Frame);
        Assert.Equal(Neutral, track.Keys(0));
        Assert.Empty(track.Events);
        Assert.Equal(4, track.Lanes.Length);
        Assert.Equal(0, track.Next(1));
        Assert.Throws<ArgumentException>(() => new FrameTrack(new[] { Jump }, points, ""));
    }

    [Fact]
    public void FilteringPreservesTheCursorAndIncludesSimultaneousFlags()
    {
        var keys = new[] { Right | Jump | Release, Right, Right, Release | NudgeLeft, Neutral, Jump };
        var track = new FrameTrack(keys, new Point[keys.Length + 1], "");
        Assert.Equal(new[] { 1, 4, 6 }, track.Events);
        Assert.Equal(keys[0], track.Keys(1));
        Assert.Equal(new[] { Left, Right, Jump, Release, NudgeLeft, NudgeRight }, track.Lanes);
        track.Seek(4);
        Assert.Equal(1, track.Next(-1));
        Assert.Equal(6, track.Next(1));
        track.SetFilter(FrameFilter.Both);
        Assert.Equal(4, track.Frame);
        Assert.Equal(new[] { 1 }, track.Events);
        Assert.Equal(0, track.Next(1));
        track.SetFilter(FrameFilter.Release);
        Assert.Equal(new[] { 1, 4 }, track.Events);
        track.SetFilter(FrameFilter.Press);
        Assert.Equal(new[] { 1, 6 }, track.Events);
        track.SetFilter(FrameFilter.Change);
        Assert.Equal(new[] { 1, 2, 4, 5, 6 }, track.Events);
        track.Seek(-1);
        Assert.Equal(0, track.Frame);
        track.Seek(100);
        Assert.Equal(keys.Length, track.Frame);
    }
}
