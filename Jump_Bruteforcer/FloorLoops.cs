using System.Diagnostics;

namespace Jump_Bruteforcer;

internal sealed partial class RouteShortener
{
    // Indices count inputs already consumed. No position, velocity or jump
    // flag is copied from the return. Only a walk and real key events are tried.
    internal readonly record struct WalkCut(int From, int To, int Walk, Input Arrow)
    {
        internal int Gain => To - From - Walk;
    }
    internal readonly record struct Change(WalkCut Walk, int Repair, Input Key);
    internal List<Change> WalkEdits { get; } = [];
    internal int WalkCandidates { get; private set; }
    internal int RepairTrials { get; private set; }
    internal int WalkTries { get; private set; }
    private bool scanningFloors;
    private Func<State[],int,int,bool>? require;
    private const int MinWalkSaving = 12;

    // The two ends must have the same *continuous* safe floor, not just
    // the same rounded Y. Inspect the contacted rows lazily.
    private bool Standable(int x, int row) =>
        (map.Collision[x,row] & (CollisionType.Solid | CollisionType.Killer)) == 0 &&
        (map.Collision[x,row+1] & CollisionType.Solid) != 0;

    private List<WalkCut> FindWalks(int locked)
    {
        var rows = new Dictionary<int,int[]>();
        var seen = new Dictionary<(int,int,int), (int First,int Last)>();
        var cuts = new List<WalkCut>();
        int last = -2;
        (int,int,int) previous = default;
        for (int i=locked; i<count; i++)
        {
            if ((i & 255)==0) token.ThrowIfCancellationRequested();
            State s = path[i];
            int y=s.RoundedY;
            if ((uint)y>=Map.HEIGHT-1 || (uint)s.X>=Map.WIDTH ||
                s.VSpeed<0 || (s.Flags & (Bools.InvertedGravity|Bools.OnPlatform))!=0 ||
                !Standable(s.X,y) ||
                (map.GetCollisionTypes(s.X, s.Y+1, false) & CollisionType.Solid)==0) continue;
            if (!rows.TryGetValue(y,out var strip)) rows[y]=strip=new int[Map.WIDTH];
            if (strip[s.X]==0)
            {
                int l=s.X, r=s.X;
                while(l>0 && Standable(l-1,y)) l--;
                while(r+1<Map.WIDTH && Standable(r+1,y)) r++;
                Array.Fill(strip,l+1,l,r-l+1);
            }
            var key=(y, strip[s.X], s.X%PhysicsParams.WALKING_SPEED);
            bool continuing = last==i-1 && key==previous;
            previous=key;
            last=i;
            if (seen.TryGetValue(key,out var old))
            {
                if (continuing) { seen[key]=(old.First,i); continue; }
                Propose(old.Last);
                if (old.Last!=old.First) Propose(old.First);
            }
            seen[key]=(i,i);

            void Propose(int begin)
            {
                int dx=s.X-path[begin].X;
                var w = new WalkCut(begin,i,Math.Abs(dx)/PhysicsParams.WALKING_SPEED,dx>0?Input.Right:Input.Left);
                if(w.Gain>=MinWalkSaving) cuts.Add(w);
                // The contact row can be reached one step before the actual
                // landing. Try resuming after that step as well, without
                // changing any velocity by hand.
                if (s.VSpeed>0 && i+1<count && path[i+1].VSpeed==0 &&
                    path[i+1].X==s.X && path[i+1].RoundedY==y && w.Gain+1>=MinWalkSaving)
                    cuts.Add(w with { To=i+1 });
            }
        }
        cuts.Sort((a,b)=>(b.Gain,b.From,b.To).CompareTo((a.Gain,a.From,a.To)));
        return cuts;
    }

    // Preserve first contact and any explicit user constraint. In the trace,
    // [0,start) still belongs to the original, so expose the complete route
    // to a constraint only after copying that prefix.
    private bool AcceptReturn(int start,int length)
    {
        bool Check(State[] original, State[] after)
        {
            for(int i=start+1;i<length;i++)
                if (map.ReachesGoal(after[i],goal)) return false;
            if (require==null) return true;
            Array.Copy(original, after, start);
            return require(after,start,length);
        }
        return Check(path,next) && (!checkOther || Check(alternate,nextAlt));
    }

    private bool SpliceWalk(WalkCut w, bool repair)
    {
        int join=w.From+w.Walk;
        Array.Fill(trial,w.Arrow,w.From,w.Walk);
        WalkTries++;
        if (TryEdit(w.From,join,w.Gain))
        {
            WalkEdits.Add(new(w,0,0));
            return true;
        }
        if (!repair || Steps>=budget) return false;

        // Replay the proposed walk through the first failure. A release
        // outside the ascent cannot influence a later jump on these maps.
        State live=path[w.From];
        var options=new List<(double Cost,int At,Input Key)>();
        for(int j=w.From;j<count-w.Gain && Steps<budget;j++)
        {
            if ((Steps++ & 511)==0) token.ThrowIfCancellationRequested();
            Input k=j<join?w.Arrow:moves[j+w.Gain];
            if (j>=join && (live.Flags & Bools.InvertedGravity)==0 && (live.VSpeed<0 || (k&Input.Jump)!=0))
            {
                double rank=(k&Input.Jump)!=0 ? 9 : -live.VSpeed;
                options.Add((rank,j,k^Input.Release));
            }
            if(Player.Update(live,k,map,mode) is not State t || !Player.IsAlive(t) || map.ReachesGoal(t,goal)) break;
            live=t;
        }
        // Prefer tiny vertical perturbations near an apex. Replaying the
        // complete suffix decides legality, even far beyond the next landing.
        options.Sort((a,b)=>(a.Cost,-a.At).CompareTo((b.Cost,-b.At)));
        foreach(var v in options.Take(32))
        {
            if(Steps>=budget) break;
            Array.Copy(moves,w.To,trial,join,v.At-join);
            trial[v.At]=v.Key;
            RepairTrials++;
            if (!TryEdit(w.From,v.At+1,w.Gain)) continue;
            WalkEdits.Add(new(w,v.At+1,v.Key));
            return true;
        }
        return false;
    }

    internal List<Input> TrimWalks(int limit, bool repair=true, int locked=0,
        Func<State[],int,int,bool>? condition=null)
    {
        token.ThrowIfCancellationRequested();
        int begin=Math.Max(locked,first);
        if(!valid || timed || map.HasApples || map.HasVines || map.JtoolPhysics ||
            begin+MinWalkSaving>=count || limit<=0) return moves.Take(count).ToList();
        scanningFloors=true;
        require=condition;
        score=Measure(moves,count);
        budget=Steps+Math.Min(200_000,limit);
        try
        {
            for(int pass=0;pass<3 && Steps<budget;pass++)
            {
                var proposals=FindWalks(begin);
                WalkCandidates+=proposals.Count;
                bool edited=false;
                foreach(var w in proposals.Take(8))
                {
                    if(Steps>=budget) break;
                    if(SpliceWalk(w,repair)) { edited=true; break; }
                }
                if (!edited) break;
            }
            token.ThrowIfCancellationRequested();
            return moves.Take(count).ToList();
        }
        finally { scanningFloors=false; require=null; }
    }
}

public partial class Search
{
    private bool allowLoops;
    internal int LoopSteps { get; private set; }
    internal int LoopCount { get; private set; }
    internal int LoopProposals { get; private set; }
    internal int LoopRepairs { get; private set; }
    internal TimeSpan LoopTime { get; private set; }
    internal string LoopLog { get; private set; }="";
    private void TrimReturns(PlayerNode root,State alternateRoot,int visited)
    {
        int length=lastInputs.Count-LaunchFrames;
        if(length<32 || CollisionMap.HasApples || CollisionMap.HasVines || CollisionMap.JtoolPhysics) return;
        long begin=Stopwatch.GetTimestamp();
        var cutter=new RouteShortener(lastInputs,root.State,alternateRoot,CollisionMap,goal,Physics,
            LaunchFrames,Monitor?.Cancellation??default);
        int allowance=(int)Math.Min(48_000L, Math.Min(length*32L, 4L*length+(priorVisits+visited)/250));
        var keys=cutter.TrimWalks(allowance);
        LoopSteps=cutter.Steps;
        LoopRepairs=cutter.RepairTrials;
        LoopProposals=cutter.WalkCandidates;
        if(keys.Count<lastInputs.Count && ReachesGoal(keys))
        {
            LoopCount=cutter.WalkEdits.Count;
            LoopLog=string.Join(" ",cutter.WalkEdits.Select(e=>$"{e.Walk.From}-{e.Walk.To}/{e.Walk.Gain}@{e.Repair}"));
            SetSolution(root,keys);
        }
        LoopTime=Stopwatch.GetElapsedTime(begin);
    }
}
