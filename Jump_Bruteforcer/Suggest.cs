namespace Jump_Bruteforcer;

public partial class Search
{
    internal Advice? Advice {get;private set;}
    internal int SuggestedFrame {get;private set;}=-1;

    private void Attach(Advice? info)
    {
        Advice=info;
        if(info?.Pick is not {} pick || Candidates.Count!=1)return;
        if(ViaMark==pick.Floor && ViaFrame>=0){SuggestedFrame=ViaFrame;return;}
        var keys=Candidates[0].Inputs;
        if(keys.Any(k=>(k&(Input.NudgeLeft|Input.NudgeRight))!=0))return;
        if(!ViaReplay(keys,Physics,out int frame,out _,pick.Floor))return;
        if(AlsoReplays&&!ViaReplay(keys,UseFloat32?PhysicsMode.Double:PhysicsMode.Float32,out _,out _,pick.Floor))return;
        SuggestedFrame=frame;
        Advice=info with{Confirmed=true};
    }

    // Spend only the unused budget of the completed passes. Keep the two
    // dedicated precision passes available if an optional attempt misses.
    private static Search? Recommend(Search last,(int X,double Y) start,(int X,int Y) goal,CollisionMap map,
        double speed,int tick,AutoPolicy p, SearchMonitor monitor,ref int used,List<PassRecord> log,out Advice? advice)
    {
        advice=null;
        int available=p.Total-used-p.Weighted-p.Fine;
        if(p.Guide==Guidance.Off || last.BudgetReached || available<4096 || speed!=0)return null;
        monitor.SetStage(log.Count+1,"XA probe",used);
        bool saved=Player.AllowNudge;
        try{
            Player.AllowNudge=false;
            var info=new Advisor(map,last.GoalDistance,last.pixelInfo,last.Physics,monitor,Math.Min(160_000,available)).Evaluate();
            advice=info;
            used+=info.States;
            if(info.States>0)log.Add(new("XA probe",info.States,"Suggest.Sampled"));
            if(info.Pick is not {} pick)return null;
            monitor.Suggestion=info;
            int cap=Math.Min(20_000_000,available-info.States);
            if(p.Guide is not (Guidance.Try or Guidance.FirstWall) || cap<4096)return null;
            var config=p with{First=cap,Compact=0,Swap=0,Weighted=0,Fine=0,FloatFallback=false,
                SetupNudge=false,Guide=Guidance.Off,Via=pick.Floor};
            var guided=RunGuided(start,goal,map,speed,tick,config,pick.Floor,monitor,used,log.Count,p.Guide==Guidance.FirstWall?pick.Next:null);
            int n=guided.AutoVisited;
            used+=n;
            bool ok=guided.Candidates.Count==1;
            advice=info with{Attempted=true,Confirmed=ok,AttemptStates=n};
            monitor.Suggestion=advice;
            log.Add(new("XA try",n,ok?"Pass.Solved":n==cap?"Pass.Limit":"Pass.Incomplete"));
            if(!ok)return null;
            guided.Attach(advice);
            guided.AutoVisited=used;
            guided.NodesVisited=used.ToString();
            guided.AutoPassCount=log.Count;
            guided.passes=log;
            guided.AutoLog=guided.FormatPasses(UI.TextCatalog.English);
            guided.Strat=guided.DisplayStrategy(UI.TextCatalog.English);
            return guided;
        }
        finally{Player.AllowNudge=saved;}
    }
}
