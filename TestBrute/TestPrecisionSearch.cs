using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;
using Precision = Jump_Bruteforcer.Precision;
using System.Windows;

namespace TestBrute;

public class TestPrecisionSearch
{
    private static CollisionMap Load(string name)
    {
        if (Application.Current == null) new Application();
        return Parser.Parse(File.ReadAllText(Path.Combine("..", "..", "..", "jmaps", name + ".jmap"))).CollisionMap;
    }

    [Fact]
    public void UnavailableOptionsCannotBeReactivatedByChangingModes()
    {
        var search = new Search((401, 343.4), (560, 336), new CollisionMap(null, null))
            { UseFloat32 = true, AlignLaunch = true, RetryPrecision = true };
        search.CandidateCount = 2;
        Assert.False(search.AlignLaunch);
        Assert.True(search.RetryPrecision);
        search.CandidateCount = 1;
        Assert.True(search.CanAlignLaunch);
        Assert.False(search.AlignLaunch);

        search.AlignLaunch = true;
        search.UseLayeredBfs = true;
        Assert.False(search.AlignLaunch);
        Assert.False(search.RetryPrecision);
        search.AlignLaunch = search.RetryPrecision = true;
        search.UseLayeredBfs = false;
        Assert.True(search.CanAlignLaunch && search.CanRetryPrecision);
        Assert.False(search.AlignLaunch);
        Assert.False(search.RetryPrecision);
    }

    [Fact]
    public void PrecisionBelongsToEachRouteAndSurvivesReleaseAndRollback()
    {
        var map = new CollisionMap(new Dictionary<(int, int), CollisionType> { [(401, 344)] = CollisionType.Solid }, null);
        var single = new PlayerNode(401, 343.49, 0, physics: PhysicsMode.Float32);
        var original = new PlayerNode(401, 343.49, 0);
        Assert.Equal(343.489990234375, single.State.Y);
        Assert.Equal(343.49, original.State.Y);
        Assert.Equal(single.State, single.NewState(Input.Neutral, map)!.State);
        for (int frame = 1; frame <= 38; frame++)
        {
            Input input = Input.Right | (frame switch {
                1 => Input.Jump, 6 or 12 => Input.Release,
                20 => Input.Jump | Input.Release, _ => Input.Neutral
            });
            single = single.NewState(input, map)!;
            original = original.NewState(input, map)!;
            Assert.Equal((double)(float)single.State.Y, single.State.Y);
            Assert.Equal((double)(float)single.State.VSpeed, single.State.VSpeed);
            if (frame == 26) Assert.Equal(299.5, single.State.Y);
        }
        Assert.Equal(326.5, single.State.Y);
        Assert.NotEqual(single.State.Y, original.State.Y);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetryRecoversRouteAndAccountsForBothPasses(bool single)
    {
        var map = Load("needle_extremity_2_6");
        var search = new Search((434, 407.4), (509, 407), map) { UseFloat32 = single };
        var original = search.RunAStar();
        Assert.False(original.Success);
        Assert.False(search.Retried);
        search.RetryPrecision = true;
        var result = search.RunAStar();
        Assert.True(result.Success);
        Assert.True(search.Retried);
        Assert.False(search.BudgetReached);
        Assert.Equal(original.Visited, search.FirstPassVisited);
        Assert.Equal(single ? 276427 : 276722, result.Visited);
        Assert.Equal(result.Visited.ToString(), search.NodesVisited);
        var route = Assert.Single(search.Candidates);
        Assert.Equal(37, route.Frames);
        Assert.Equal(search.Physics, route.Physics);
        var node = new PlayerNode(434, 407.4, 0, physics: route.Physics);
        Assert.Equal(node.State.Y, route.Points[0].Y);
        for (int i = 0; i < route.Inputs.Length; i++)
        {
            node = node.NewState(route.Inputs[i], map)!;
            Assert.Equal(node.State.Y, route.Points[i + 1].Y);
        }
        Assert.True(map.ReachesGoal(node.State.X, node.State.RoundedY, (509, 407)));
        search.PrecisionBudget = original.Visited + 1;
        result = search.RunAStar();
        Assert.False(result.Success);
        Assert.Equal(search.PrecisionBudget, result.Visited);
        Assert.True(search.BudgetReached && search.Retried);
        Assert.Empty(search.Candidates);
        Assert.Empty(search.Macro);
        Assert.Empty(search.PlayerPath);
    }

    [Fact]
    public async Task WorkerPreservesSettingsAndReportsLimitBeforeRetry()
    {
        var search = new Search((434, 407.4), (509, 407), Load("needle_extremity_2_6"))
            { UseFloat32 = true, RetryPrecision = true, PrecisionBudget = 15 };
        var result = await SearchJob.RunAsync(search, new SearchMonitor(CancellationToken.None));
        Assert.True(result.UseFloat32 && result.RetryPrecision);
        Assert.True(result.BudgetReached);
        Assert.False(result.Retried);
        Assert.Equal("15", result.NodesVisited);
    }

    [Fact]
    public void LaunchProbeRejectsAmbiguityAndHonorsCancellation()
    {
        var floor = Enumerable.Range(0, Map.WIDTH).ToDictionary(x => (x, 344), _ => CollisionType.Solid);
        var map = new CollisionMap(floor, null);
        var start = new PlayerNode(401, 343, 0, physics: PhysicsMode.Float32).State;
        Assert.Null(Precision.LaunchAlignment.Find(map, start, 560, CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() =>
            Precision.LaunchAlignment.Find(map, start, 560, new CancellationToken(true)));
    }

    [Fact]
    public void FineKeysKeepFlagsHeightAndSignedSpeed()
    {
        var a = new PlayerNode(800, 608, -9.2).State;
        var key = PlayerNode.StateKey(a, false, true);
        Assert.NotEqual(key, PlayerNode.StateKey(a with { Flags = Bools.JumpReleased }, false, true));
        Assert.NotEqual(key, PlayerNode.StateKey(a with { VSpeed = 9.2 }, false, true));
        Assert.NotEqual(key, PlayerNode.StateKey(a with { Y = 607.98 }, false, true));
        Assert.Equal(PlayerNode.StateKey(a), PlayerNode.StateKey(a with { Y = 607.98 }));
        var visited = new VisitedStateSet(fine: true);
        Assert.True(visited.Add(key));
        Assert.False(visited.Add(key));
        visited.Clear();
        Assert.True(visited.Add(key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FloatRouteReplaysThroughCandidateCollection(bool layered)
    {
        var map = Load("floor");
        var s = new Search((419, 407.4), (476, 407), map)
            { UseFloat32 = true, RetryPrecision = true, UseLayeredBfs = layered, CandidateCount = 2 };
        Assert.True(s.RunAStar().Success);
        Assert.False(s.Retried);
        Assert.Equal(407.4, s.StartY);
        Assert.Equal((double)407.4f, s.EffectiveStartY);
        Assert.NotEmpty(s.Candidates);
        foreach (var c in s.Candidates)
        {
            Assert.Equal(PhysicsMode.Float32, new FrameTrack(c).Physics);
            Assert.Equal((double)407.4f, c.Points[0].Y);
            Assert.All(c.Points, p => Assert.Equal((double)(float)p.Y, p.Y));
        }
    }
}
