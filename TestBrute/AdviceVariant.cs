using System.IO;
using System.Reflection;
using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;

internal static class Variant
{
    internal static (CollisionMap Map,int X,int GX) Transform(CollisionMap source,bool flip,int add){
        int Shift(int x)=>(flip?Map.WIDTH-1-x:x)+add;
        var pixels=new Dictionary<(int,int),CollisionType>();
        for(int x=0;x<Map.WIDTH;x++){
            int original=flip?Map.WIDTH-1-(x-add):x-add;
            for(int y=0;y<Map.HEIGHT;y++){
                var kind=(uint)original<Map.WIDTH?source.Collision[original,y]:CollisionType.Solid;
                if(kind!=CollisionType.None)pixels[(x,y)]=kind;
            }
        }
        return (new CollisionMap(pixels,[]),Shift(49),Shift(702));
    }
    internal static (Advice Advice,int Visited) Run(CollisionMap map,int x,int gx){
        var s=new Search((x,567),(gx,279),map);
        SearchSetup.Apply(s,SearchPreset.Standard);
        s.Tuning=s.Tuning with { Primary=new StateGrid(4,3), SingleLimit=4_000_000,Weight=2 };
        var r=s.RunAStar(0);
        if(s.BudgetReached||r.Success)throw new Exception("Unexpected coarse result");
        var heat=(uint[])typeof(Search).GetField("pixelInfo",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(s)!;
        var info=new Advisor(map,s.GoalDistance,heat,PhysicsMode.Double,new SearchMonitor(default),160_000).Evaluate();
        return (info,r.Visited);
    }
    // Artificial corridor in player-origin coordinates. A narrow opening
    // between two ledges is moved by one pixel at a time; no game data.
    internal static Advice Corridor(int slot,int width,int cap=160000,bool hot=true,bool sampled=false,bool wet=false,CancellationToken token=default){
        var pixels=new Dictionary<(int,int),CollisionType>();
        var h=new uint[Map.WIDTH,Map.HEIGHT];
        var heat=new uint[Map.WIDTH*Map.HEIGHT];
        for(int x=0;x<Map.WIDTH;x++){
            if(x>=110&&x<=170)pixels[(x,331)]=CollisionType.Solid;
            if(x>=214&&x<=253)pixels[(x,203)]=CollisionType.Solid;
            if(x<slot||x>=slot+width)for(int y=243;y<=268;y++)pixels[(x,y)]=CollisionType.Killer;
            for(int y=0;y<Map.HEIGHT;y++)h[x,y]=(uint)(10+Math.Abs(x-238)/3+Math.Abs(202-y)/8);
        }
        if(hot)heat[312*Map.WIDTH+110]=1u<<16;
        if(sampled)for(int x=119;x<=121;x++)heat[330*Map.WIDTH+x]=1u<<16;
        if(wet)pixels[(170,330)]=CollisionType.Water1;
        var map=new CollisionMap(pixels,[]);
        return new Advisor(map,h,heat,PhysicsMode.Double,new SearchMonitor(token),cap).Evaluate();
    }
}
