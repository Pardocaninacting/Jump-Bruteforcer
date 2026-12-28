using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;

public class TestMultiStateRetry
{
    public TestMultiStateRetry()
    {
        if (Application.Current == null) new Application();
    }

    [Fact]
    public void FourRepresentativesNearAVineButOnlyOneInOpenSpace()
    {
        var map = new Map(new() { new(84, 100, ObjectType.VineRight) }).CollisionMap.WithJtoolPhysics();
        var visits = new MultiStateVisits(map, true, default);
        foreach (var (y, v) in new[] { (100.41, 0.43), (100.26, 0.41), (100.41, 0.38), (100.41, 0.36) })
        {
            Assert.Equal(602, Math.Round(y * 6));
            Assert.Equal(3, Math.Round(v * 8));
            var state = new State { X = 100, Y = y, VSpeed = v };
            Assert.True(visits.Add(state));
            Assert.False(visits.Add(state));
            Assert.Equal(v == 0.43, visits.Add(state with { X = 200 }));
        }
        Assert.Equal(5, visits.Count);
    }

    [Fact]
    public void OrdinaryMapsKeepTheStandardPrecisionEvenOnRetry()
    {
        var map = new CollisionMap(null, null);
        var visits = new MultiStateVisits(map, true, default);
        var first = new State { X = 50, Y = 100.01, VSpeed = 0.01 };
        Assert.True(visits.Add(first));
        Assert.False(visits.Add(first with { Y = 100.04 }));
        Assert.True(visits.Add(first with { Y = 100.06 }));
        Assert.True(visits.Add(first with { VSpeed = 0.06 }));
    }

    [Fact]
    public void RetryIsOptionalAndDoesNotReopenAnEasySuccess()
    {
        var search = new Search((50, 100), (53, 100), new CollisionMap(null, null));
        Assert.False(search.RetryMultiState);
        var first = search.RunAStar();
        var original = Assert.Single(search.Candidates).Inputs;
        search.RetryMultiState = true;
        var second = search.RunAStar();
        Assert.True(second.Success);
        Assert.False(search.Retried);
        Assert.Equal(first.Visited, second.Visited);
        Assert.Equal(original.ToArray(), Assert.Single(search.Candidates).Inputs.ToArray());
        search.RetryPrecision = true;
        Assert.False(search.RetryMultiState);
        search.RetryMultiState = true;
        Assert.False(search.RetryPrecision);
        search.CandidateCount = 2;
        Assert.False(search.CanRetryMultiState || search.RetryMultiState);
        search.CandidateCount = 1;
        Assert.False(search.RetryMultiState);
        search.RetryMultiState = true;
        search.UseLayeredBfs = true;
        Assert.False(search.CanRetryMultiState || search.RetryMultiState);
    }

    [Theory]
    [InlineData(0, 16)]
    [InlineData(14, 2)]
    [InlineData(29, 1)]
    [InlineData(AppleClock.FixedB, 1)]
    [InlineData(AppleClock.FixedA, 0)]
    public void RetryMaterializesRealWaitsAtTheSelectedTick(int tick, int frames)
    {
        var search = new Search((150, 407.4), (153, 407), TestAppleClock.Tunnel().CollisionMap)
        {
            AppleStart = tick, FirstPassBudget = 1, MultiStateBudget = 100,
            RetryMultiState = true, DisableCactus = true, AllowNudge = false
        };
        var result = search.RunAStar();
        Assert.True(search.Retried);
        Assert.Equal(1, search.FirstPassVisited);
        Assert.InRange(result.Visited, 2, 100);
        Assert.Equal(frames != 0, result.Success);
        if (frames == 0)
        {
            Assert.Empty(search.Candidates);
            Assert.Empty(search.Macro);
            return;
        }
        Assert.False(search.BudgetReached);
        var route = Assert.Single(search.Candidates);
        Assert.Equal(frames, route.Frames);
        Assert.Equal((byte)tick, route.AppleStart);
        Assert.All(route.Inputs.SkipLast(1), key => Assert.Equal(Input.Neutral, key));
        Assert.Equal(Input.Right, route.Inputs.Last());
    }

    [Fact]
    public void RetryRespectsTotalBudgetAndClearsStaleResult()
    {
        var search = new Search((50, 100), (53, 100), new CollisionMap(null, null))
            { RetryMultiState = true, FirstPassBudget = 1 };
        Assert.True(search.RunAStar().Success);
        Assert.True(search.Retried);
        search.MultiStateBudget = 3;
        var result = search.RunAStar();
        Assert.False(result.Success);
        Assert.True(search.BudgetReached);
        Assert.Equal(3, result.Visited);
        Assert.Empty(search.Candidates);
        Assert.Empty(search.Macro);
    }
}
