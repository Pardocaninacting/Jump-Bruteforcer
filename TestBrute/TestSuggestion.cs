using Jump_Bruteforcer;
using System.Windows;
namespace TestBrute;

public class TestSuggestion
{
    static CollisionMap Source()
    {
        if(Application.Current==null)new Application();
        return Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\32px_precision.jmap")).CollisionMap;
    }

    [Theory]
    [InlineData(189,0)]
    [InlineData(190,1)]
    [InlineData(191,2)]
    public void GapMovesAndWideningSuppressesAdvice(int slot, int xa)
    {
        var a=Variant.Corridor(slot,1);
        Assert.Equal(xa,a.Pick?.Floor.XA);
        Assert.True(a.Pick!.Hits>=2);
        Assert.True(a.Pick.Floor.Stand);
        Assert.Null(Variant.Corridor(slot,2).Pick);
        Assert.Null(Variant.Corridor(slot,3).Pick);
        Assert.True(a.States<=160000);
    }

    [Fact]
    public void DoNotGuessWithoutFrontierOrEvidence()
    {
        Assert.Null(Variant.Corridor(190,1,hot:false).Pick);
        Assert.Null(Variant.Corridor(190,1,sampled:true).Pick);
        Assert.Null(Variant.Corridor(190,1,wet:true).Pick);
        var shortRun=Variant.Corridor(190,1,4096);
        Assert.Null(shortRun.Pick);
        Assert.InRange(shortRun.States,0,4096);
        Assert.Throws<OperationCanceledException>(()=>Variant.Corridor(190,1,token:new CancellationToken(true)));
    }

    [Theory]
    [InlineData(false,0,2)]
    [InlineData(false,1,0)]
    [InlineData(false,2,1)]
    [InlineData(true,0,0)]
    [InlineData(true,1,1)]
    [InlineData(true,2,2)]
    public void TranslationAndReflectionRecomputeThePhase(bool mirror,int shift,int expected)
    {
        var (map,x,gx)=Variant.Transform(Source(),mirror,shift);
        var (a,count)=Variant.Run(map,x,gx);
        Assert.True(count>0);
        int left=(mirror?486:261)+shift;
        Assert.Equal(new Waypoint(left,567,left+53,567,expected,true),a.Pick?.Floor);
        Assert.Equal(4,a.Pick!.Hits);
        Assert.Equal(9,a.Pick!.Samples);
    }

    [Fact]
    public void TheWholeRouteMustValidateAndTheTrialIsCharged()
    {
        var map=Source();
        var p=new AutoPolicy(500000,9000000,7000000,1000000,2500000,Guide:Guidance.Try);
        var monitor=new SearchMonitor(default);
        var run=Search.RunAuto((49,567.4),(702,279),map,0,0,p,monitor);
        Assert.True(run.Advice is {Attempted:true,Confirmed:true});
        Assert.Equal(399,run.SuggestedFrame);
        Assert.Equal(run.ViaFrame,run.SuggestedFrame);
        Assert.Equal(500000+253523+271038+run.Advice!.States+run.Advice.AttemptStates,run.AutoVisited);
        Assert.True(run.AutoVisited<=p.Total);
        var candidate=Assert.Single(run.Candidates);
        Assert.True(run.ViaReplay(candidate.Inputs,PhysicsMode.Double,out _,out _));
        Assert.True(run.ViaReplay(candidate.Inputs,PhysicsMode.Float32,out _,out _));
        Assert.Equal(1040,candidate.Frames);
    }

    [Fact]
    public void ExplicitWaypointWins()
    {
        var map=Source();
        var mark=new Waypoint(49,567,49,567,2);
        var run=Search.RunAuto((49,567),(702,279),map,0,0,new(Via:mark,Guide:Guidance.Try),new(default));
        Assert.Equal("Phase",run.ViaProblem);
        Assert.Null(run.Advice);
        Assert.Empty(run.Candidates);
        Assert.Equal(0,run.AutoVisited);
    }
}
