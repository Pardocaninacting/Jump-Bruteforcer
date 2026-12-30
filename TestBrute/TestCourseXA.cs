using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;
public class TestCourseXA
{
    [Theory]
    [InlineData(567.0,true)]
    [InlineData(567.4,false)]
    public void SolvesAcrossRealLandings(double startY,bool allowSetup)
    {
        if(Application.Current==null) new Application();
        var room=Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\32px_precision.jmap"));
        Assert.False(room.hasWarp);
        Assert.Equal((49,567),room.PlayerStart);
        var goal=(702,279);
        var old=Player.AllowNudge;
        try
        {
            var w=Search.RunAuto((room.PlayerStart.Item1,startY),goal,room.CollisionMap,0,0,new AutoPolicy(SetupNudge:allowSetup),new SearchMonitor(default));
            Assert.Equal("Landings",w.AutoStage);
            Assert.InRange(w.AutoVisited,1,97_000_000);
            Assert.True(w.AlsoReplays);
            var path=Assert.Single(w.Candidates).Inputs;
            Assert.True(w.LandingWaits>0);
            Assert.Equal(w.Macro,SearchOutput.GetMacro(path.ToList()));
            Player.AllowNudge=false;
            foreach(var mode in new[]{PhysicsMode.Double, PhysicsMode.Float32})
            {
                var s=new PlayerNode(49,startY,0,physics:mode).State;
                bool right=false,returned=false;
                foreach(var k in path)
                {
                    Assert.False(room.CollisionMap.ReachesGoal(s,goal));
                    Assert.Equal(Input.Neutral,k&(Input.NudgeLeft|Input.NudgeRight));
                    s=Player.Update(s,k,room.CollisionMap,mode)??throw new Exception("unexpected collision");
                    Assert.True(Player.IsAlive(s));
                    right |= s.X>600;
                    returned |= right && s.X%3==2 && s.X<=314 && s.RoundedY==567;
                }
                Assert.True(returned);
                Assert.True(room.CollisionMap.ReachesGoal(s,goal));
            }
        }
        finally{Player.AllowNudge=old;}
    }
}
