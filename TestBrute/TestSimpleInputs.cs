using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;

public class TestSimpleInputs
{
    public TestSimpleInputs()
    {
        if (Application.Current == null) new Application();
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void OneRouteHoldsRightThroughTheWall(bool layered, bool single, bool disableCactus)
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\45.jmap")).CollisionMap;
        var search = new Search((401, 407), (434, 263), map)
            { DisableCactus = disableCactus, UseLayeredBfs = layered, UseFloat32 = single };
        var result = search.RunAStar();
        Assert.True(result.Success);
        Assert.False(search.CollectEqualSolutions);
        var route = Assert.Single(search.Candidates);
        Assert.Equal(43, route.Frames);
        Assert.Equal("21f 0p 24f", route.Structure);
        Assert.Equal("43R", SearchOutput.GetHorizontalInputString(route.Inputs.ToList()));
        Assert.Equal(4, route.Runs);
        Assert.Contains("3 key actions", route.Label);
        Assert.Equal(SearchOutput.GetMacro(route.Inputs.ToList()), result.Macro);
        var player = new PlayerNode(401, 407, 0, physics: search.Physics);
        for (int i = 0; i < route.Frames; i++)
        {
            player = player.NewState(route.Inputs[i], map)!;
            Assert.Equal(new Point(player.State.X, player.State.Y), search.PlayerPath[i + 1]);
        }
        Assert.Equal((434, 263, 0d), (player.State.X, player.State.RoundedY, player.State.VSpeed));
    }

    [Fact]
    public void SimplificationPreservesEveryValidAppleStart()
    {
        var map = new Map(new()
        {
            new(160, 384, ObjectType.Apple), new(128, 416, ObjectType.Block), new(160, 416, ObjectType.Block)
        }).CollisionMap;
        State root = new PlayerNode(150, 407.4, 0).State with { AppleTick = 21 };
        var inputs = Enumerable.Repeat(Input.Right, 8).Append(Input.Left).ToList();
        var simple = InputSimplifier.Simplify(inputs, root, map, (171, 407), PhysicsMode.Double, 0, default);
        // Waiting first also works at 21, but loses the latest two starts.
        Assert.Equal("7R 2p", SearchOutput.GetHorizontalInputString(simple));
        for (byte tick = 0; tick < AppleClock.Period; tick++)
            Assert.Equal(Works(inputs, tick), Works(simple, tick));

        bool Works(List<Input> moves, byte tick)
        {
            State state = root with { AppleTick = tick };
            foreach (Input input in moves)
            {
                if (Player.Update(state, input, map) is not State next) return false;
                state = next;
            }
            return map.ReachesGoal(state.X, state.RoundedY, (171, 407));
        }
    }

    [Fact]
    public void LongRouteKeepsThePrefixAndRequiredNudge()
    {
        var floor = Enumerable.Range(0, Map.WIDTH).ToDictionary(x => (x, 408), _ => CollisionType.Solid);
        var map = new CollisionMap(floor, null);
        bool previous = Player.AllowNudge;
        try
        {
            Player.AllowNudge = true;
            State start = new PlayerNode(100, 407.4, 0, physics: PhysicsMode.Float32).State;
            var inputs = Enumerable.Range(0, 260).Select(i => (i & 1) == 0 ? Input.Right : Input.Left).ToList();
            inputs.Add(Input.NudgeRight);
            var simple = InputSimplifier.Simplify(inputs, start, map, (102, 407), PhysicsMode.Float32, 2, default);
            Assert.Equal(inputs.Count, simple.Count);
            Assert.Equal(inputs.Take(2), simple.Take(2));
            Assert.All(simple.Skip(2).SkipLast(1), input => Assert.Equal(Input.Neutral, input));
            Assert.Equal(Input.NudgeRight, simple[^1]);
            Assert.Throws<OperationCanceledException>(() => InputSimplifier.Simplify(inputs, start, map,
                (102, 407), PhysicsMode.Float32, 2, new CancellationToken(true)));
        }
        finally { Player.AllowNudge = previous; }
    }
}
