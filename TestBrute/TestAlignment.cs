using Jump_Bruteforcer;
using Jump_Bruteforcer.Precision;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestAlignment
{
    private const float Target = 343.489990234375f;

    [Fact]
    public void CoordinatesPreserveTheExactFloat()
    {
        Assert.True(AlignmentWindow.ParseY("343.4", "0.49", out float start, out float target));
        Assert.Equal("343.399993896484375", AlignmentSolver.FormatY(start));
        Assert.Equal("343.489990234375", AlignmentSolver.FormatY(target));
        Assert.True(AlignmentWindow.ParseY("343.4", "343.490020751953125", out _, out float adjacent));
        Assert.Equal(MathF.BitIncrement(target), adjacent);
        Assert.False(AlignmentWindow.ParseY("343.4", "NaN", out _, out _));
    }
    // A 76-pixel opening, with optional obstacles. No external fixture required.
    internal static CollisionMap Column(int x = 385, int floor = 344, int ceiling = 267,
        int obstacle = -1, CollisionType type = CollisionType.Killer)
    {
        var cells = new Dictionary<(int,int),CollisionType>();
        for (int row = 0; row < Map.HEIGHT; row++)
            if (row <= ceiling || row >= floor) cells[(x,row)] = CollisionType.Solid;
        if (obstacle >= 0)
            for (int i = 0; i < 6; i++) cells[(x,obstacle + i)] = type;
        return new(cells, null);
    }

    [Theory]
    [InlineData(343.4, false, 2, 33)]
    [InlineData(343.4, true, 2, 63)]
    [InlineData(343.35992431640625, false, 1, 31)]
    [InlineData(343.36, false, 2, 40)]
    [InlineData(343.36, true, 3, 104)]
    [InlineData(343.1002197265625, false, 4, 68)]
    [InlineData(343.489959716796875, false, 1, 28)]
    [InlineData(343.490020751953125, false, 2, 38)]
    [InlineData(343.489990234375, false, 0, 0)]
    public void MatchesReference(double y, bool restOnly, int presses, int frames)
    {
        var r = AlignmentSolver.Solve(Column(), 385, (float)y, Target, restOnly)!;
        Assert.Equal(presses, r.Jumps.Count);
        Assert.Equal(frames, r.Inputs.Count);
        Assert.Equal(frames + 1, r.Frames.Count);
        Assert.Equal(new AlignmentFrame((float)y, 0, true), r.Frames[0]);
        Assert.Equal(new AlignmentFrame(Target, 0, true), r.Frames[^1]);
        Assert.Equal(presses, r.Inputs.Count(k => k.HasFlag(Input.Release)));
        Assert.Equal(frames, SearchOutput.GetMacro(r.Inputs).Count(c => c == '>'));
        if (presses > 0) Assert.Equal((double)Target, r.Jumps.Last().EndY);
        if (restOnly) Assert.All(r.Jumps,j=>Assert.Equal("Ground",j.Kind));
        if (frames == 33)
        {
            Assert.Equal("2f 4p 5f", r.Notation(restOnly));
            Assert.Equal(new[] { 1, 6 }, r.Jumps.Select(j=>j.Press));
            Assert.Equal(new[] { 2, 10 }, r.Jumps.Select(j=>j.Release));
        }
        if (frames == 63) Assert.Equal("6f → 14f", r.Notation(restOnly));
        if (frames == 68)
            Assert.Equal(new[] { "Ground", "Double", "Early", "Double" }, r.Jumps.Select(j => j.Kind));
    }

    [Fact]
    public void InspectorDistinguishesArrivalFromRest()
    {
        var map = Column();
        var result = AlignmentSolver.Solve(map, 385, 343.4f, Target)!;
        var column = new AlignmentColumn(map, 385, 343.4f, Target);
        var track = new FrameTrack(result, 385, column, result.Notation(false));
        Assert.Equal(new GoalTiming(32, 33), track.Timing);
        Assert.Equal((343 + 3277 / 32768f, 343 + 16383 / 32768f), track.RestBand);
        Assert.Equal(new[] { 1, 2, 6, 10 }, track.Events);
        Assert.Equal(result.Jumps[0].EndY, track.Points[5].Y);
        Assert.Equal(Target, track.Points[32].Y);
        Assert.False(result.Frames[32].AtRest);
        Assert.NotEqual(0f, result.Frames[32].Speed);
        Assert.True(result.Frames[33].AtRest);
    }

    [Fact]
    public void SupportsDifferentColumnsAndClearance()
    {
        // A one-frame tap on open ground.
        var open = Column(350, 408, -1);
        var r = AlignmentSolver.Solve(open, 350, 407.4f, 407.350006103515625f, true)!;
        Assert.Single(r.Jumps);
        Assert.Equal(Input.Jump | Input.Release, r.Inputs[0]);
        // A very low ceiling blocks that arc.
        Assert.Null(AlignmentSolver.Solve(Column(350,408,406),350,407.4f,407.350006103515625f,true));
    }

    [Fact]
    public void RejectsInvalidStandingStatesAndSpecialObjects()
    {
        var map = Column();
        Assert.Throws<ArgumentException>(() => AlignmentSolver.Solve(map,385,343,Target));
        Assert.Throws<ArgumentException>(() => AlignmentSolver.Solve(map,385,343.4f,343.5f));
        Assert.Throws<ArgumentException>(() => AlignmentSolver.Solve(map,385,343.4f,float.NaN));
        Assert.Throws<ArgumentException>(() => AlignmentSolver.Solve(map,386,343.4f,Target));
        Assert.Throws<ArgumentException>(() => AlignmentSolver.Solve(
            Column(obstacle:315,type:CollisionType.Water2),385,343.4f,Target));
    }

    [Fact]
    public void CannotJumpThroughHazardAndCanCancel()
    {
        var map = Column(obstacle:335);
        Assert.Null(AlignmentSolver.Solve(map,385,343.4f,Target,true));
        Assert.Throws<OperationCanceledException>(() =>
            AlignmentSolver.Solve(map,385,343.4f,Target,cancellation:new CancellationToken(true)));
    }
}
