using Jump_Bruteforcer;
using System.Windows;

namespace TestBrute;

public class TestFloorLoops
{
    private static (CollisionMap map,List<Input> keys) Load()
    {
        if(Application.Current==null)new Application();
        var room=Parser.Parse(File.ReadAllText(@"..\..\..\jmaps\32px_precision.jmap"));
        return (room.CollisionMap,File.ReadAllBytes(@"..\..\..\original042.bin").Select(k=>(Input)k).ToList());
    }
    private static readonly FloorAssist.Source Start=new(49,567,(702,279));
    private static RouteShortener Editor(List<Input> keys,CollisionMap map,int prefix=0,CancellationToken token=default)
        =>new(keys,Start.Root(PhysicsMode.Double),Start.Root(PhysicsMode.Float32),map,Start.Goal,PhysicsMode.Double,prefix,token);

    [Fact]
    public void WalkNeedsAReleaseEditAndPreservesTheNecessaryXaTrip()
    {
        var (map,keys)=Load();
        Assert.Equal(keys,Editor(keys,map).TrimWalks(48000,false));
        var cut=Editor(keys,map);
        var result=cut.TrimWalks(48000);
        Assert.Equal(1042,result.Count);
        var patch=Assert.Single(cut.WalkEdits);
        Assert.Equal(867,patch.Repair);
        Assert.Equal(80,patch.Walk.Gain);
        Assert.True(result.Take(755).SequenceEqual(keys.Take(755)));
        foreach(var m in new[]{PhysicsMode.Double,PhysicsMode.Float32})
        {
            var trace=FloorAssist.Full(Start,map,result,m);
            Assert.Equal(58,trace[778].X);
            Assert.Equal(230,trace[999].RoundedY);
            Assert.Equal(703,trace[^1].X);
        }
    }
    [Fact]
    public void NoPartiallyAppliedCutOnCapLockOrRejectedCondition()
    {
        var (map,keys)=Load();
        Assert.Equal(keys,Editor(keys,map).TrimWalks(12));
        Assert.Equal(keys,Editor(keys,map,800).TrimWalks(48000));
        Assert.Equal(keys,Editor(keys,map).TrimWalks(48000,condition:(states,_,n)=>states[802].X==221));
        Assert.Throws<OperationCanceledException>(()=>Editor(keys,map,0,new CancellationToken(true)));
    }
    [Fact]
    public void NoCactusLocalAndFrozenSuffixHaveDistinctContracts()
    {
        var (map,keys)=Load();
        var o=new FloorAssist.Option(755,1,Plain:true,Repair:false);
        var clean=FloorAssist.Assist(Start,map,keys,o,out _)!;
        Assert.NotNull(clean);
        Assert.Equal(0,clean.Extra);
        Assert.Equal(0,clean.Repaired);
        Assert.Equal(1051,clean.Keys.Count);
        Assert.True(clean.Keys.Take(755).SequenceEqual(keys.Take(755)));
        Assert.True(clean.Keys.Skip(clean.Join).SequenceEqual(keys.Skip(clean.End)));
        Assert.Null(FloorAssist.Assist(Start,map,keys,o with{XA=0},out _));
        Assert.Null(FloorAssist.Assist(Start,map,keys,o with{Limit=1},out _));
        Assert.Throws<OperationCanceledException>(()=>FloorAssist.Assist(Start,map,keys,o,out _,new CancellationToken(true)));
        Assert.Throws<ArgumentException>(()=>FloorAssist.Assist(Start,map,keys,o with{After=754},out _));
        foreach(var m in new[]{PhysicsMode.Double,PhysicsMode.Float32})
        {
            var tr=FloorAssist.Full(Start,map,clean.Keys,m);
            Assert.Equal(76,tr[clean.Join].X);
            Assert.Equal(0,tr[clean.Join].VSpeed);
            Assert.True(tr.Skip(755).Take(clean.Join-754).All(s=>Math.Abs(s.RoundedY-183)<=o.Band));
        }
    }
}
