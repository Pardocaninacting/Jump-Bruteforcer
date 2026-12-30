using Jump_Bruteforcer;
using System.Windows;
namespace TestBrute;

public class TestWalls
{
    [Theory]
    [InlineData(50,1,1)]
    [InlineData(50,1,2)]
    [InlineData(51,-1,1)]
    [InlineData(52,-1,2)]
    public void WallEndsBeforeFrameEnds(int end,int dir,int gap){
        var cells=new Dictionary<(int,int),CollisionType>();
        for(int i=1;i<=2;i++)cells[(end+i*dir,100)]=CollisionType.Solid;
        cells[(end+(3-gap)*dir,102)]=CollisionType.Solid;
        var map=new CollisionMap(cells,[]);
        var a=new PlayerNode(end-dir*gap,100,1.6).State;
        var k=dir==1?Input.Right:Input.Left;
        var b=Player.Update(a,k,map)!.Value;
        var e=PhaseTrail.Observe(map,a,k,b,1);
        Assert.Equal(ShiftKind.Wall,e.Kind);
        Assert.Equal(100,e.Probe);
        Assert.Equal(102,e.Row);
        Assert.Equal(end,e.X);
        Assert.Contains(WallMap.Find(map),w=>w.Covers(e.X,e.Probe,e.Sign)&&(w.Mask&(1<<e.Enter))!=0);
        if(gap==1)Assert.False(map.Collision[e.X+dir,e.Row].HasFlag(CollisionType.Solid));
    }
    [Fact] public void ExcludeFalseEventsAndIncompleteTraces(){
        var map=new CollisionMap(new(){[(53,120)]=CollisionType.Solid},[]);
        var a=new PlayerNode(50,120,0).State;
        Assert.Equal(ShiftKind.Nudge,PhaseTrail.Observe(map,a,Input.NudgeRight,a with{X=51},1).Kind);
        Assert.DoesNotContain(WallMap.Find(map),f=>f.Covers(52,120,1)&&(f.Mask&(1<<0))!=0);
        Assert.Throws<OperationCanceledException>(()=>WallMap.Find(map,new CancellationToken(true)));
        var open=new CollisionMap(null,[]);
        Assert.Null(PhaseTrail.Read(open,a,[Input.Right],PhysicsMode.Double,(70,120)));
        Assert.Null(PhaseTrail.Read(open,a,[Input.Right],PhysicsMode.Double,(53,120),new(53,120,53,120),prefix:true));
        Assert.Empty(PhaseTrail.Read(open,a,[Input.Right],PhysicsMode.Double,(53,120))!.Changes);
    }
    static CollisionMap Room(){
        if(Application.Current==null)new Application();
        return Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\32px_precision.jmap")).CollisionMap;
    }
    [Theory]
    [InlineData(true,474,181,306,398)]
    [InlineData(false,666,215,308,400)]
    public void IdentifyAndReplayBothWalls(bool first,int wall,int f1,int f2,int hit){
        var map=Room();
        var token=new SearchMonitor(default);
        var s=Search.RunAuto((49,567),(702,279),map,0,0,new(500000,9000000,7000000,1000000,2500000,Guide:first?Guidance.FirstWall:Guidance.Try),token);
        var mark=s.Advice!.Pick!.Floor;
        var c=Assert.Single(s.Candidates);
        var t=s.ChangesFor(c,mark)!;
        Assert.Equal(hit,t.MarkFrame);
        Assert.Equal(5,t.Changes.Length);
        Assert.True(s.AlsoReplays);
        Assert.True(s.AutoVisited<=20000000);
        Assert.Equal((f1,wall,0),(t.Changes[0].Frame,t.Changes[0].X,t.Changes[0].Exit));
        Assert.Equal((f2,506,2),(t.Changes[1].Frame,t.Changes[1].X,t.Changes[1].Exit));
        Assert.Equal(wall,token.WallPrefix!.Changes[0].X);
        Assert.True(token.WallPrefix.Visited<s.AutoVisited);
        Assert.Equal(2,token.WallPrefix.Changes.Length);
    }
    [Fact] public void PreserveOnlyVerifiedPrefixWhenTheTrialFails(){
        var map=Room();var token=new SearchMonitor(default);
        var s=Search.RunAuto((49,567),(702,279),map,0,0,new(500000,5000000,5000000,1000000,2500000,Guide:Guidance.FirstWall),token);
        Assert.Empty(s.Candidates);
        Assert.False(s.Advice!.Confirmed);
        Assert.Equal(14000000,s.AutoVisited);
        var p=token.WallPrefix!;
        Assert.Equal(418,p.MarkFrame);
        Assert.Equal(p.Frames,p.MarkFrame);
        Assert.NotNull(PhaseTrail.Read(map,new PlayerNode(49,567,0).State,p.Keys!,p.Physics,(702,279),s.Advice.Pick!.Floor,
            prefix:true,expected:p.Points));
    }
}
