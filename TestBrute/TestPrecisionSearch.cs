using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;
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
    public void FloatRouteReplaysThroughCandidateCollection(bool layered)
    {
        var map = Load("floor");
        var s = new Search((419, 407.4), (476, 407), map)
            { UseFloat32 = true, UseLayeredBfs = layered, CandidateCount = 2 };
        Assert.True(s.RunAStar().Success);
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
