using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;

public class TestJtoolVines
{
    private readonly CollisionMap legacy;
    private readonly CollisionMap map;

    public TestJtoolVines()
    {
        if (Application.Current == null) new Application();
        legacy = new Map(new()
        {
            new(160, 240, ObjectType.VineLeft),
            new(256, 64, ObjectType.VineRight)
        }).CollisionMap;
        map = legacy.WithJtoolVines();
    }

    private static State At(int x, double y) => new() { X = x, Y = y };
    private State Step(State s, Input input) => Player.Update(s, input, map, PhysicsMode.Float32)!.Value;

    [Fact]
    public void GmsReachIsIndependentOfFacingAndExcludesDiagonalCorners()
    {
        foreach (bool facing in new[] { false, true })
        {
            for (int y = 229; y <= 286; y++)
            for (int x = 169; x <= 201; x++)
            {
                bool hit = x >= 172 && x <= 197 && y >= 231 && y <= 284 &&
                    !((x == 172 || x == 197) && (y == 231 || y == 284));
                Assert.Equal(hit, map.GetVineDistance(x, y, ObjectType.VineLeft, facing) != VineDistance.FAR);
                Assert.Equal(hit, map.GetVineDistance(x + 78, y - 176, ObjectType.VineRight, facing) != VineDistance.FAR);
            }
        }
        Assert.Equal(VineDistance.EDGE, legacy.GetVineDistance(199, 237, ObjectType.VineLeft, false));
        Assert.Equal(202, Step(At(199, 237), Input.Jump | Input.Right).X);
        Assert.Equal(214, Player.Update(At(199, 237), Input.Right, legacy)!.Value.X);
    }

    [Theory]
    [InlineData(197, 242, Input.Right, 1)]
    [InlineData(250, 65, Input.Left, -1)]
    public void FreshPressUsesJumpHoldAndRelease(int x, int y, Input away, int sign)
    {
        var s = At(x, y);
        var detach = Step(s, away);
        Assert.Equal(x + sign * 3, detach.X);
        Assert.Equal((double)2.4f, detach.VSpeed);
        var boost = Step(s, away | Input.Jump);
        Assert.Equal(x + sign * 15, boost.X);
        Assert.Equal((double)(-8.6f), boost.VSpeed);
        var armed = Step(s, Input.Jump);
        Assert.Equal(boost.X, Step(armed, away).X);
        Assert.Equal(detach.X, Step(armed, away | Input.Release).X);
        Assert.Equal(detach.X, Step(s, away | Input.Jump | Input.Release).X);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EntryBySharedStepRemembersHeldDirectionAndKeys(bool fine)
    {
        var start = At(170, 240) with { AppleTick = 12 };
        var next = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        int count = PlayerNode.GetNeighborCandidates(start, map, next, false, true, PhysicsMode.Float32, fine);
        var entry = Assert.Single(next.Take(count).Where(n => n.Input == Input.Right)).State;
        Assert.Equal(Step(start, Input.Right), entry);
        Assert.Equal(entry, new SearchNode(entry, 1).State);
        var slide = Step(entry, Input.Right | Input.Jump);
        Assert.Equal(entry.X + 3, slide.X);
        Assert.Equal(slide.X + 15, Step(Step(slide, Input.Neutral), Input.Right).X);
        var keys = new VisitedStateSet(fine);
        foreach (var held in new[] { Input.Neutral, Input.Jump, Input.Right, Input.Right | Input.Jump })
        {
            var s = entry with { VineInput = held, AppleTick = 25, VSpeed = -8.6 };
            Assert.Equal(held, new SearchNode(s, 1).State.VineInput);
            var key = PlayerNode.StateKey(s, true, fine);
            Assert.True(keys.Add(key));
            Assert.False(keys.Add(key));
        }
        Assert.Equal(4, keys.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SolverCanBoostWithoutDoubleJumpAndKeepsLegacyMapSeparate(bool layered)
    {
        var s = new Search((197, 242), (212, 233), legacy)
        {
            UseJtoolVines = true, UseFloat32 = true, DisableCactus = true, UseLayeredBfs = layered
        };
        Assert.True(s.RunAStar(0).Success);
        Assert.Equal(Input.Right | Input.Jump, Assert.Single(s.Candidates[0].Inputs));
        Assert.False(legacy.JtoolVines);
        var candidates = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        var count = PlayerNode.GetNeighborCandidates(At(197, 242) with { Flags = Bools.JumpReleased },
            s.CollisionMap, candidates, true, true);
        Assert.Contains(candidates.Take(count), n => n.State.X == 212 && n.Input == (Input.Right | Input.Jump));
        Assert.DoesNotContain(candidates.Take(count), n => n.Input == (Input.Right | Input.Release));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASecondHeldStepRetainsTheBoostThroughBothSearchQueues(bool layered)
    {
        var start = At(270, 80);
        var first = Step(start, Input.Left | Input.Jump);
        Assert.Equal((255, -15), (first.X, first.VineSpeed));
        var packed = new SearchNode(first with { AppleTick = AppleClock.FixedB }, 9).State;
        Assert.Equal(first with { AppleTick = AppleClock.FixedB }, packed);
        foreach (bool fine in new[] { false, true })
            Assert.NotEqual(PlayerNode.StateKey(first, true, fine),
                PlayerNode.StateKey(first with { VineSpeed = -3 }, true, fine));
        var second = Step(packed, Input.Left | Input.Release);
        Assert.Equal(240, second.X);
        Assert.Equal((double)2.4f, second.VSpeed);
        Assert.Equal(0, second.VineSpeed);
        var solver = new Search((270, 80), (240, 74), map) { UseFloat32 = true, UseLayeredBfs = layered };
        Assert.True(solver.RunAStar().Success);
        Assert.Equal(2, Assert.Single(solver.Candidates).Frames);
    }

    [Fact]
    public void ArrowsFlipImmediatelyAndWarpUsesTheShiftedMask()
    {
        var original = new CollisionMap(new Dictionary<(int, int), CollisionType>
        {
            [(100, 100)] = CollisionType.GravityArrowUp | CollisionType.Warp,
            [(103, 100)] = CollisionType.GravityArrowDown
        }, null);
        var profile = original.WithJtoolPhysics();
        var start = At(100, 100);
        const Bools inverted = Bools.InvertedGravity | Bools.ParentInvertedGravity;
        var upsideDown = Player.Update(start, Input.Neutral, profile)!.Value;
        Assert.Equal(96.4, upsideDown.Y, 8);
        Assert.Equal(0, upsideDown.VSpeed);
        Assert.Equal(inverted | Bools.CanDJump, upsideDown.Flags);
        Assert.True(profile.OnWarp(upsideDown));
        Assert.False(original.OnWarp(upsideDown));
        Assert.Equal(100.4, Player.Update(start, Input.Neutral, original)!.Value.Y, 8);
        var upright = Player.Update(upsideDown, Input.Right, profile)!.Value;
        Assert.Equal(100, upright.Y, 8);
        Assert.Equal(0, upright.VSpeed);
        Assert.Equal(Bools.None, upright.Flags & inverted);
        Assert.False(profile.JtoolVines);
    }

    [Fact]
    public void ExtendedMaskRowsDoNotExtendPlayerBounds()
    {
        var grid = new CollisionType[Map.WIDTH, Map.MaskHeight];
        grid[100, 612] = CollisionType.Killer;
        var profile = new CollisionMap(grid, null, new VineDistance[Map.WIDTH, Map.MaskHeight, 4]).WithJtoolPhysics();
        Assert.Equal(CollisionType.Killer, profile.GetCollisionTypes(100, 608, true));
        Assert.Equal(CollisionType.None, profile.WithJtoolPhysics(false).GetCollisionTypes(100, 608, true));
        Assert.True(Player.IsAlive(At(100, 608)));
        Assert.False(Player.IsAlive(At(100, 608.01)));
    }

    [Fact]
    public void LandingResolvesBeforeTheKillerAndRechecksTheLandingPixel()
    {
        var cells = new Dictionary<(int, int), CollisionType>
        {
            [(100, 94)] = CollisionType.Platform | CollisionType.Killer,
            [(100, 95)] = CollisionType.Platform | CollisionType.Killer,
            [(100, 91)] = CollisionType.Platform,
            [(100, 125)] = CollisionType.Platform
        };
        CollisionMap Build() => new(cells, new() { new(96, 100, ObjectType.Platform) });
        var original = Build();
        var profile = original.WithJtoolPhysics();
        Assert.Null(Player.Update(At(100, 94), Input.Neutral, original));
        var landed = Player.Update(At(100, 94), Input.Neutral, profile)!.Value;
        Assert.Equal(91, landed.Y);
        Assert.True(landed.Flags.HasFlag(Bools.OnPlatform));
        cells[(100, 91)] |= CollisionType.Killer;
        Assert.Null(Player.Update(At(100, 94), Input.Neutral, Build().WithJtoolPhysics()));
        var flipped = At(100, 121) with { Flags = Bools.InvertedGravity | Bools.ParentInvertedGravity };
        Assert.Equal(124, Player.Update(flipped, Input.Neutral, profile)!.Value.Y);
    }
}
