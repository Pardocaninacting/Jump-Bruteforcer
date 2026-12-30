using System.Diagnostics;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

public partial class Search
{
    internal Waypoint? ViaMark { get; private set; }
    internal State ViaState { get; private set; }
    internal int ViaFrame { get; private set; }=-1;
    internal int ViaExtra {get;private set;}
    internal int ViaRejects { get; private set; }
    internal bool ViaTouched { get; private set; }
    internal string? ViaProblem { get; private set; }
    internal string ViaFailure(TextCatalog t)=>t["Via."+(ViaProblem??(ViaTouched?"After":"Before"))];

    // The event can move in time. Re-evaluate it from the real root instead
    // of splicing together two runs that only agree on rounded (X,Y).
    internal bool ViaReplay(IReadOnlyList<Input> keys,PhysicsMode mode,out int at,out State touched,Waypoint? mark=null)
    {
        at=-1; touched=default;
        mark??=ViaMark;
        if(mark==null)return false;
        State s=Root().State with{Y=mode.Store(StartY),VSpeed=mode.Store(StartingVSpeed)};
        for(int i=0;;i++){
            if((i&255)==0)Monitor?.Cancellation.ThrowIfCancellationRequested();
            if(at<0&&mark.Matches(s,CollisionMap)){at=i;touched=s;}
            if(CollisionMap.ReachesGoal(s,goal))return i==keys.Count&&at>=0;
            if(i==keys.Count||Player.Update(s,keys[i],CollisionMap,mode) is not State n||!Player.IsAlive(n))return false;
            s=n;
        }
    }

    internal bool CheckedExisting {get;private set;}

    // Changing a requirement is a cheap replay when a visible route already
    // satisfies it. Retain both verification modes and the original statistics.
    internal bool CheckExisting(Waypoint mark)
    {
        if(Candidates.Count!=1||AutoPassCount==0||mark.Invalid(CollisionMap)!=null)return false;
        var keys=Candidates[0].Inputs;
        if(keys.Any(k=>(k&(Input.NudgeLeft|Input.NudgeRight))!=0))return false;
        if(!ViaReplay(keys,Physics,out var at,out var found,mark))return false;
        if(AlsoReplays&&!ViaReplay(keys,UseFloat32?PhysicsMode.Double:PhysicsMode.Float32,out _,out _,mark))return false;
        ViaMark=mark;
        ViaFrame=at;
        ViaState=found;
        ViaTouched=true;
        CheckedExisting=true;
        return true;
    }

    private bool KeepVia(List<Input> keys)
    {
        bool ok=ViaReplay(keys,Physics,out int at,out State arrival);
        var alt=UseFloat32?PhysicsMode.Double:PhysicsMode.Float32;
        bool dual=ok && ViaReplay(keys,alt,out _,out _);
        if(!ok || AlsoReplays&&!dual){ViaRejects++;return false;}
        ViaState=arrival; ViaFrame=at; AlsoReplays=dual;
        return true;
    }

    private static Search RunGuided((int X,double Y) start,(int X,int Y) goal,CollisionMap map,
        double speed,int tick,AutoPolicy p,Waypoint mark,SearchMonitor monitor,int offset=0,int steps=0,Waypoint? next=null)
    {
        var watch=Stopwatch.StartNew();
        bool saved=Player.AllowNudge;
        int used=0;
        List<PassRecord> log=[];
        var run=new Search(start,goal,map){
            StartingVSpeed=speed,AppleStart=tick,Monitor=monitor,AutoStage="Via",ViaMark=mark,
            refineAuto=p.Refine,shortenAuto=p.Refine&&p.Shorten,adaptiveAuto=p.Adaptive,
            allowLoops=p.FloorLoops,screenTurns=p.ScreenTurns,
            replanLimit=p.Replan&&p.Refine&&p.Shorten?p.ReplanLimit:0
        };
        try{
            monitor.Cancellation.ThrowIfCancellationRequested();
            Player.AllowNudge=false;
            run.ViaProblem=mark.Invalid(map);
            run.FloodFill();
            var modes=p.FloatOnly ? new[]{PhysicsMode.Float32} : p.FloatFallback ?
                new[]{PhysicsMode.Double,PhysicsMode.Float32} : new[]{PhysicsMode.Double};
            foreach(var mode in modes){
                if(used>=p.Total||run.ViaProblem!=null)break;
                run.UseFloat32=mode==PhysicsMode.Float32;
                var root=run.Root();
                monitor.SetStage(steps+log.Count+1,"Via",offset+used);
                int limit=p.Total-used;
                if(log.Count==0&&modes.Length>1)limit-=limit/4;
                var solver=new Rescue(map,goal,run.GoalDistance,monitor,limit){SurveyOffset=offset+used,NextSurface=next};
                run.priorVisits=offset+used;
                var answer=solver.Via(root.State,mode,mark);
                monitor.Cancellation.ThrowIfCancellationRequested();
                int n=solver.Used;
                used+=n;
                run.ViaTouched|=solver.Touched;
                run.ViaExtra+=solver.ExtraArrivals;
                if(solver.Visits is {} heat)
                    for(int i=0;i<heat.Length;i++)
                        if(heat[i]!=0)run.pixelInfo[i]=(run.pixelInfo[i]&0xffffu)|
                            (Math.Min(65535u,(run.pixelInfo[i]>>16)+heat[i])*CounterStep);
                if(answer!=null && run.ViaReplay(answer.Keys,mode,out _,out _)){
                    run.SetSolution(root,answer.Keys);
                    run.SetSolution(root,run.SimplifyInputs(answer.Keys));
                    if(run.ViaRejects>0)run.SetSolution(root,run.SimplifyInputs(answer.Keys,run.ViaFrame));
                    if(run.refineAuto)run.RefineAutoInputs(n);
                    run.ResolveTouchdowns(root);
                    if(!run.ViaReplay(run.lastInputs,mode,out _,out _))throw new InvalidOperationException("Waypoint replay");
                    run.CollectCandidates(new SearchResult(run.Strat,run.Macro,true,n));
                    if(run.Candidates.Count>0)SearchOutput.WriteStates(root,run.Candidates[0].Inputs,map);
                }
                bool ok=run.Candidates.Count>0;
                log.Add(new(mode.ToString(),n,ok?"Pass.Solved":n>=limit?"Pass.Limit":"Pass.Incomplete"));
                if(ok)break;
            }
            VisualizeSearch.CountStates(new BucketQueue(),run.ExtractCounts());
            VisualizeSearch.HeuristicMap(run.GoalDistance);
            run.AutoPassCount=log.Count;
            run.AutoIncomplete=run.ViaProblem==null&&run.Candidates.Count==0;
            run.NodesVisited=(run.AutoVisited=used).ToString();
            run.passes=log;
            run.AutoLog=run.FormatPasses(TextCatalog.English);
            run.Strat=run.FormatAutoResult(TextCatalog.English,run.Strat);
            run.SearchElapsed=watch.Elapsed;
            run.TimeTaken=watch.Elapsed.ToString(@"dd\:hh\:mm\:ss\.ff");
            return run;
        }
        finally {Player.AllowNudge=saved;}
    }
}
