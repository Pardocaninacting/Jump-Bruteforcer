using System.Windows;
using Jump_Bruteforcer.UI;
using Jump_Bruteforcer;
using Jump_Bruteforcer.Precision;

namespace TestBrute;

public class TestLaunchApproach
{
    // A synthetic passage through successive one-pixel openings. Its vertical
    // pattern uses releases at 2 and 4 and an air jump at 11. The gates on
    // frames 12 and 17 constrain opposite sides of a single float height.
    private static CollisionMap Passage(int direction)
    {
        int[] rows = { 407,404,401,400,400,400,400,401,402,403,397,390,385,379,374,370,366,362 };
        var cells = new Dictionary<(int, int), CollisionType>();
        for (int dx = -128; dx <= 0; dx++) cells[(400 + direction * dx, 416)] = CollisionType.Solid;
        for (int i = 0; i < rows.Length; i++)
        for (int step = 1; step <= 3; step++)
        {
            int x = 400 + direction * (3 * i + step);
            for (int y = 0; y < Map.HEIGHT; y++)
                if (y != rows[i]) cells[(x, y)] = CollisionType.Killer;
        }
        cells[(400 + direction * 54, 362)] = CollisionType.Warp;
        return new CollisionMap(cells, null);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void DiscoverColumnOnTheWayAndReplayFromTheOriginalStart(int direction)
    {
        if (Application.Current == null) new Application();
        var map = Passage(direction);
        int start = 400 - 60 * direction, goal = 400 + 54 * direction;
        var root = new PlayerNode(start, 415, 0, physics: PhysicsMode.Float32).State;
        var site = LaunchApproach.Locate(map, root, goal, default);
        Assert.NotNull(site);
        Assert.Equal(400, site.X);
        Assert.Equal(415 + 8250 / 32768d, site.Target);
        var search = new Search((start, 415), (goal, 362), map)
            { UseFloat32 = true, AlignLaunch = true, AllowNudge = false, RetryPrecision = true };
        var result = search.RunAStar();
        Assert.True(result.Success);
        Assert.Equal(site.X, search.LaunchX);
        Assert.Equal((double)site.Target, search.LaunchY);
        var keys = Assert.Single(search.Candidates).Inputs;
        var state = root;
        for (int i = 0; i < keys.Length; i++)
        {
            Assert.Equal(0, (int)(keys[i] & (Input.NudgeLeft | Input.NudgeRight)));
            state = Player.Update(state, keys[i], map, PhysicsMode.Float32)!.Value;
            Assert.Equal(i + 1 == keys.Length, map.onWarp(state.X, state.Y));
            if (i + 1 == search.LaunchFrames)
            {
                Assert.Equal(400, state.X);
                Assert.Equal(search.LaunchY, state.Y);
                Assert.Equal(0, state.VSpeed);
            }
        }
        search.PrecisionBudget = 10;
        Assert.False(search.RunAStar().Success);
        Assert.True(search.BudgetReached);
        Assert.Equal("10", search.NodesVisited);
        Assert.Equal(10, search.LaunchVisited);
        Assert.Equal(0, search.FirstPassVisited + search.RetryVisited);
        Assert.Contains("Alignment", SearchSetup.FailureDetails(search));
        Assert.Null(search.LaunchX);
        Assert.Null(search.LaunchY);
        Assert.Empty(search.Candidates);
        Assert.Empty(search.Macro);
    }

    [Theory]
    [InlineData(1, 60)]
    [InlineData(1, 61)]
    [InlineData(-1, 62)]
    public async Task PrecisionUsesOnlyTheRequiredSetupInput(int direction, int distance)
    {
        if (Application.Current == null) new Application();
        bool previous = Player.AllowNudge;
        try
        {
            var map = Passage(direction);
            int start = 400 - direction * distance, goal = 400 + direction * 54;
            var source = new Search((start, 415), (goal, 362), map);
            SearchSetup.Apply(source, SearchPreset.Precision);
            var run = await SearchJob.RunAsync(source, new SearchMonitor(default));
            Assert.Equal(SearchPreset.Precision, SearchSetup.Current(run));
            Assert.True(run.AlignLaunch && run.AllowNudge && run.SetupOnly);
            Assert.Equal(400, run.LaunchX);
            Assert.Equal(415 + 8250 / 32768d, run.LaunchY);
            var route = Assert.Single(run.Candidates);
            Assert.Contains($"Aligned F{run.LaunchFrames}", route.Strat);
            var state = new PlayerNode(start, 415, 0, physics: PhysicsMode.Float32).State;
            int nudges = 0;
            for (int i = 0; i < route.Inputs.Length; i++)
            {
                var input = route.Inputs[i];
                if ((input & (Input.NudgeLeft | Input.NudgeRight)) != 0)
                {
                    nudges++;
                    Assert.True(i < run.LaunchFrames);
                    Assert.Equal(0, state.VSpeed);
                    Assert.Contains($"F{i + 1} ", route.Strat);
                }
                state = Player.Update(state, input, map, PhysicsMode.Float32)!.Value;
                Assert.True(Player.IsAlive(state));
                Assert.Equal(i + 1 == route.Frames, map.OnWarp(state));
                if (i + 1 == run.LaunchFrames)
                {
                    Assert.Equal(run.LaunchX, state.X);
                    Assert.Equal(run.LaunchY, state.Y);
                }
            }
            Assert.Equal(distance % 3 == 0 ? 0 : 1, nudges);
            if (nudges == 0) Assert.Contains("A/D not used", route.Strat);
        }
        finally { Player.AllowNudge = previous; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetupOnlyKeepsOrdinarySearchAndRetriesFreeOfNudges(bool multi)
    {
        if (Application.Current == null) new Application();
        bool previous = Player.AllowNudge;
        try
        {
            // A flat floor permits real A/D taps, but has no precision launch.
            var floor = Enumerable.Range(40, 51).ToDictionary(x => (x, 101), _ => CollisionType.Solid);
            var search = new Search((52, 100.4), (67, 100), new CollisionMap(floor, null)) { NudgePenalty = 0 };
            SearchSetup.Apply(search, SearchPreset.Precision);
            search.RetryMultiState = multi;
            search.Tuning = search.Tuning with { PrecisionFirst = 1, MultiFirst = 1, Weight = 1 };
            Assert.True(search.SetupOnly);
            var result = search.RunAStar();
            Assert.True(result.Success && search.Retried);
            Assert.Null(search.LaunchX);
            var route = Assert.Single(search.Candidates);
            Assert.DoesNotContain(route.Inputs, i => (i & (Input.NudgeLeft | Input.NudgeRight)) != 0);
            search.AllowNudge = false;
            Assert.Equal(SearchPreset.Custom, SearchSetup.Current(search));
            Assert.Equal(result.Visited, search.RunAStar().Visited);
            Assert.Equal<Input>(route.Inputs, Assert.Single(search.Candidates).Inputs);
            search.NudgeChoice = 0;
            search.AllowNudge = true;
            Assert.True(search.RunAStar().Success);
            Assert.Contains(Assert.Single(search.Candidates).Inputs, i => (i & (Input.NudgeLeft | Input.NudgeRight)) != 0);
        }
        finally { Player.AllowNudge = previous; }
    }

    [Fact]
    public void DisablingAlignmentCannotEnableUnrestrictedNudges()
    {
        if (Application.Current == null) new Application();
        bool previous = Player.AllowNudge;
        try
        {
            var s = new Search((52, 100), (64, 102), new CollisionMap(null, null)) { NudgePenalty = 2 };
            SearchSetup.Apply(s, SearchPreset.Precision);
            Assert.True(s.AllowNudge && s.SetupOnly);
            s.DisableCactus = true;
            Assert.False(s.AllowNudge || s.SetupOnly);
            Assert.Equal(2, s.NudgeChoice);
            SearchSetup.Apply(s, SearchPreset.Precision);
            s.StartingVSpeed = 1;
            Assert.False(s.AlignLaunch || s.AllowNudge || s.SetupOnly);
            s.StartingVSpeed = 0;
            SearchSetup.Apply(s, SearchPreset.Precision);
            s.NudgeChoice = 1;
            Assert.True(s.AllowNudge && !s.SetupOnly);
            Assert.Equal(SearchPreset.Custom, SearchSetup.Current(s));
            SearchSetup.Apply(s, SearchPreset.Standard);
            Assert.False(s.AllowNudge || s.AlignLaunch || s.SetupOnly);
            Assert.Equal(SearchPreset.Standard, SearchSetup.Current(s));
        }
        finally { Player.AllowNudge = previous; }
    }
}
