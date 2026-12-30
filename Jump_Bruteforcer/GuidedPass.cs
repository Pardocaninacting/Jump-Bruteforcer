namespace Jump_Bruteforcer;

internal sealed partial class Rescue
{
    internal int SurveyOffset {get;init;}
    private State viaOrigin;
    private Waypoint? gate;
    private void TraceVia(string message)=>trace?.Invoke(message);
    internal bool Touched {get; private set;}
    internal int FirstTouch {get; private set;}
    private uint tailEstimate;
    internal int ExtraArrivals {get;private set;}

    // At the boundary, a single coarse key can describe different physical
    // continuations. Bound the exception locally and keep exact real samples.
    internal sealed class Entries
    {
        private readonly Dictionary<ulong,List<(double y,double v)>> values=[];
        internal bool Admit(ulong key,State state,bool fresh)
        {
            if(!values.TryGetValue(key,out var list)){
                if(!fresh||values.Count>=2048)return fresh;
                values.Add(key,list=[]);
            }
            var pair=(state.Y,state.VSpeed);
            if(list.Count>=3||list.Contains(pair))return false;
            list.Add(pair);
            return true;
        }
    }

    // Only this queue tags its parent index. The link store always receives
    // a nonnegative index. Both stages retain their own visited states.
    private Path? GuidedPass(State start,PhysicsMode mode,StateGrid grid,int weight,int allowance,
        int stale,bool passed,Landings? guide=null)
    {
        int limit=Math.Min(allowance,Remaining);
        if(limit<=0||H(start)==uint.MaxValue)return null;
        monitor.Begin(guide==null?"Progress.Retry":"Progress.Landings",Used,grid.Label);
        var mark=gate!;
        var todo=new BucketQueue();
        var before=new VisitedStateSet(grid.Wide);
        var after=new VisitedStateSet(grid.Wide);
        var links=new PathLinkStore();
        var entries=new Entries();
        links.ReserveRootSentinel();
        var moves=new NeighborCandidate[PlayerNode.MaxNeighborCount];
        uint Score(State s,bool met)
        {
            if(guide!=null)return guide.ToGoal&&!met ? guide.Score(s)+240 : guide.Score(s);
            if(met)return H(s);
            return Math.Max(H(s),(uint)mark.Distance(s)+tailEstimate);
        }
        void Touch(int at){
            if(Touched)return;
            Touched=true;
            FirstTouch=Used+at;
        }
        passed |= mark.Matches(start,map);
        if(passed)Touch(1);
        uint closest=Score(start,passed);
        (passed?after:before).AddSpatial(PlayerNode.StateKey(start,true,grid));
        todo.Push(new(start,passed?~0:0),0,closest,weight);
        bool survey=NextSurface!=null && guide?.Detour(mark)==true && !passed;
        int firstWall=-1;
        int used=1,last=0,iterations=0;
        Path? result=null;
        while(used-last<stale&&todo.TryPop(out var node,out uint depth))
        {
            if((iterations++&4095)==0)monitor.Check(Used+used);
            var s=node.State;
            bool met=node.NodeIndex<0;
            int link=met?~node.NodeIndex:node.NodeIndex;
            bool done=map.ReachesGoal(s,goal);
            if(done && !met)continue;
            if(guide!=null&&guide.Capture(s,link,links,met)&&!done)break;
            uint d=Score(s,met);
            if(d<closest){closest=d;last=used;}
            if(done||guide?.Hit(s)==true){
                result=new(SearchOutput.GetInputs(link,links),s,d,true);break;
            }
            if(used>=limit)break;
            int n=PlayerNode.GetNeighborCandidates<StaticMap>(s,map,moves,false,true,mode,grid:grid,suppressNudges:true);
            for(int j=0;j<n&&used<limit;j++){
                ref readonly var c=ref moves[j];
                var b=c.State;
                // Of the three XAs, only one can be an intermediate
                // phase. The optional trial retains its first observed wall.
                if(survey && !met && s.X%3!=b.X%3 && b.X%3!=mark.XA && b.X%3!=start.X%3){
                    if(firstWall<0)firstWall=b.X;
                    if(firstWall!=b.X)continue;
                }
                bool hit=met||mark.Matches(b,map);
                if(!hit&&map.ReachesGoal(b,goal))continue;
                bool fresh=(hit?after:before).AddSpatial(c.Key);
                if(hit&&!met){
                    if(!entries.Admit(c.Key,b,fresh))continue;
                    if(!fresh)ExtraArrivals++;
                }else if(!fresh)continue;
                used++;
                if(hit)Touch(used);
                int child=links.Add(link,c.Input);
                if(hit && !met && FirstTouch==Used+used && mark.XA>=0 && monitor.WallPrefix==null){
                    var keys=guide==null?new List<Input>():new List<Input>(guide.Prefix);
                    keys.AddRange(SearchOutput.GetInputs(child,links));
                    monitor.WallPrefix=PhaseTrail.Read(map,viaOrigin,keys,mode,goal,mark,SurveyOffset+FirstTouch,
                        prefix:true,token:monitor.Cancellation);
                }
                if(survey && !met && used+5600<limit && CanTestReturn(b,mark,NextSurface!) &&
                    ConnectReturn(b,mark,NextSurface!,mode,guide!,links,child,ref used)){
                    Touch(used);
                    Used+=used;
                    return null;
                }
                if(Visits!=null){
                    int pixel=b.RoundedY*Map.WIDTH+b.X;
                    if(Visits[pixel]<ushort.MaxValue)Visits[pixel]++;
                }
                if(hit&&map.ReachesGoal(b,goal)){
                    result=new(SearchOutput.GetInputs(child,links),b,0,true);break;
                }
                todo.Push(new(b,hit?~child:child),depth+1,Score(b,hit),weight);
            }
            if(result!=null)break;
        }
        Used+=used;
        trace?.Invoke($"queue {grid.Y}/{grid.VY} w{weight} {used} pre={before.Count} post={after.Count} {(result!=null?"hit":"miss")}");
        return result;
    }

    private Answer? GuidedFlight(State origin,PhysicsMode mode,int dir)
    {
        if(dir==0||origin.VSpeed!=0||!Floor(origin)||Setup(origin,mode,0,dir) is not {} prep)return null;
        int edge=dir*prep.S.X;
        if(Math.Max(dir*goal.X,dir*(dir>0?gate!.Right:gate!.Left))-edge<96)return null;
        var flight=Pass("edge",prep.S,mode,StateGrid.Fine,5,600_000,600_000,true,dir,edge,edge+150,true);
        if(flight==null)return null;
        var keys=prep.Keys;
        keys.AddRange(flight.Keys);
        var states=Replay(origin,keys,mode);
        if(states==null)return null;
        bool met=false;
        for(int i=0;i<states.Count;i++){
            State s=states[i];
            met|=gate!.Matches(s,map);
            if(met&&!Touched){Touched=true; FirstTouch=Used;}
            if(map.ReachesGoal(s,goal))return met?new(keys.Take(i).ToList(),mode,0,"Via"):null;
            if(s.X*dir<=edge+90||!Floor(s))continue;
            trace?.Invoke($"flight F{i} {s.X},{s.Y:R} met={met}");
            return new Landings(this,map,goal,distance).Route(s,keys.Take(i).ToList(),mode,met);
        }
        return null;
    }

    internal Answer? Via(State origin,PhysicsMode mode,Waypoint required)
    {
        gate=required;
        viaOrigin=origin;
        uint min=uint.MaxValue;
        for(int x=gate.Left;x<=gate.Right;x++)
        for(int y=gate.Top;y<=gate.Bottom;y++)
            if(gate.Inside(x,y))min=Math.Min(min,distance[x,y]);
        tailEstimate=min==uint.MaxValue?0:min;
        Answer? Direct(StateGrid grid,int w,int cap){
            var p=GuidedPass(origin,mode,grid,w,cap,cap,false);
            return p==null?null:new(p.Keys,mode,0,"Via");
        }
        var a=Direct(Travel,3,250_000);
        if(a!=null||Remaining<=0)return a;
        int dir=Math.Sign(goal.X-origin.X);
        if(dir==0)dir=Math.Sign(gate.Left+gate.Right-2*origin.X);
        var crossing=GuidedFlight(origin,mode,dir);
        if(crossing!=null||Remaining<=0)return crossing;
        return Direct(StateGrid.Normal,2,3_000_000)??Direct(Travel,2,8_000_000)
            ??Direct(new StateGrid(4,3),3,10_000_000)??Direct(StateGrid.Fine,3,Math.Min(12_000_000,Remaining));
    }
}
