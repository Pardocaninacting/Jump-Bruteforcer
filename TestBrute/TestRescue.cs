using Jump_Bruteforcer;
using System.Windows;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestRescue
{
    static Map Room(string name)
    {
        if (Application.Current == null) new Application();
        return Parser.Parse(File.ReadAllText($@"..\..\..\jmaps\{name}.jmap"));
    }

    [Fact]
    public void RecoveryGuideIsSearchableInBothLanguages()
    {
        foreach (var g in new[]{GuideCatalog.Chinese, GuideCatalog.English})
            foreach (var name in new[]{"分段搜索","自适应重试","Adaptive retry"})
                Assert.Equal("sections",g.Filter(name).First().Topics.First().Id);
    }

    [Fact]
    public void RecoveryHonorsCancellationAndExactLimits()
    {
        var room=Room("dt");
        var s=new Search((401,407.4),(602,407),room.CollisionMap);
        s.FloodFill();
        var start=new PlayerNode(401,407.4,0).State;
        foreach (int cap in new[]{0,1,8,173,1000})
        {
            var monitor=new SearchMonitor(default);
            var p=new Rescue(s.CollisionMap,(602,407),s.GoalDistance,monitor,cap);
            Assert.Null(p.Solve(start,PhysicsMode.Double,817746,true,RescueMode.Full,false));
            Assert.Equal(cap,p.Used);
            Assert.InRange(monitor.Visited,0,cap);
        }
        var canceled=new SearchMonitor(new CancellationToken(true));
        var stopped=new Rescue(s.CollisionMap,(602,407),s.GoalDistance,canceled,20);
        Assert.Throws<OperationCanceledException>(()=>stopped.Solve(start,PhysicsMode.Double,10,true,RescueMode.Full,false));
    }

    [Fact]
    public void RecoveryNeverUnlocksSetupOrChangesAFirstPassSuccess()
    {
        var room=Room("needle_extremity_2_ex_2");
        var (x,y)=room.PlayerStart;
        var map=room.CollisionMap;
        var policy=new AutoPolicy();
        var ordinary=Search.RunAuto((376,407.4),(598,407),map,0,0,policy,new SearchMonitor(default));
        var old=Search.RunAuto((376,407.4),(598,407),map,0,0,policy with {Rescue=RescueMode.Off},new SearchMonitor(default));
        Assert.Single(ordinary.Candidates);
        Assert.Equal(old.Macro,ordinary.Macro);
        Assert.Equal(old.AutoVisited,ordinary.AutoVisited);
        Assert.Equal(old.AutoLog,ordinary.AutoLog);
        var s=new Search((x,y),room.Warp,map);
        s.FloodFill();
        var monitor=new SearchMonitor(default);
        var p=new Rescue(map,room.Warp,s.GoalDistance,monitor,3_000_000);
        Assert.Null(p.Solve(new PlayerNode(x,y,0).State,PhysicsMode.Double,602594,false,RescueMode.Full,false));
        Assert.InRange(p.Used,1,3_000_000);
    }

    [Fact]
    public void FloorReturnPreservesTheSearchLimitWhenSetupIsDisabled()
    {
        var map=Room("32px_precision").CollisionMap;
        var s=new Search((49,567.4),(702,279),map);
        s.FloodFill();
        var trace=new List<string>();
        var root=new PlayerNode(49,567.4,0).State;
        var rescue=new Rescue(map,(702,279),s.GoalDistance,new SearchMonitor(default),1_100_000,trace.Add);
        Assert.Null(rescue.Solve(root,PhysicsMode.Double,1_846_037,true,RescueMode.Late,false));
        Assert.Contains(trace,line=>line.StartsWith("column,"));
        Assert.Contains(trace,line=>line.StartsWith("coarse,"));
        Assert.DoesNotContain(trace,line=>line.StartsWith("setup"));
        Assert.Equal(1_100_000,rescue.Used);
    }

    [Theory]
    [InlineData("beat_the_tomodati","Adaptive grid",0)]
    [InlineData("needle_extremity_2_1","Setup retry",1)]
    [InlineData("needle_extremity_2_ex_2","Setup retry",1)]
    [InlineData("rapeechscreen2","Setup retry",1)]
    public void NewRoutesReplayFromTheUnmodifiedStart(string name,string stage,int taps)
    {
        var room=Room(name);
        var (x,y)=room.PlayerStart;
        var policy=new AutoPolicy();
        bool previous=Player.AllowNudge;
        try
        {
            var r=Search.RunAuto((x,y),room.Warp,room.CollisionMap,0,0,policy,new SearchMonitor(default));
            Assert.Equal(stage,r.AutoStage);
            Assert.InRange(r.AutoVisited,1,97_000_000);
            Assert.Equal(97_000_000,policy.Total);
            var route=Assert.Single(r.Candidates);
            Assert.Equal(SearchOutput.GetMacro(route.Inputs.ToList()),r.Macro);
            Assert.True(r.AlsoReplays);
            foreach (var mode in new[]{PhysicsMode.Double, PhysicsMode.Float32})
            {
                var s=new PlayerNode(x,y,0,physics:mode).State;
                int i=0,n=0;
                bool jumped=false;
                foreach (var k in route.Inputs)
                {
                    Assert.False(room.CollisionMap.OnWarp(s));
                    jumped |= (k&Input.Jump)!=0;
                    if ((k&(Input.NudgeLeft|Input.NudgeRight))!=0)
                    {
                        Assert.True(r.SetupOnly && i<r.LaunchFrames && !jumped);
                        Assert.Equal(0,s.VSpeed);
                        Assert.True((room.CollisionMap.GetCollisionTypes(s.X,s.Y+1,false)&CollisionType.Solid)!=0);
                        n++;
                    }
                    s=Player.Update(s,k,room.CollisionMap,mode)??throw new InvalidOperationException("Died in replay");
                    Assert.True(Player.IsAlive(s));
                    i++;
                }
                Assert.Equal(taps,n);
                Assert.True(room.CollisionMap.OnWarp(s));
            }
        }
        finally {Player.AllowNudge=previous;}
    }
}
