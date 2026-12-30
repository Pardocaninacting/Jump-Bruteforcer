using System.Diagnostics;

namespace Jump_Bruteforcer;

internal enum Guidance { Off, Suggest, Try, FirstWall }
internal sealed record Proposal(Waypoint Floor, Waypoint Next, int X,int Y,int Seen,
    int Hits,int Samples,int FirstFrames,double Fraction);
internal sealed record Advice(Proposal? Pick,int States,double Ms,string Reason,string Detail,
    bool Attempted=false,bool Confirmed=false,int AttemptStates=0);

// Hypotheses from an exhausted coarse queue. Samples are local physics tests,
// never prefixes, and never used to prove that another XA is impossible.
internal sealed class Advisor(CollisionMap map,uint[,] h,uint[] heat,PhysicsMode mode,
    SearchMonitor monitor,int budget)
{
    const int W=Map.WIDTH,H=Map.HEIGHT,Step=PhysicsParams.WALKING_SPEED;
    const CollisionType Blocked=CollisionType.Solid|CollisionType.Killer;
    const CollisionType Special=CollisionType.GravityArrowUp|CollisionType.GravityArrowDown|
        CollisionType.Water1|CollisionType.Water2|CollisionType.Water3;
    private record struct Ledge(int Left,int Right,int Row,int Best,int Seen){
        internal int Gap(int x)=>Math.Max(0,Math.Max(Left-x,x-Right));
        internal Waypoint Mark(int xa=-1)=>new(Left,Row,Right,Row,xa,true);
    }
    private int used;
    private int Near(int x,int y)=>heat[y*W+x]>>16!=0?1<<(x%Step):0;
    private bool Foot(int x,int y)=>h[x,y]!=uint.MaxValue&&(map.Collision[x,y]&Blocked)==0&&
        (map.Collision[x,y+1]&CollisionType.Solid)!=0;
    private readonly HashSet<ulong> seen=[];
    private readonly Queue<(State State,int Depth,int Link)> queue=[];
    private readonly NeighborCandidate[] moves=new NeighborCandidate[PlayerNode.MaxNeighborCount];
    private static readonly StateGrid grid=new(3,4);
    private static double Lift(double v){
        int ticks=Math.Max(0,(int)Math.Floor(-v/PhysicsParams.GRAVITY));
        return -ticks*v-PhysicsParams.GRAVITY*ticks*(ticks+1)/2;
    }
    private static readonly double Air=Lift(PhysicsParams.DJUMP_VSPEED);
    private static readonly double Full=Air+Lift(PhysicsParams.SJUMP_VSPEED);
    // Take off from the edge toward the next surface. Keeping the phase
    // distinguishes the launch we want to test from a detour to fetch it.
    private PathLinkStore? touchLinks;
    internal int Spent=>used;
    internal List<Input>? Depart(State s,Waypoint a,Waypoint b,int limit){
        SetJump(s);
        var result=Jump(new(a.Left,a.Right,a.Top,0,0),new(b.Left,b.Right,b.Top,0,0),a.XA,0,limit);
        return result>0?outgoing:null;
    }
    private State? real;
    private List<Input>? outgoing;
    private void SetJump(State s){real=s;touchLinks=new();touchLinks.ReserveRootSentinel();}
    private int Jump(Ledge a,Ledge b,int phase,double fraction,int limit)
    {
        bool right=b.Left+b.Right>a.Left+a.Right;
        int x=right?a.Right-(a.Right-phase+Step)%Step:a.Left+(phase-a.Left%Step+Step)%Step;
        var root=real??new PlayerNode(x,a.Row+fraction,0,physics:mode).State;
        var dest=b.Mark();
        seen.Clear();queue.Clear();
        seen.Add(PlayerNode.StateKey(root,true,grid));
        queue.Enqueue((root,0,0));used++;
        while(queue.TryDequeue(out var node)){
            if((used&511)==0)monitor.Check(used);
            var s=node.State;
            if(dest.Matches(s,map))return node.Depth;
            if(node.Depth>=78)continue;
            int n=PlayerNode.GetNeighborCandidates<StaticMap>(s,map,moves,false,true,mode,grid:grid,suppressNudges:true);
            for(int j=0;j<n;j++){
                ref readonly var move=ref moves[j];
                var t=move.State;
                if(t.X%Step!=phase || map.OnWarp(t) || node.Depth==0 && (move.Input&Input.Jump)==0)continue;
                if(t.RoundedY>=a.Row && a.Gap(t.X)==0)continue;
                if(t.Y-Lift(t.VSpeed)-((t.Flags&Bools.CanDJump)!=0?Air:0)>b.Row+1)continue;
                if(t.RoundedY+1<H && Foot(t.X,t.RoundedY)&& !dest.Inside(t.X,t.RoundedY))continue;
                if(!seen.Add(move.Key))continue;
                used++;
                int link=touchLinks==null?0:touchLinks.Add(node.Link,move.Input);
                if(dest.Matches(t,map)){
                    if(touchLinks!=null)outgoing=SearchOutput.GetInputs(link,touchLinks);
                    return node.Depth+1;
                }
                if(used>=limit)return -1;
                queue.Enqueue((t,node.Depth+1,link));
            }
        }
        return 0;
    }

    internal Advice Evaluate()
    {
        long begin=Stopwatch.GetTimestamp();
        string trace="";
        Advice Finish(string reason,Proposal? p=null){
            monitor.Check(used);
            return new(p,used,Stopwatch.GetElapsedTime(begin).TotalMilliseconds,reason,trace);
        }
        if(map.HasApples||map.HasVines||map.JtoolPhysics||map.Platforms.Count>0||!Search.CollectHeatMap)return Finish("unsupported");
        int best=int.MaxValue,x0=-1,y0=-1;
        List<Ledge> floors=[];
        for(int y=0;y<H;y++){
            if((y&31)==0)monitor.Check(used);
            int left=-1,phases=0,d=int.MaxValue;
            for(int x=0;x<W;x++){
                if((map.Collision[x,y]&Special)!=0)return Finish("special");
                int mask=Near(x,y);
                if(mask!=0&&h[x,y]<best){best=(int)h[x,y];x0=x;y0=y;}
                if(y==H-1||!Foot(x,y))continue;
                if(left<0)left=x;
                phases|=mask;
                d=Math.Min(d,(int)h[x,y]);
                if(x<W-1&&Foot(x+1,y))continue;
                if(x-left>=Step-1)floors.Add(new(left,x,y,d,phases));
                left=-1;phases=0;d=int.MaxValue;
            }
        }
        trace=$"{x0}:{y0} h{best}";
        if(x0<0||best<6)return Finish("near");
        if(floors.Count>256)return Finish("dense");
        // A not-yet-visited ledge just across the frontier is also a candidate.
        // Use the goal field only to order tests. It never establishes reachability.
        var pairs=from a in floors
            where a.Seen!=7 && a.Best>3 && a.Gap(x0)<=36 && Math.Abs(a.Row-y0)<=64
                && a.Best<=best+12
            from b in floors
            let gap=Math.Max(0,Math.Max(b.Left-a.Right,a.Left-b.Right))
            let rise=a.Row-b.Row
            where b!=a && b.Best+3<a.Best && b.Seen==0 && rise<=Full+1 && rise>=-64
                && gap<=165
            orderby a.Gap(x0)+Math.Abs(a.Row-y0)*.45+gap*.4+Math.Abs(rise)*.2
            select (a,b);
        bool any=false;
        foreach(var (a,b) in pairs.Take(2)){
            any=true;
            int[] hits=new int[3],first=new int[3];
            double[] sample=new double[3];
            int tries=0,caps=0,cappedPhases=0;
            foreach(double ya in new[]{.4,-.4,.2,-.2,.1,-.1,.3,-.3,0}){
                int amount=Math.Min(5500,(budget-used)/3);
                if(amount<256)return Finish("cap");
                tries++;
                for(int phase=0;phase<3;phase++){
                    int f=Jump(a,b,phase,ya,used+amount);
                    if(f<0){caps++;cappedPhases|=1<<phase;}
                    if(f<=0)continue;
                    if(hits[phase]++==0){sample[phase]=ya;first[phase]=f;}
                }
                // Running out of time on the sole winning phase doesn't
                // weaken its successful landings. Any uncertain *other*
                // phase prevents a recommendation.
                if(hits.Count(n=>n!=0)>1 || (cappedPhases&(cappedPhases-1))!=0)break;
            }
            trace+=$" / {a.Left}-{a.Right}@{a.Row} seen{a.Seen} -> {b.Left}-{b.Right}@{b.Row} {string.Join(':',hits)} n{tries} capped{caps}";
            int xa=Array.FindIndex(hits,n=>n>0);
            if(xa<0||hits[xa]<2||hits.Count(n=>n!=0)>1||tries<9||(cappedPhases&~(1<<xa))!=0||(a.Seen&(1<<xa))!=0)continue;
            return Finish("candidate",new(a.Mark(xa),b.Mark(),x0,y0,a.Seen,hits[xa],tries,first[xa],sample[xa]));
        }
        return Finish(any?"mixed":"no-floor");
    }
}
