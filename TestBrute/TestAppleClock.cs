using System.Windows;
using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestAppleClock
{
    public TestAppleClock()
    {
        if (Application.Current == null) new Application();
    }

    // A one-pixel passage with only one safe place to wait before the apple.
    internal static Map Tunnel() => new(new()
    {
        new(160, 384, ObjectType.Apple),
        new(128, 416, ObjectType.Block),
        new(150, 363, ObjectType.KillerBlock),
        new(113, 409, ObjectType.KillerBlock)
    });

    [Fact]
    public void DistinctMasksUseTheJtoolOriginAndFlipTogether()
    {
        var map = new Map(new() { new(160, 384, ObjectType.Apple), new(260, 384, ObjectType.Apple) });
        var cells = map.CollisionMap;
        Assert.True(cells.HasApples);
        Assert.True(map.AppleFrameB!.IsFrozen);
        int a = 0, b = 0, both = 0;
        for (int y = 364; y <= 407; y++)
        for (int x = 145; x <= 175; x++)
        {
            var first = cells.GetCollisionTypes(x, y, false, 14);
            var second = cells.GetCollisionTypes(x, y, false, 15);
            Assert.Equal(first, cells.GetCollisionTypes(x + 100, y, false, AppleClock.FixedA));
            Assert.Equal(second, cells.GetCollisionTypes(x + 100, y, false, AppleClock.FixedB));
            Assert.Equal(first & second, cells.Collision[x, y]);
            Assert.Equal(first | second, cells.PossibleCollisions(x, y));
            if (first == CollisionType.Killer) a++;
            if (second == CollisionType.Killer) b++;
            if ((first & second) == CollisionType.Killer) both++;
        }
        Assert.Equal((1203, 1216, 1163), (a, b, both));
        Assert.Equal(CollisionType.Killer, cells.GetCollisionTypes(153, 404, true, 0));
        Assert.Equal(CollisionType.None, cells.GetCollisionTypes(153, 404, true, 15));
        Assert.Equal(CollisionType.None, cells.GetCollisionTypes(145, 384, false, 0));
        Assert.Equal(CollisionType.Killer, cells.GetCollisionTypes(145, 384, false, 29));
    }

    [Fact]
    public void OverlapPreservesOtherApplesAndStaticKillersAtClippedEdges()
    {
        var cells = new Map(new()
        {
            new(160, 384, ObjectType.Apple), new(168, 407, ObjectType.Apple),
            new(0, 0, ObjectType.Apple), new(800, 608, ObjectType.Apple),
            new(0, 20, ObjectType.KillerBlock)
        }).CollisionMap;
        // The first apple covers this point only in A, the second only in B.
        Assert.Equal(CollisionType.Killer, cells.Collision[153, 407]);
        foreach (byte tick in new byte[] { 0, 15 })
        {
            Assert.Equal(CollisionType.Killer, cells.GetCollisionTypes(0, 23, false, tick));
            Assert.Equal(CollisionType.Killer, cells.GetCollisionTypes(800, 608, false, tick));
            Assert.Equal(CollisionType.None, cells.GetCollisionTypes(800, 0, false, tick));
        }
    }

    [Theory]
    [InlineData(0, 16, false)]
    [InlineData(0, 16, true)]
    [InlineData(14, 2, false)]
    [InlineData(15, 1, false)]
    [InlineData(29, 1, true)]
    [InlineData(AppleClock.FixedB, 1, false)]
    [InlineData(AppleClock.FixedA, 0, false)]
    public void SearchCanWaitAtTheSamePixel(int start, int frames, bool optimal)
    {
        var search = new Search((150, 407.4), (153, 407), Tunnel().CollisionMap)
            { AppleStart = start, UseLayeredBfs = optimal, AllowNudge = false };
        var result = search.RunAStar();
        Assert.Equal(frames != 0, result.Success);
        if (!result.Success) return;
        var route = Assert.Single(search.Candidates);
        Assert.Equal(frames, route.Frames);
        Assert.Equal(Input.Right, route.Inputs.Last());
        Assert.Equal((byte)start, route.AppleStart);
        if (start == 0)
        {
            Assert.Equal(0x7fffu, route.ValidAppleStarts);
            Assert.Contains("Valid start ticks · 0–14", route.Strat);
        }
        if (start == AppleClock.FixedB) Assert.DoesNotContain("Valid start ticks", route.Strat);
    }

    [Fact]
    public void ClockSurvivesPackingAndRevisitingOneSprite()
    {
        var map = Tunnel().CollisionMap;
        var state = new PlayerNode(150, 407.4, 0).State;
        var visited = new VisitedStateSet(timed: true);
        for (int i = 0; i <= 30; i++)
        {
            Assert.Equal(i % 30, state.AppleTick);
            Assert.Equal(state, new SearchNode(state, i).State);
            Assert.Equal(i < 30, visited.Add(123, state.AppleTick));
            Assert.Equal(i >= 15 && i < 30, Player.Update(state, Input.Right, map).HasValue);
            state = Player.Update(state, Input.Neutral, map)!.Value;
        }
        visited.Clear();
        Assert.True(visited.Add(123, 0));
        var fixedState = state with { AppleTick = AppleClock.FixedB };
        Assert.Equal(AppleClock.FixedB, Player.Update(fixedState, Input.Right, map)!.Value.AppleTick);
        var empty = new CollisionMap(null, null);
        Assert.False(empty.HasApples);
        Assert.Equal(0, Player.Update(fixedState, Input.Neutral, empty)!.Value.AppleTick);
    }

    [Fact]
    public void TimingRetrySharesTheStateLimit()
    {
        var search = new Search((150, 407.4), (153, 407), Tunnel().CollisionMap)
            { RetryPrecision = true, PrecisionBudget = 4 };
        var result = search.RunAStar();
        Assert.False(result.Success);
        Assert.True(search.BudgetReached);
        Assert.Equal(4, result.Visited);
        Assert.Empty(search.Candidates);
    }

    [Fact]
    public void HorizontalSharingAndNudgesUseOneTickEvenAtThePhaseBoundary()
    {
        var map = new Map(new() { new(160, 384, ObjectType.Apple), new(128, 416, ObjectType.Block) }).CollisionMap;
        bool share = PlayerNode.ShareHorizontal, nudge = Player.AllowNudge;
        try
        {
            Player.AllowNudge = true;
            foreach (byte tick in new byte[] { 14, 15, 29 })
            {
                var state = new PlayerNode(150, 406.6, 0).State with { AppleTick = tick };
                var node = new PlayerNode(state, PhysicsMode.Double);
                PlayerNode.ShareHorizontal = true;
                var shared = node.GetNeighbors(map).ToArray();
                PlayerNode.ShareHorizontal = false;
                Assert.Equal(node.GetNeighbors(map).ToArray(), shared);
                Assert.Equal(tick != 14, shared.Any(n => n.Input == Input.Right));
                Assert.All(shared, n =>
                {
                    Assert.Equal(AppleClock.Next(tick), n.Node.State.AppleTick);
                    Assert.Equal(n.Node.Hash(), n.Hash);
                });
                var floor = state with { Y = 407.4 };
                var nudged = Player.Update(floor, Input.NudgeRight, map);
                Assert.Equal(151, nudged!.Value.X);
                Assert.Equal(AppleClock.Next(tick), nudged.Value.AppleTick);
            }
        }
        finally
        {
            PlayerNode.ShareHorizontal = share;
            Player.AllowNudge = nudge;
        }
    }

    [Fact]
    public void Delphi1OpensBelowTheAppleOnlyDuringB()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\delphi1.jmap"));
        Assert.Equal((433, 215), map.PlayerStart);
        Assert.False(map.hasWarp);
        var cells = map.CollisionMap;
        for (int x = 153; x <= 168; x++)
        {
            Assert.Equal(CollisionType.Killer, cells.GetCollisionTypes(x, 407, false, 14));
            Assert.Equal(CollisionType.None, cells.GetCollisionTypes(x, 407, false, 15));
        }
        // The earlier apple along the same route needs the opposite phase.
        Assert.Equal(CollisionType.None, cells.GetCollisionTypes(254, 285, false, 0));
        Assert.Equal(CollisionType.Killer, cells.GetCollisionTypes(254, 285, false, 15));
    }

    [Fact]
    public void GoalMayOpenLaterButStartAndFixedModeUseTheSelectedMask()
    {
        var map = Tunnel().CollisionMap;
        var under = new MapPick(153, 407);
        Assert.True(MapSnap.Start(map, under, true).Snapped);
        Assert.False(MapSnap.Start(map, under, true, appleTick: 15).Snapped);
        Assert.False(MapSnap.Goal(map, under, true).Snapped);
        Assert.True(MapSnap.Goal(map, under, true, AppleClock.FixedA).Snapped);
    }
}
