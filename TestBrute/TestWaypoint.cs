using System.Windows;
using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestWaypoint
{
    private static CollisionMap Hall()
    {
        if(Application.Current==null)new Application();
        var pixels=new Dictionary<(int,int),CollisionType>();
        for(int x=0;x<Map.WIDTH;x++)
            pixels[(x,201)]=pixels[(x,199)]=CollisionType.Solid;
        return new(pixels,[]);
    }

    private static Search Run(CollisionMap map,Waypoint mark,int limit=30000,bool single=false,CancellationToken token=default)
        =>Search.RunAuto((100,200.4),(112,200),map,0,0,
            new AutoPolicy(First:limit,Compact:0,Swap:0,Weighted:0,Fine:0,
                FloatFallback:false,FloatOnly:single,Via:mark),new SearchMonitor(token));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RevisitTheStartOnTheWayBack(bool single)
    {
        var map=Hall();
        var mark=new Waypoint(88,200,88,200,1,true);
        var run=Run(map,mark,single:single);
        var best=Assert.Single(run.Candidates);
        Assert.True(run.ViaFrame>0);
        Assert.Equal(88,run.ViaState.X);
        Assert.Equal(single,run.UseFloat32);
        Assert.True(run.AlsoReplays);
        Assert.Contains(best.Points.Skip(run.ViaFrame+1),p=>p.X==100);
        Assert.True(run.ViaReplay(best.Inputs,run.Physics,out int frame,out _));
        Assert.Equal(run.ViaFrame,frame);
        Assert.False(run.ViaReplay(Enumerable.Repeat((Input)2,4).ToList(),run.Physics,out _,out _));
        Assert.True(run.AutoVisited<=30000);
        int visits=run.AutoVisited;
        Assert.True(run.CheckExisting(new(100,200,100,200,1,true)));
        Assert.Equal(0,run.ViaFrame);
        Assert.False(run.CheckExisting(new(199,200,199,200,1,true)));
        Assert.Equal(0,run.ViaFrame);
        Assert.Equal(visits,run.AutoVisited);
        Assert.Same(best,Assert.Single(run.Candidates));
    }

    [Fact]
    public void PreflightAndProgressAreDifferent()
    {
        var map=Hall();
        var a=new Waypoint(88,200,88,200,1,true);
        Assert.Equal("Phase",(a with{XA=0}).Invalid(map));
        Assert.Equal("Bounds",(a with{Left=-1}).Invalid(map));
        Assert.Equal("Blocked",new Waypoint(88,199,88,199).Invalid(map));
        Assert.Equal("Floor",new Waypoint(88,188,88,188,Stand:true).Invalid(map));
        var wrong=Run(map,a with{XA=0});
        Assert.Equal(0,wrong.AutoVisited);
        Assert.Contains("XA",wrong.DisplayStrategy(TextCatalog.English));
        var before=Run(map,a,1);
        Assert.True(before.AutoIncomplete&&!before.ViaTouched);
        var after=Run(map,a with{Left=100,Right=100},1);
        Assert.True(after.AutoIncomplete&&after.ViaTouched);
        Assert.Empty(before.Candidates);
        Assert.Empty(after.Candidates);
        var atRoot=Run(map,a with{Left=100,Right=100});
        Assert.Equal(0,atRoot.ViaFrame);
        Assert.NotEmpty(atRoot.Candidates);
        Assert.Throws<OperationCanceledException>(()=>Run(map,a,token:new CancellationToken(true)));
    }

    [Fact]
    public void SelectACompleteSurfaceAndCheckRealFlags()
    {
        var map=Hall();
        var a=Waypoint.Select(map,110,201);
        Assert.Equal(new Waypoint(0,200,Map.WIDTH-1,200,Stand:true),a);
        var root=new PlayerNode(100,200.4,0).State;
        Assert.True(a.Matches(root,map));
        Assert.False(a.Matches(root with{VSpeed=.4},map));
        Assert.False(a.Matches(root with{Flags=Bools.None},map));
        var pass=a with{Stand=false,Jump=true};
        Assert.True(pass.Matches(root with{VSpeed=.4},map));
        Assert.False(pass.Matches(root with{Flags=Bools.None},map));
        Assert.False(pass.Matches(root with{Y=200.6},map));
    }

    [Fact]
    public void EntriesAreDistinctAndBounded()
    {
        var a=new Rescue.Entries();
        var s=new PlayerNode(100,200.4,0).State;
        Assert.True(a.Admit(7,s,true));
        Assert.False(a.Admit(7,s,false));
        Assert.True(a.Admit(7,s with{Y=200.401},false));
        Assert.True(a.Admit(7,s with{VSpeed=.001},false));
        Assert.False(a.Admit(7,s with{VSpeed=.002},false));
        Assert.False(a.Admit(8,s,false));
    }

    [Fact]
    public void RefuseWalkingThroughAnEarlyWarp()
    {
        if(Application.Current==null)new Application();
        var pixels=new Dictionary<(int,int),CollisionType>();
        for(int x=0;x<Map.WIDTH;x++)
            pixels[(x,201)]=pixels[(x,199)]=CollisionType.Solid;
        for(int x=94;x<=96;x++)for(int y=0;y<Map.HEIGHT;y++)pixels[(x,y)]=CollisionType.Warp;
        var map=new CollisionMap(pixels,[]);
        var run=Run(map,new(88,200,88,200),5000);
        Assert.Empty(run.Candidates);
        Assert.False(run.ViaTouched);
    }
}
