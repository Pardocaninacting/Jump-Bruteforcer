using System.Windows;
using Jump_Bruteforcer;

namespace TestBrute;

public class TestSearchTiming
{
    [Fact]
    public void QueuePreservesFlagsAndClockIndependently()
    {
        for (byte tick = 0; tick <= AppleClock.FixedB; tick++)
        for (int bits = 0; bits < 64; bits++)
        {
            var flags = (Bools)bits;
            var state = new State { X = 800, Y = 407.4, VSpeed = -3.5, AppleTick = tick, Flags = flags };
            var node = new SearchNode(state, 123);
            Assert.Equal(flags, node.Flags);
            Assert.Equal(tick, node.State.AppleTick);
            Assert.Equal(state, node.State);
            Assert.Equal(tick, (node.State with { Flags = Bools.None }).AppleTick);
            Assert.Equal(flags, (node.State with { AppleTick = 0 }).Flags);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HorizontalSharingMatchesSeparateSimulation(bool apples)
    {
        if (Application.Current == null) new Application();
        var objects = new List<Jump_Bruteforcer.Object>
        {
            new(128, 416, ObjectType.Block),
            new(256, 400, ObjectType.Platform),
            new(480, 300, ObjectType.VineRight)
        };
        if (apples) objects.Add(new(160, 384, ObjectType.Apple));
        var map = new Map(objects).CollisionMap;
        var states = new[]
        {
            new PlayerNode(0, 350.5, -4.35).State,
            new PlayerNode(800, 350.5, 1.45).State,
            new PlayerNode(150, 406.6, 0).State,
            new PlayerNode(150, 407.4, 0).State,
            new PlayerNode(263, 391, 0, Bools.OnPlatform | Bools.CanDJump).State,
            new PlayerNode(476, 303, -2.25, Bools.FacingRight).State,
            new PlayerNode(350, 250.25, 1.6, Bools.InvertedGravity | Bools.ParentInvertedGravity | Bools.CanDJump).State
        };
        var direct = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        var shared = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        bool share = PlayerNode.ShareHorizontal, nudge = Player.AllowNudge;
        try
        {
            Player.AllowNudge = true;
            foreach (var original in states)
            foreach (var physics in new[] { PhysicsMode.Double, PhysicsMode.Float32 })
            foreach (byte tick in new byte[] { 14, 15, 29, AppleClock.FixedA, AppleClock.FixedB })
            for (int options = 0; options < 8; options++)
            {
                bool fine = (options & 1) != 0, ignoreFacing = (options & 2) != 0, noCactus = (options & 4) != 0;
                var state = original with { Y = physics.Store(original.Y), VSpeed = physics.Store(original.VSpeed), AppleTick = tick };
                PlayerNode.ShareHorizontal = false;
                int count = PlayerNode.GetNeighborCandidates(state, map, direct, noCactus, ignoreFacing, physics, fine);
                PlayerNode.ShareHorizontal = true;
                Assert.Equal(count, PlayerNode.GetNeighborCandidates(state, map, shared, noCactus, ignoreFacing, physics, fine));
                for (int i = 0; i < count; i++)
                {
                    Assert.Equal(direct[i], shared[i]);
                    Assert.Equal(apples ? AppleClock.Next(tick) : 0, shared[i].State.AppleTick);
                    Assert.Equal(PlayerNode.StateKey(shared[i].State, ignoreFacing, fine), shared[i].Key);
                }
            }
        }
        finally
        {
            PlayerNode.ShareHorizontal = share;
            Player.AllowNudge = nudge;
        }
    }

    [Fact]
    public void GravityTransitionKeepsSeparateJumpAndVineProbes()
    {
        var map = new CollisionMap(new Dictionary<(int, int), CollisionType> { [(100, 302)] = CollisionType.Solid }, null);
        var state = new State { X = 100, Y = 300, Flags = Bools.InvertedGravity };
        var context = Player.PrepareUpdateContext(state, map);
        Assert.Equal(CollisionType.None, context.JumpCollision);
        Assert.False(context.VineSpaceFree);
        context = Player.PrepareUpdateContext(state with { Flags = Bools.InvertedGravity | Bools.ParentInvertedGravity }, map);
        Assert.Equal(CollisionType.Solid, context.JumpCollision);
        Assert.False(context.VineSpaceFree);
    }
}
