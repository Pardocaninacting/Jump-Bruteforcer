using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;
using System.Windows;

namespace TestBrute;

public class TestSearchTuning
{
    public TestSearchTuning()
    {
        if (Application.Current == null) new Application();
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1.5M", 1500000)]
    [InlineData("500K", 500000)]
    [InlineData("2147483647", int.MaxValue)]
    [InlineData("2.5", -1)]
    [InlineData("0.0001k", -1)]
    [InlineData("-100", -1)]
    [InlineData("2147483648", -1)]
    [InlineData("1,5M", -1)]
    [InlineData("1e9", -1)]
    public void BudgetInputIsExact(string text, int expected)
    {
        Assert.Equal(expected >= 0, SearchSetup.TryNumber(text, true, out int count));
        if (expected < 0) return;
        Assert.Equal(expected, count);
        Assert.True(SearchSetup.TryNumber(SearchSetup.EditCount(count), true, out int roundTrip));
        Assert.Equal(expected, roundTrip);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void FailedSearchReportsWhichPassUsedTheBudget(int first)
    {
        var search = new Search((50, 100), (250, 100), new CollisionMap(null, null))
        {
            RetryPrecision = true,
            Tuning = new() { PrecisionLimit = 23, PrecisionFirst = first }
        };
        var result = search.RunAStar();
        Assert.False(result.Success);
        Assert.True(search.BudgetReached);
        Assert.Equal(first != 0, search.Retried);
        Assert.Equal(first == 0 ? 23 : first, search.FirstPassVisited);
        Assert.Equal(23 - search.FirstPassVisited, search.RetryVisited);
        string details = SearchSetup.FailureDetails(search);
        Assert.Contains("Fine retry", details);
        Assert.Equal(first == 0, details.Contains("not started"));
        if (first != 0) Assert.Contains("18 states", details);
    }

    [Fact]
    public void CustomGridsSeparateVerticalAxesAndKeepFlags()
    {
        var sample = new State { X = 799, Y = 607, VSpeed = -9.4 };
        var grid = new StateGrid(1000, 1000);
        var keys = new VisitedStateSet(grid.Wide);
        foreach (var held in new[] { Input.Neutral, Input.Jump, Input.Right, Input.Right | Input.Jump })
        foreach (var flags in new[] { Bools.None, Bools.JumpReleased, Bools.InvertedGravity })
        {
            var s = sample with { VineInput = held, Flags = flags };
            Assert.True(keys.Add(PlayerNode.StateKey(s, false, grid)));
            Assert.True(keys.Add(PlayerNode.StateKey(s with { Y = 606.999 }, false, grid)));
            Assert.True(keys.Add(PlayerNode.StateKey(s with { VSpeed = -9.399 }, false, grid)));
        }
        var other = sample with { Y = 606.99 };
        Assert.Equal(PlayerNode.StateKey(sample, true, new StateGrid(10, 1000)),
            PlayerNode.StateKey(other, true, new StateGrid(10, 1000)));
        Assert.NotEqual(PlayerNode.StateKey(sample, true, new StateGrid(1000, 10)),
            PlayerNode.StateKey(other, true, new StateGrid(1000, 10)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void ConfiguredSlotsAreUsed(int slots)
    {
        var map = new Map(new() { new(84, 100, ObjectType.VineRight) }).CollisionMap.WithJtoolPhysics();
        var set = new MultiStateVisits(map, true, default, tuning: new() { Slots = slots });
        foreach (var (y, v) in new[] { (100.41, 0.43), (100.26, 0.41), (100.41, 0.38), (100.41, 0.36) })
            set.Add(new State { X = 100, Y = y, VSpeed = v });
        Assert.Equal(slots, set.Count);
    }

    [Fact]
    public async Task WorkerTakesSnapshotAndHonorsSingleLimit()
    {
        var source = new Search((50, 100), (200, 100), new CollisionMap(null, null))
        {
            Tuning = new() { Primary = new(100, 20), Weight = 5, SingleLimit = 23, Routes = 3 },
            CollectEqualSolutions = true
        };
        var original = source.Tuning;
        var work = SearchJob.RunAsync(source, new SearchMonitor(default));
        source.Tuning = SearchTuning.Default;
        var result = await work;
        Assert.Equal(original, result.Tuning);
        Assert.Equal(3, result.CandidateCount);
        Assert.Equal(5, result.HeuristicWeight);
        Assert.True(result.BudgetReached);
        Assert.Equal("23", result.NodesVisited);
        Assert.False(result.Retried);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkerRestartsAfterUserLimitAndReplaysWithCustomGrid(bool multi)
    {
        var source = new Search((50, 100), (53, 100), new CollisionMap(null, null))
        {
            RetryPrecision = !multi, RetryMultiState = multi,
            Tuning = new()
            {
                Multi = new(1000, 12), MultiFirst = 1, MultiLimit = 50, MultiWeight = 4, Slots = 2,
                Precision = new(13, 200), PrecisionFirst = 1, PrecisionLimit = 50, PrecisionWeight = 3
            }
        };
        var result = await SearchJob.RunAsync(source, new SearchMonitor(default));
        Assert.Equal(source.Tuning, result.Tuning);
        Assert.Equal(1, result.FirstPassVisited);
        Assert.True(result.Retried && !result.BudgetReached);
        Assert.Equal(Input.Right, Assert.Single(Assert.Single(result.Candidates).Inputs));
    }
}
