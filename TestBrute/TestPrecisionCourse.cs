using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;

public class TestPrecisionCourse
{
    private static Map Room()
    {
        if (Application.Current == null) new Application();
        return Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\quadruple_vfpi.jmap"));
    }

    [Fact]
    public void RejectsUnsupportedPhysicsAndStopsAtBudget()
    {
        var room = Room();
        var (x, y) = room.PlayerStart;
        var state = new PlayerNode(x, y, 0).State;
        var monitor = new SearchMonitor(default);
        var planner = new PrecisionCourse(room.CollisionMap, room.Warp, monitor, 8);
        Assert.False(new PrecisionCourse(room.CollisionMap, (x, y), monitor, 8).Prepare(state));
        Assert.False(new PrecisionCourse(room.CollisionMap.WithJtoolPhysics(), room.Warp, monitor, 8).Prepare(state));
        Assert.False(planner.Prepare(state with { VSpeed = 1 }));
        Assert.True(planner.Prepare(state));
        Assert.Null(planner.Solve(state));
        Assert.InRange(planner.Visited, 1, 8);
        Assert.False(planner.Verified(state, new[] { Input.Neutral }));
        var canceled = new SearchMonitor(new CancellationToken(true));
        Assert.Throws<OperationCanceledException>(() =>
            new PrecisionCourse(room.CollisionMap, room.Warp, canceled, 20).Prepare(state));
    }

    [Fact]
    public void AutoConnectsHalfPixelJumpsWithoutLoadingSaves()
    {
        var room = Room();
        var (x, y) = room.PlayerStart;
        var map = room.CollisionMap;
        var policy = new AutoPolicy();
        var run = Search.RunAuto((x, y), room.Warp, map, 0, 0, policy, new SearchMonitor(default));
        var solution = Assert.Single(run.Candidates);
        Assert.Equal("Sections", run.AutoStage);
        Assert.False(run.UseFloat32);
        Assert.Contains("Verified in Double only", run.Strat);
        Assert.DoesNotContain("replay failed", run.Strat);
        Assert.Contains("Vertical inputs", run.Strat);
        Assert.True(run.Strat.IndexOf("Vertical inputs", StringComparison.Ordinal) <
            run.Strat.IndexOf("Route refinement", StringComparison.Ordinal));
        Assert.InRange(run.AutoVisited, 1, policy.Total);
        Assert.Equal(SearchOutput.GetMacro(solution.Inputs.ToList()), run.Macro);
        foreach (double startY in new double[] { y, y + 0.4 })
        {
            var state = new PlayerNode(x, startY, 0).State;
            var half = new HashSet<double>();
            bool narrow = false;
            foreach (var input in solution.Inputs)
            {
                Assert.False(map.OnWarp(state));
                Assert.Equal(Input.Neutral, input & (Input.NudgeLeft | Input.NudgeRight));
                if (state.Y % 1 == .5 && (map.GetCollisionTypes(state.X, state.Y + 1, false) & CollisionType.Solid) != 0)
                    half.Add(state.Y);
                if ((input & Input.Jump) != 0 && state.Y == Math.BitDecrement(503.49)) narrow = true;
                state = Player.Update(state, input, map) ?? throw new InvalidOperationException("Died in replay");
                Assert.True(Player.IsAlive(state));
            }
            Assert.True(map.OnWarp(state));
            Assert.True(narrow);
            Assert.True(half.IsSupersetOf(new[] { 118.5, 278.5, 406.5, 470.5, 390.5 }));
        }
    }
}
