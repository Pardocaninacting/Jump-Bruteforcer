using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;

public class TestAutoRefinement
{
    public TestAutoRefinement()
    {
        if (Application.Current == null) new Application();
    }

    [Fact]
    public void RefineOnlyChangesTheSelectedSpelling()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\winter_king_2.jmap")).CollisionMap;
        Search Solve(bool refine) => Search.RunAuto((49, 567.4), (765, 567), map, 0, 0,
            new AutoPolicy(Refine: refine, Shorten: false), new SearchMonitor(default));
        var before = Solve(false);
        var after = Solve(true);
        var a = Assert.Single(before.Candidates);
        var b = Assert.Single(after.Candidates);
        Assert.Equal(before.AutoVisited, after.AutoVisited);
        Assert.Equal(before.AutoStage, after.AutoStage);
        Assert.Equal(before.AutoLog, after.AutoLog);
        Assert.Equal(a.Frames, b.Frames);
        Assert.Equal(a.Effort.Actions, after.OriginalActions);
        Assert.True(b.Effort.Actions < a.Effort.Actions);
        Assert.True(before.AlsoReplays && after.AlsoReplays);
        Assert.Equal(a.ValidAppleStarts, a.ValidAppleStarts & b.ValidAppleStarts);
        Assert.Equal(0, before.RefineSteps);
        Assert.InRange(after.RefineSteps, 1, 1_800_000);
        Assert.Equal(SearchOutput.GetMacro(b.Inputs.ToList()), after.Macro);
        Assert.Contains("Actions ", after.Strat);
        Assert.DoesNotContain("Actions ", before.Strat);
        var root = new PlayerNode(49, 567.4, 0);
        Assert.Equal(SearchOutput.GetPathPoints(root, b.Inputs.ToList(), map).ToArray(), b.Points.ToArray());
    }

    [Fact]
    public void SingleFrameReversalsCanBecomeAWaitAfterTheProtectedPrefix()
    {
        var map = new Map(new() {
            new(128, 416, ObjectType.Block), new(160, 416, ObjectType.Block)
        }).CollisionMap;
        var root = new PlayerNode(145, 407.4, 0).State;
        var alt = new PlayerNode(145, 407.4, 0, physics: PhysicsMode.Float32).State;
        var original = new List<Input> { Input.Right, Input.Left, Input.Right, Input.Left,
            Input.Right, Input.Left, Input.Right, Input.Left, Input.Right, Input.Left };
        var editor = new RouteRefiner(original, root, alt, map, (145, 407), PhysicsMode.Double, 2, default);
        var result = editor.Run();
        Assert.Equal(original.Count, result.Count);
        Assert.Equal(original.Take(2), result.Take(2));
        Assert.Equal(19, InputSimplifier.Measure(original).Actions);
        Assert.True(InputSimplifier.Measure(result).Actions < 19);
        Assert.All(result, i => Assert.Equal(Input.Neutral, i & (Input.NudgeLeft | Input.NudgeRight)));
    }

    [Fact]
    public void SimplificationCannotSpendAWorkingAppleStart()
    {
        var map = new Map(new()
        {
            new(160, 384, ObjectType.Apple), new(128, 416, ObjectType.Block), new(160, 416, ObjectType.Block)
        }).CollisionMap;
        State root = new PlayerNode(150, 407.4, 0).State with { AppleTick = 21 };
        State alternate = new PlayerNode(150, 407.4, 0, physics: PhysicsMode.Float32).State with { AppleTick = 21 };
        var inputs = Enumerable.Repeat(Input.Right, 8).Append(Input.Left).ToList();
        var route = new RouteRefiner(inputs, root, alternate, map, (171, 407), PhysicsMode.Double, 0, default).Run();
        for (byte tick = 0; tick < AppleClock.Period; tick++)
            if (Works(inputs, tick)) Assert.True(Works(route, tick));
        bool Works(List<Input> sequence, byte tick)
        {
            var s = root with { AppleTick = tick };
            foreach (var action in sequence)
            {
                if (Player.Update(s, action, map) is not State next) return false;
                s = next;
            }
            return map.ReachesGoal(s, (171, 407));
        }
    }

    [Fact]
    public void CancellationDuringRefinementLeavesTheOriginalInputsAlone()
    {
        var map = new Map(new() { new(128, 416, ObjectType.Block) }).CollisionMap;
        var root = new PlayerNode(145, 407.4, 0).State;
        var inputs = Enumerable.Repeat(Input.Neutral, 64).ToList();
        using var source = new CancellationTokenSource();
        var editor = new RouteRefiner(inputs, root, root, map, (145, 407), PhysicsMode.Double, 0, source.Token);
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => editor.Run());
        Assert.All(inputs, action => Assert.Equal(Input.Neutral, action));
    }

    [Fact]
    public void ShorterRouteKeepsSearchAndAllDerivedOutputsInSync()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\winter_king_2.jmap")).CollisionMap;
        Search Solve(bool shorten) => Search.RunAuto((49, 567.4), (765, 567), map, 0, 0,
            new AutoPolicy(Shorten: shorten), new SearchMonitor(default));
        var fixedLength = Solve(false);
        var shorter = Solve(true);
        var a = Assert.Single(fixedLength.Candidates);
        var b = Assert.Single(shorter.Candidates);
        Assert.Equal(fixedLength.AutoVisited, shorter.AutoVisited);
        Assert.Equal(fixedLength.AutoLog, shorter.AutoLog);
        Assert.Equal(0, fixedLength.ShortenSteps);
        Assert.Equal(a.Frames, shorter.OriginalFrames);
        Assert.Equal(a.Effort.Actions, shorter.FixedActions);
        Assert.True(b.Frames < a.Frames && b.Effort.Actions <= a.Effort.Actions);
        Assert.True(shorter.Shortcuts > 0);
        Assert.InRange(shorter.ShortenSteps, 1, 3 * a.Frames + Math.Min(1_400_000, 1200 * a.Frames));
        Assert.True(fixedLength.AlsoReplays && shorter.AlsoReplays);
        Assert.Equal(a.ValidAppleStarts, a.ValidAppleStarts & b.ValidAppleStarts);
        Assert.Equal(SearchOutput.GetMacro(b.Inputs.ToList()), shorter.Macro);
        Assert.Contains($"Saved {a.Frames - b.Frames} frames", shorter.Strat);
        var root = new PlayerNode(49, 567.4, 0);
        Assert.Equal(SearchOutput.GetPathPoints(root, b.Inputs.ToList(), map).ToArray(), b.Points.ToArray());
        Assert.Equal(b.Frames + 1, b.Points.Count);
    }

    [Theory]
    [InlineData(14)]
    [InlineData(15)]
    public void CannotDeleteWaitThatAnotherWorkingAppleTickNeeds(byte tick)
    {
        var map = TestAppleClock.Tunnel().CollisionMap;
        State root = new PlayerNode(150, 407.4, 0).State with { AppleTick = tick };
        State other = new PlayerNode(150, 407.4, 0, physics: PhysicsMode.Float32).State with { AppleTick = tick };
        var original = new List<Input> { Input.Neutral, Input.Right };
        // Tick 15 can immediately move right. It must still keep the wait for tick 14.
        Assert.True(Player.Update(root with { AppleTick = 15 }, Input.Right, map).HasValue);
        Assert.False(Player.Update(root with { AppleTick = 14 }, Input.Right, map).HasValue);
        var editor = new RouteShortener(original, root, other, map, (153, 407), PhysicsMode.Double, 0, default);
        Assert.Equal(original, editor.Run());
        Assert.Equal(0, editor.Cuts);
    }

    [Fact]
    public void OnlyRemovesIdleFramesAfterTheLaunchHandoff()
    {
        var map = new Map(new() {
            new(128, 416, ObjectType.Block), new(160, 416, ObjectType.Block)
        }).CollisionMap;
        State root = new PlayerNode(145, 407.4, 0).State;
        State alt = new PlayerNode(145, 407.4, 0, physics: PhysicsMode.Float32).State;
        var original = Enumerable.Repeat(Input.Neutral, 9).Append(Input.Right).ToList();
        var editor = new RouteShortener(original, root, alt, map, (148, 407), PhysicsMode.Double, 2, default);
        var result = editor.Run();
        Assert.Equal(original.Take(3).Append(Input.Right), result);
        Assert.Equal(10, original.Count);
        var locked = new RouteShortener(original, root, alt, map, (148, 407), PhysicsMode.Double, 9, default);
        Assert.Equal(original, locked.Run());
    }

    [Fact]
    public void CanceledShorteningDoesNotOverwriteTheSolvedRoute()
    {
        var map = new Map(new() { new(128, 416, ObjectType.Block) }).CollisionMap;
        var root = new PlayerNode(145, 407.4, 0).State;
        var inputs = Enumerable.Repeat(Input.Neutral, 64).ToList();
        using var source = new CancellationTokenSource();
        var editor = new RouteShortener(inputs, root, root, map, (145, 407), PhysicsMode.Double, 0, source.Token);
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => editor.Run());
        Assert.Equal(64, inputs.Count);
        Assert.All(inputs, action => Assert.Equal(Input.Neutral, action));
    }

    [Fact]
    public void DetourCanUseANewWallAndStillPreserveThePreciseExit()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\ftfa-2.jmap")).CollisionMap;
        Search Solve(bool replan) => Search.RunAuto((183, 567.4), (578, 87), map, 0, 0,
            new AutoPolicy(Replan: replan, Adaptive: false), new SearchMonitor(default));
        var before = Solve(false);
        var after = Solve(true);
        var a = Assert.Single(before.Candidates);
        var b = Assert.Single(after.Candidates);
        Assert.Equal(before.AutoLog, after.AutoLog);
        Assert.Equal(before.AutoVisited, after.AutoVisited);
        Assert.Equal(0, before.ReplanStates);
        Assert.InRange(after.ReplanStates, 1, 600_000);
        Assert.True(after.RebuiltEnding && after.AlsoReplays);
        Assert.Equal(a.Frames, after.BeforeReplanFrames);
        Assert.Equal(a.Effort.Actions, after.BeforeReplanActions);
        Assert.True(b.Frames <= a.Frames - 100 && b.Effort.Actions <= a.Effort.Actions);
        Assert.True(after.ReplanStart > 0);
        Assert.Equal(a.Inputs.Take(after.ReplanStart), b.Inputs.Take(after.ReplanStart));
        Assert.Equal(SearchOutput.GetMacro(b.Inputs.ToList()), after.Macro);
        Assert.Equal(b.Frames + 1, b.Points.Count);
        var root = new PlayerNode(183, 567.4, 0).State;
        var alt = new PlayerNode(183, 567.4, 0, physics: PhysicsMode.Float32).State;
        foreach (var mode in new[] { PhysicsMode.Double, PhysicsMode.Float32 })
        {
            State state = mode == PhysicsMode.Double ? root : alt;
            bool changed = false;
            for (int i = 0; i < b.Frames; i++)
            {
                var step = Player.Update(state, b.Inputs[i], map, mode)!.Value;
                if (i >= after.ReplanStart && state.X % 3 != step.X % 3) changed = true;
                if (mode == PhysicsMode.Double)
                {
                    Assert.Equal(step.X, b.Points[i + 1].X);
                    Assert.Equal(step.Y, b.Points[i + 1].Y);
                }
                Assert.True(Player.IsAlive(step));
                state = step;
            }
            Assert.True(changed);
            Assert.Equal(578, state.X);
            Assert.Equal(87, state.RoundedY);
        }
        var limited = new RouteShortener(a.Inputs.ToList(), root, alt, map, (578, 87), PhysicsMode.Double, 0, default);
        Assert.Equal(a.Inputs.ToArray(), limited.Replan(1).ToArray());
        Assert.Equal(1, limited.DetourStates);
    }

    [Theory]
    [InlineData(Input.Left, Input.Right)]
    [InlineData(Input.Right, Input.Left)]
    [InlineData(Input.Right, Input.Left, true)]
    [InlineData(Input.Left, Input.Right, true)]
    public void UnnecessaryRoundTripCanBeRemovedInEitherDirection(Input outward, Input back, bool vines = false)
    {
        var objects = Enumerable.Range(0, 25).Select(x =>
            new Jump_Bruteforcer.Object(32 * x, 416, ObjectType.Block)).ToList();
        if (vines) objects.Add(new(390, 128, ObjectType.VineRight));
        var map = new Map(objects).CollisionMap;
        var inputs = Enumerable.Repeat(outward, 64).Concat(Enumerable.Repeat(back, 64))
            .Concat(Enumerable.Repeat(back, 40)).ToList();
        inputs[0] |= Input.Jump | Input.Release;
        inputs[128] |= Input.Jump | Input.Release;
        State root = new PlayerNode(390, 407.4, 0).State;
        State alt = new PlayerNode(390, 407.4, 0, physics: PhysicsMode.Float32).State;
        int target = 390 + (back == Input.Right ? 120 : -120);
        var editor = new RouteShortener(inputs, root, alt, map, (target, 407), PhysicsMode.Double, 0, default);
        var result = editor.Replan(100_000);
        Assert.True(result.Count <= 48);
        Assert.Equal(168, inputs.Count);
        Assert.False(editor.TailRebuilt);
        foreach (Input input in result) root = Player.Update(root, input, map)!.Value;
        Assert.Equal(target, root.X);
        Assert.Equal(407, root.RoundedY);
    }

    [Fact]
    public void ReplanKeepsTheLockedPrefixAndCanBeCanceled()
    {
        var map = new Map(new() { new(128, 416, ObjectType.Block) }).CollisionMap;
        State root = new PlayerNode(145, 407.4, 0).State;
        var inputs = Enumerable.Repeat(Input.Neutral, 200).ToList();
        var locked = new RouteShortener(inputs, root, root, map, (145, 407), PhysicsMode.Double, 150, default);
        Assert.Equal(inputs, locked.Replan(600_000));
        Assert.Equal(0, locked.DetourStates);
        using var source = new CancellationTokenSource();
        var editor = new RouteShortener(inputs, root, root, map, (145, 407), PhysicsMode.Double, 0, source.Token);
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => editor.Replan(600_000));
        Assert.All(inputs, action => Assert.Equal(Input.Neutral, action));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReachingAnUpperShelfNeedsTheIntermediateLedge(bool oneWay)
    {
        var pixels = new Dictionary<(int, int), CollisionType>();
        for (int x = 0; x < Map.WIDTH; x++) pixels[(x, 568)] = CollisionType.Solid;
        for (int x = 315; x <= 345; x++) pixels[(x, 408)] = CollisionType.Solid;
        var start = new PlayerNode(312, 567.4, 0).State;
        var end = new PlayerNode(324, 407, 0).State;
        var isolated = new PlatformReach(new CollisionMap(pixels, []), default);
        Assert.Equal(PlatformReach.Unreached, isolated.Steps(start, end, 0));

        var platforms = new List<Jump_Bruteforcer.Object>();
        if (oneWay) platforms.Add(new(480, 496, ObjectType.Platform));
        else for (int x = 480; x <= 510; x++) pixels[(x, 488)] = CollisionType.Solid;
        var map = new CollisionMap(pixels, platforms);
        var graph = new PlatformReach(map, default);
        Assert.True(graph.Supported);
        Assert.InRange(graph.Steps(start, end, 0), 80, 150);
        Assert.Equal(PlatformReach.Unreached, graph.Steps(start, end, 0, right: 419));
        Assert.Equal(CollisionType.None, map.Collision[480, 496]);
    }

    [Theory]
    [InlineData(CollisionType.Solid, true)]
    [InlineData(CollisionType.Killer, false)]
    public void OnlyRealWallsCanSupplyANewAlignment(CollisionType material, bool reachable)
    {
        var pixels = new Dictionary<(int, int), CollisionType>();
        for (int x = 0; x < Map.WIDTH; x++) pixels[(x, 568)] = CollisionType.Solid;
        for (int x = 315; x <= 334; x++) pixels[(x, 567)] = material;
        var map = new CollisionMap(pixels, []);
        var start = new PlayerNode(313, 567.4, 0).State;
        var goal = new PlayerNode(314, 567, 0).State;
        var model = new PlatformReach(map, default);
        Assert.Equal(reachable ? 1 : PlatformReach.Unreached, model.Steps(start, goal, 9, phases: 1 << 2));
        Assert.Equal(reachable, Player.Update(start, Input.Right, map)?.X == 314);
    }

    [Fact]
    public void UnmodelledGravityAndCancellationKeepTheGraphOutOfThePlanner()
    {
        var map = new CollisionMap(new Dictionary<(int, int), CollisionType>
            { [(400, 200)] = CollisionType.GravityArrowUp }, []);
        Assert.False(new PlatformReach(map, default).Supported);
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => new PlatformReach(map, source.Token));
    }

    [Fact]
    public void SameShelfRoundTripProtectsTheFollowingUpperGate()
    {
        // Replayed Float32 movement from the lower ledge. All frames are
        // one-based here. F293 is the last contact before the 40-frame climb.
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\32px_precision.jmap")).CollisionMap;
        var inputs = new List<Input>();
        foreach (int run in new[] { 65, -14, 0, 3, -2, 60, 0, 1, -1, 1, -2, 0, 0, 0, -47, 1, -9, 0, 13, -68, 26, -1, 0, 0, -32 })
            inputs.AddRange(Enumerable.Repeat(run < 0 ? Input.Left : run > 0 ? Input.Right : Input.Neutral, Math.Max(1, Math.Abs(run))));
        foreach (int f in new[] { 1, 34, 66, 84, 100, 102, 113, 133, 144, 166, 167, 180, 191, 226, 262, 294, 315, 334, 342, 352 })
            inputs[f - 1] |= Input.Jump;
        foreach (int f in new[] { 14, 66, 67, 68, 92, 96, 100, 102, 103, 104, 114, 120, 121, 138, 141, 166, 167, 168, 169, 189, 200, 202, 230, 234, 273, 274, 307, 310, 334, 335, 336 })
            inputs[f - 1] |= Input.Release;
        var root = new PlayerNode(313, 567.4000244140625, 0, physics: PhysicsMode.Float32).State;
        RouteShortener Edit() => new(inputs, root, root, map, (293, 358), PhysicsMode.Float32, 0, default);
        var planner = Edit();
        Assert.Equal(354, inputs.Count);
        Assert.Equal((1 << 2, 333), planner.FlightPhases(293));
        Assert.Equal(inputs.ToArray(), planner.Replan(600_000).ToArray());
        Assert.Equal(0, planner.DetourStates);
        Assert.Equal(2, planner.SkippedForPhase);
        Assert.Equal(RouteShortener.ScreenResult.SameClimb, planner.Checks[1].Result);
        var uncheckedAttempt = Edit();
        Assert.Equal(inputs.ToArray(), uncheckedAttempt.Replan(500, screen: false).ToArray());
        Assert.True(uncheckedAttempt.DetourStates > 0);
        Assert.Empty(uncheckedAttempt.Checks);
    }

    [Fact]
    public void ScreeningALongTurnDoesNotChangeThePrimarySearch()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\uwu1.jmap")).CollisionMap;
        Search Run(bool screen) => Search.RunAuto((47, 567.4), (47, 370), map, 0, 0,
            new AutoPolicy(Replan: true, ScreenTurns: screen), new SearchMonitor(default));
        var original = Run(false);
        var screened = Run(true);
        Assert.Equal(original.AutoVisited, screened.AutoVisited);
        Assert.Equal(original.AutoLog, screened.AutoLog);
        Assert.Equal(original.Macro, screened.Macro);
        Assert.True(original.ReplanStates > 0);
        Assert.Equal(0, screened.ReplanStates);
        Assert.Equal(2, screened.SkippedForTurn);
    }

    [Fact]
    public void FlightKeepsMomentumAndDoubleJumpAsSeparateResources()
    {
        var air = new CollisionMap(new Dictionary<(int, int), CollisionType>(), []);
        var graph = new PlatformReach(air, default);
        var start = new PlayerNode(150, 300.2, 0, Bools.None).State;
        var high = start with { Y = 255 };
        int Travel(State from, int ticks = 30) => graph.Fly(from, high, 0, 150, 150, ticks);
        Assert.Equal(PlatformReach.Unreached, Travel(start));
        Assert.Equal(PlatformReach.Unreached, Travel(start with { VSpeed = -4 }));
        Assert.InRange(Travel(start with { VSpeed = -7 }), 1, 17);
        Assert.InRange(Travel(start with { Flags = Bools.CanDJump }), 1, 17);
        Assert.Equal(PlatformReach.Unreached, Travel(start with { Flags = Bools.CanDJump }, 5));
        Assert.Equal(PlatformReach.Unreached, Travel(start));
    }

    [Theory]
    [InlineData(CollisionType.Solid, true)]
    [InlineData(CollisionType.Water2 | CollisionType.Killer, true)]
    [InlineData(CollisionType.Killer, false)]
    public void JumpProbeIncludesTheRowBelowALanding(CollisionType below, bool expected)
    {
        var pixels = new Dictionary<(int, int), CollisionType> { [(300, 301)] = below };
        var map = new CollisionMap(pixels, []);
        State start = new PlayerNode(300, 300.2, 3.1, Bools.None).State;
        var first = Player.Update(start, Input.Jump, map);
        Assert.Equal(expected, first is State s && s.VSpeed < 0);
        var graph = new PlatformReach(map, default);
        int distance = graph.Fly(start, start with { Y = 250 }, 0, 300, 300, 30);
        Assert.Equal(expected, distance != PlatformReach.Unreached);
    }

    [Theory]
    [InlineData(PhysicsMode.Float32)]
    [InlineData(PhysicsMode.Double)]
    public void JumpingOnContactResetsTheIncomingMotion(PhysicsMode mode)
    {
        var map = new CollisionMap(new Dictionary<(int, int), CollisionType>
            { [(300, 301)] = CollisionType.Solid }, []);
        State contact = new PlayerNode(300, 300.2, 7.1, Bools.None, physics: mode).State;
        State stopped = contact with { VSpeed = 0, Flags = Bools.CanDJump };
        foreach (var key in new[] { Input.Jump, Input.Jump | Input.Release })
        {
            var next = Player.Update(contact, key, map, mode)!.Value;
            Assert.Equal(next, Player.Update(stopped, key, map, mode)!.Value);
            Assert.True((next.Flags & Bools.CanDJump) != 0);
            Assert.NotEqual(Player.Update(next, Input.Jump, map, mode),
                Player.Update(next with { Flags = Bools.None }, Input.Jump, map, mode));
        }
    }

    [Fact]
    public void PlatformBodyCanLaunchWithoutProvidingAStationaryBridge()
    {
        State launch = new PlayerNode(300, 300.2, 3.5, Bools.None).State;
        State start = launch with { X = 245 };
        bool Screen(int platformY, bool otherSupport)
        {
            var cells = new Dictionary<(int, int), CollisionType> { [(300, 301)] = CollisionType.Platform };
            if (otherSupport) cells[(309, 301)] = CollisionType.Solid;
            var map = new CollisionMap(cells, [new(300, platformY, ObjectType.Platform)]);
            var next = Player.Update(launch, Input.Jump, map)!.Value;
            Assert.True(next.VSpeed < 0);
            Assert.False(RouteShortener.MovingPlatformContact(start, launch, Input.Neutral, next, map, PhysicsMode.Double));
            Assert.False(RouteShortener.MovingPlatformContact(launch with { VSpeed = 0 }, launch, Input.Jump, next, map, PhysicsMode.Double));
            return RouteShortener.MovingPlatformContact(start, launch, Input.Jump, next, map, PhysicsMode.Double);
        }
        Assert.True(Screen(288, false));
        Assert.False(Screen(309, false));
        Assert.False(Screen(288, true));
    }

    [Fact]
    public void FlightHonorsCancellationEvenAfterGraphConstruction()
    {
        using var source = new CancellationTokenSource();
        var map = new CollisionMap(new Dictionary<(int, int), CollisionType>(), []);
        var graph = new PlatformReach(map, source.Token);
        var start = new PlayerNode(100, 567.4, 0).State;
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => graph.Fly(start, start, 9, 0, 200, 30));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VineImpulseCanClipAgainstAWallAndChangeXa(bool clip)
    {
        var grid = new CollisionType[Map.WIDTH, Map.HEIGHT];
        if (clip)
            for (int x = 207; x <= 214; x++)
                for (int y = 226; y <= 240; y++) grid[x, y] = CollisionType.Solid;
        var vines = new VineDistance[Map.WIDTH, Map.HEIGHT, 4];
        vines[199, 237, (int)VineArrayIdx.VINELEFTFACINGLEFT] = VineDistance.EDGE;
        var map = new CollisionMap(grid, [], vines);
        var graph = new PlatformReach(map, default);
        State launch = new() { X = 199, Y = 237 };
        var hit = Player.Update(launch, Input.Right, map)!.Value;
        Assert.Equal(clip ? 206 : 214, hit.X);
        Assert.Equal(1, graph.Steps(launch, hit, 0));
        Assert.Equal(1, graph.Fly(launch, hit, 0, launch.X, hit.X, 1));
        if (!clip)
        {
            Assert.NotEqual(1, graph.Steps(launch, hit with { X = 206 }, 0));
            Assert.NotEqual(1, graph.Steps(launch, hit with { X = 184 }, 0));
        }
    }

    [Fact]
    public void GmsHeldBoostKeepsBothStepsOfARealFlight()
    {
        var map = new Map(new() { new(256, 64, ObjectType.VineRight) }).CollisionMap.WithJtoolVines();
        var graph = new PlatformReach(map, default);
        State start = new() { X = 270, Y = 80 };
        var first = Player.Update(start, Input.Left | Input.Jump, map, PhysicsMode.Float32)!.Value;
        var last = Player.Update(first, Input.Left | Input.Release, map, PhysicsMode.Float32)!.Value;
        Assert.Equal((255, -15, 240), (first.X, first.VineSpeed, last.X));
        Assert.Equal(1, graph.Fly(first, last, 0, 240, 255, 1));
        Assert.Equal(2, graph.Fly(start, last, 0, 240, 270, 2));
        Assert.Equal(2, graph.Steps(start, last, 0, 240, 270));
    }

    [Theory]
    [InlineData(PhysicsMode.Double, 1)]
    [InlineData(PhysicsMode.Float32, 1)]
    [InlineData(PhysicsMode.Double, -1)]
    [InlineData(PhysicsMode.Float32, -1)]
    public void AnOpen144PixelAscentStaysAvailable(PhysicsMode mode, int dx)
    {
        var grid = new CollisionType[Map.WIDTH, Map.HEIGHT];
        int x = 300 + dx * 114;
        grid[300, 408] = grid[x, 264] = CollisionType.Solid;
        var vines = new VineDistance[Map.WIDTH, Map.HEIGHT, 4];
        vines[50, 400, 0] = VineDistance.EDGE;
        var map = new CollisionMap(grid, [], vines);
        var graph = new PlatformReach(map, default);
        State start = new() { X = 300, Y = 407 };
        State state = start;
        for (int f = 0; f < 40; f++)
        {
            var input = f < 38 ? dx > 0 ? Input.Right : Input.Left : Input.Neutral;
            if (f == 0 || f == 21) input |= Input.Jump;
            state = Player.Update(state, input, map, mode)!.Value;
        }
        Assert.True(graph.Supported);
        Assert.Equal((x, 263, 0d), (state.X, state.RoundedY, state.VSpeed));
        Assert.True(graph.CheckAscent(map, start, state, 9, 185, 415).Possible);
        Assert.InRange(graph.Fly(start, state, 0, 185, 415, 40), 1, 40);
    }

    [Fact]
    public void AscentOnlySeparatesTheCorridorWithoutTheRemoteVines()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\silent_1.jmap")).CollisionMap;
        var graph = new PlatformReach(map, default);
        State start = new() { X = 786, Y = 423 };
        State goal = new() { X = 766, Y = 215 };
        var test = graph.CheckAscent(map, start, goal, 9, 671, 800);
        Assert.False(test.Possible);
        Assert.True(test.Rightmost < test.ExitLeft);
        Assert.True(graph.CheckAscent(map, start, goal, 9, 486, 800).Possible);
    }

    [Fact]
    public void VineGraphDoesNotGuessGravityChanges()
    {
        var grid = new CollisionType[Map.WIDTH, Map.HEIGHT];
        grid[100, 100] = CollisionType.GravityArrowUp;
        var vines = new VineDistance[Map.WIDTH, Map.HEIGHT, 4];
        vines[150, 100, 0] = VineDistance.EDGE;
        var graph = new PlatformReach(new CollisionMap(grid, [], vines), default);
        Assert.False(graph.Supported);
        Assert.Equal(-1, graph.Fly(default, default, 9, 0, 800, 3));
    }

    [Fact]
    public void EarlyReleaseInALowPassageKeepsTheReferenceFlight()
    {
        // F113 to F209 of a Standard replay. Clipping merged velocity
        // bands to headroom used to lose this particular flight.
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\winter_king_2.jmap")).CollisionMap;
        State start = new()
        {
            X = 384, Y = 347.8397499999999, VSpeed = -0.3849999999999991, AppleTick = 23,
            Flags = Bools.CanDJump | Bools.FacingRight
        };
        State at = start;
        for (int f = 0; f < 96; f++)
        {
            Input key = f switch
            {
                >= 26 and <= 34 or >= 39 and <= 45 or 74 => Input.Left,
                73 => Input.Neutral,
                _ => Input.Right
            };
            if (f is 2 or 40 or 53) key |= Input.Jump;
            if (f is 3 or 69) key |= Input.Release;
            at = Player.Update(at, key, map)!.Value;
            Assert.InRange(at.X, 384, 527);
        }
        Assert.Equal((527, 476), (at.X, at.RoundedY));
        var model = new PlatformReach(map, default);
        Assert.InRange(model.Fly(start, at, 9, 384, 527, 96), 1, 96);
    }

    [Theory]
    [InlineData(PhysicsMode.Double)]
    [InlineData(PhysicsMode.Float32)]
    public void DescentRequiresAnAirJumpAtTheRightHeight(PhysicsMode p)
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\che2.jmap")).CollisionMap;
        var graph = new PlatformReach(map, default);
        State start = new() { X = 217, Y = p.Store(275.10315312499984), VSpeed = p.Store(-3.425),
            Flags = Bools.CanDJump | Bools.FacingRight };
        State goal = new() { X = 235, Y = 438.87961874999957, VSpeed = 7.041825 };
        Assert.Equal(PlatformReach.Passage.Unknown, graph.Descent(map, start, goal, 9, 122, 339, 1).Result);
        Assert.Equal(PlatformReach.Passage.Separated, graph.Descent(map, start, goal, 9, 122, 339).Result);

        State throat = new() { X = 319, Y = p == PhysicsMode.Double ? 319.2124656249997 : 319.21258544921875,
            VSpeed = p == PhysicsMode.Double ? 6.142500000000002 : 6.142500877380371, Flags = Bools.FacingRight };
        Assert.Equal(PlatformReach.Passage.Separated, graph.Descent(map, throat, goal, 9, 122, 339).Result);
        // The following isolated control has an extra jump. It isn't an
        // alternative initial state used by the search.
        var test = throat with { Flags = throat.Flags | Bools.CanDJump };
        Assert.Equal(PlatformReach.Passage.Open, graph.Descent(map, test, goal, 9, 122, 339).Result);
        int[] inputs = [0,1,1,1,1,1,12,8,8,1,1,1,1,1,1,1,1,0,0,0,0,0,0,0,0,0,1,1,0,6,
            0,0,0,0,1,1,1,1,1,9,9,9,1,1,0,0,1,0,1,0,1,0,1,1,0,0,0,2,0];
        foreach (var key in inputs) test = Player.Update(test, (Input)key, map, p)!.Value;
        Assert.Equal((235, 439, 0d), (test.X, test.RoundedY, test.VSpeed));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void DiagonalLandingCanPassKillersInTheOriginalColumn(int sign)
    {
        var cells = new Dictionary<(int, int), CollisionType>();
        for (int i = 1; i <= 6; i++) cells[(200, 250 + i)] = CollisionType.Killer;
        for (int i = 257; i < 281; i++)
        {
            cells[(200, i)] = CollisionType.Solid;
            cells[(200 + sign * 3, i)] = CollisionType.Solid;
        }
        var map = new CollisionMap(cells, []);
        var graph = new PlatformReach(map, default);
        State s = new() { X = 200, Y = 250.1, VSpeed = 8.9 };
        var key = sign > 0 ? Input.Right : Input.Left;
        var destination = Player.Update(s, key, map)!.Value;
        Assert.Equal((200 + sign * 3, 256, 0d), (destination.X, destination.RoundedY, destination.VSpeed));
        var check = graph.Descent(map, s, destination, 0, 197, 203);
        Assert.Equal(PlatformReach.Passage.Open, check.Result);
    }

    [Fact]
    public void DescentHasNoIndependentRightToRejectSpecialPhysics()
    {
        var vine = new Map(new() { new(192, 128, ObjectType.VineRight) }).CollisionMap;
        var apple = new Map(new() { new(192, 128, ObjectType.Apple) }).CollisionMap;
        var still = new CollisionMap(new Dictionary<(int, int), CollisionType>(), []);
        var begin = new State { X = 200, Y = 200 };
        var to = begin with { Y = 250 };
        foreach (var map in new[] { vine, apple, still.WithJtoolPhysics() })
            Assert.Equal(PlatformReach.Passage.Unknown, new PlatformReach(map, default)
                .Descent(map, begin, to, 9, 100, 300).Result);
        using var stop = new CancellationTokenSource();
        var model = new PlatformReach(still, stop.Token);
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => model.Descent(still, begin, to, 9, 100, 300));
    }

    [Fact]
    public void LaunchContactResetsMotionButDoesNotCorrectY()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\che2.jmap")).CollisionMap;
        var at = new State { X = 235, Y = 438.87961874999957, VSpeed = 7.041825000000002,
            Flags = Bools.FacingRight };
        const Input key = Input.Left | Input.Jump | Input.Release;
        var next = Player.Update(at, key, map)!.Value;
        var idle = at with { VSpeed = 0, Flags = Bools.CanDJump | Bools.FacingRight };
        Assert.Equal(next, Player.Update(idle, key, map)!.Value);
        Assert.NotEqual(next.Y, Player.Update(idle with { Y = 439 }, key, map)!.Value.Y);
    }

    [Theory]
    [InlineData(PhysicsMode.Double)]
    [InlineData(PhysicsMode.Float32)]
    public void ExtraPassesProtectTheHandoffAndAreDeterministic(PhysicsMode mode)
    {
        var map = new Map(new() {
            new(128, 416, ObjectType.Block), new(160, 416, ObjectType.Block)
        }).CollisionMap;
        var other = mode == PhysicsMode.Double ? PhysicsMode.Float32 : PhysicsMode.Double;
        var root = new PlayerNode(145, 407.4, 0, physics: mode).State;
        var alt = new PlayerNode(145, 407.4, 0, physics: other).State;
        var original = Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? Input.Right : Input.Left).ToList();
        var before = original.ToArray();
        var a = RouteShortener.Repeat(original, root, alt, map, (145, 407), mode, 2, 800000, default);
        var b = RouteShortener.Repeat(original, root, alt, map, (145, 407), mode, 2, 800000, default);
        Assert.True(a.Changed);
        Assert.Equal(a.Steps, b.Steps);
        Assert.Equal(a.Inputs, b.Inputs);
        Assert.Equal(before, original);
        Assert.Equal(before.Take(3), a.Inputs.Take(3));
        Assert.True(a.Inputs.Count <= before.Length);
        Assert.True(InputSimplifier.Measure(a.Inputs).Actions < InputSimplifier.Measure(before).Actions);
        foreach (var physics in new[] { mode, other })
        {
            var s = physics == mode ? root : alt;
            foreach (var input in a.Inputs) s = Player.Update(s, input, map, physics)!.Value;
            Assert.True(map.ReachesGoal(s, (145, 407)));
        }
    }

    [Fact]
    public void CancelingExtraPassesCannotReplaceTheOriginal()
    {
        var map = new CollisionMap(new Dictionary<(int, int), CollisionType>(), []);
        var state = new State { X = 180, Y = 300 };
        var original = Enumerable.Repeat(Input.Right, 10).ToList();
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => RouteShortener.Repeat(original, state, state, map,
            (210, 322), PhysicsMode.Double, 0, 1000, stop.Token));
        Assert.Equal(10, original.Count);
        Assert.All(original, i => Assert.Equal(Input.Right, i));
    }

    [Fact]
    public void ExtraPassesKeepAllWorkingAppleOffsets()
    {
        var map = new Map(new()
        {
            new(160, 384, ObjectType.Apple), new(128, 416, ObjectType.Block), new(160, 416, ObjectType.Block)
        }).CollisionMap;
        var root = new PlayerNode(150, 407.4, 0).State with { AppleTick = 21 };
        var alt = new PlayerNode(150, 407.4, 0, physics: PhysicsMode.Float32).State with { AppleTick = 21 };
        var inputs = Enumerable.Repeat(Input.Right, 8).Append(Input.Left).ToList();
        var result = RouteShortener.Repeat(inputs, root, alt, map, (171, 407), PhysicsMode.Double, 0, 500000, default);
        bool Works(List<Input> list, byte tick)
        {
            var s = root with { AppleTick = tick };
            foreach (var input in list)
            {
                if (Player.Update(s, input, map) is not State z) return false;
                s = z;
            }
            return map.ReachesGoal(s, (171, 407));
        }
        Assert.True(Works(inputs, 21));
        for (byte i = 0; i < AppleClock.Period; i++)
            if (Works(inputs, i)) Assert.True(Works(result.Inputs, i));
    }

    [Fact]
    public void AdaptiveOutputReplaysAndKeepsThePrimaryResult()
    {
        var map = Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\nabla_2.jmap")).CollisionMap;
        Search Solve(bool extra) => Search.RunAuto((753, 183), (217, 220), map, 0, 0,
            new AutoPolicy(Adaptive: extra), new SearchMonitor(default));
        var original = Solve(false);
        var improved = Solve(true);
        var a = Assert.Single(original.Candidates);
        var b = Assert.Single(improved.Candidates);
        Assert.Equal(original.AutoVisited, improved.AutoVisited);
        Assert.Equal(original.AutoLog, improved.AutoLog);
        Assert.Equal(a.Frames, improved.BeforeAdaptiveFrames);
        Assert.Equal(a.Effort.Actions, improved.BeforeAdaptiveActions);
        Assert.InRange(improved.AdaptivePasses, 1, 10);
        Assert.InRange(improved.AdaptiveSteps, 1, 900000 + 12 * a.Frames);
        Assert.Equal(0, original.AdaptiveSteps);
        Assert.True(b.Effort.Actions < a.Effort.Actions);
        Assert.True(b.Frames <= a.Frames);
        Assert.True(original.AlsoReplays && improved.AlsoReplays);
        Assert.Equal(a.ValidAppleStarts, a.ValidAppleStarts & b.ValidAppleStarts);
        Assert.Equal(SearchOutput.GetMacro(b.Inputs.ToList()), improved.Macro);
        Assert.Equal(b.Frames + 1, b.Points.Count);
        Assert.Contains("Adaptive", improved.Strat);
        Assert.DoesNotContain("Adaptive", original.Strat);
    }
}
