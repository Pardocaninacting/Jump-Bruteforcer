namespace Jump_Bruteforcer;

// Experimental tail of Auto. It only runs after the existing passes have all failed.
// Keep the accepted prefix as inputs. No floating point state crosses physics modes.
internal enum RescueMode { Off, Grid, Local, Both, Late, Full }
internal sealed class Rescue(CollisionMap map, (int X,int Y) goal, uint[,] distance,
    SearchMonitor monitor, int budget, Action<string>? trace = null)
{
    internal int Used { get; private set; }
    private int Remaining => budget - Used;
    internal ushort[]? Visits { get; } = Search.CollectHeatMap ? new ushort[Map.WIDTH * Map.HEIGHT] : null;
    internal record Answer(List<Input> Keys, PhysicsMode Mode, int Protected, string Method);
    private record Path(List<Input> Keys, State End, uint H, bool Solved);
    private static readonly StateGrid Middle = new(20,20);
    private static readonly StateGrid Travel = new(3,4);
    private uint H(State s) => distance[s.X,s.RoundedY];
    private bool Floor(State s) => (s.Flags & Bools.InvertedGravity) == 0 &&
        (map.GetCollisionTypes(s.X,s.Y+1,false) & CollisionType.Solid) != 0;

    private State? Prepare(State s, Input k, PhysicsMode mode)
    {
        if (Remaining <= 0) return null;
        monitor.Check(++Used);
        return Player.Update(s,k,map,mode) is State n && Player.IsAlive(n) && !map.OnWarp(n) ? n : null;
    }

    // Every queue has a fixed key and a fresh closed set. Only the queue changes
    // resolution. Parent links and the physics of a frame remain unquantized.
    private Path? Pass(string label, State start, PhysicsMode mode, StateGrid grid, int weight,
        int allowance, int stale, bool plain = false, int dir = 0, int near = 0, int far = 0, bool column = false)
    {
        int limit = Math.Min(allowance,Remaining);
        if (limit <= 0 || H(start) == uint.MaxValue) return null;
        monitor.Begin("Progress.Retry", Used, grid.Label);
        var queue = new BucketQueue();
        var seen = new VisitedStateSet(grid.Wide);
        var links = new PathLinkStore();
        links.ReserveRootSentinel();
        var steps = new NeighborCandidate[PlayerNode.MaxNeighborCount];
        if (plain) start = start with { Flags=start.Flags | Bools.JumpReleased };
        queue.Push(new(start,0),0,H(start),weight);
        seen.AddSpatial(PlayerNode.StateKey(start,true,grid));
        int best = 0, last = 0, iter = 0;
        State end = start;
        uint min = H(start);
        bool solved = false;
        while (seen.Count<limit && seen.Count-last<stale && queue.TryPop(out var node,out uint cost))
        {
            if ((iter++ & 4095)==0) monitor.Check(Used+seen.Count);
            var s = node.State;
            uint d = H(s);
            if (d<min || map.ReachesGoal(s,goal))
            {
                min=d; last=seen.Count; best=node.NodeIndex; end=s;
                if (map.ReachesGoal(s,goal)) { solved=true; break; }
            }
            int n = PlayerNode.GetNeighborCandidates<StaticMap>(s,map,steps,plain,true,mode,grid:grid,suppressNudges:true);
            for (int j=0;j<n && seen.Count<limit;j++)
            {
                ref readonly var c = ref steps[j];
                var b = c.State;
                if (column && s.X*dir==near)
                {
                    if (b.X!=s.X && (b.X*dir!=near+3 || !Floor(s) || (c.Input & Input.Jump)==0)) continue;
                }
                else if (dir!=0 && s.X*dir>=near && s.X*dir<=far && b.X*dir<=s.X*dir) continue;
                if (!seen.AddSpatial(c.Key)) continue;
                if (Visits!=null)
                {
                    int pixel=b.RoundedY*Map.WIDTH+b.X;
                    if (Visits[pixel]<ushort.MaxValue) Visits[pixel]++;
                }
                queue.Push(new(b,links.Add(node.NodeIndex,c.Input)),cost+1,H(b),weight);
            }
        }
        Used += seen.Count;
        var inputs = SearchOutput.GetInputs(best,links);
        trace?.Invoke($"{label},{grid.Y},{grid.VY},{weight},{seen.Count},{last},{min},{end.X},{end.Y:R},{inputs.Count},{(solved?"ok":seen.Count>=limit?"cap":seen.Count-last>=stale?"stalled":"empty")}");
        return new(inputs,end,min,solved);
    }

    private List<State>? Replay(State start, List<Input> keys, PhysicsMode mode)
    {
        var states = new List<State>(keys.Count+1){start};
        foreach (var k in keys)
        {
            if (map.OnWarp(states[^1]) || Player.Update(states[^1],k,map,mode) is not State n || !Player.IsAlive(n)) return null;
            states.Add(n);
        }
        return states;
    }

    // Walk from the actual spawn; never move the start marker. A/D is restricted
    // to at most one frame on stable ground before any jump, if explicitly enabled.
    private (State S,List<Input> Keys)? Setup(State s, PhysicsMode mode, int shift, int dir)
    {
        var keys = new List<Input>();
        if (!Floor(s)) return null;
        for (int i=0;i<4;i++)
        {
            if (Prepare(s,0,mode) is not State z || !Floor(z) || z.X!=s.X || z.RoundedY!=s.RoundedY) return null;
            if (z==s) break;
            s=z; keys.Add(0);
        }
        if (s.VSpeed!=0) return null;
        if (shift!=0)
        {
            var tap = shift<0 ? Input.NudgeLeft : Input.NudgeRight;
            if (Prepare(s,tap,mode) is not State z || z.X!=s.X+shift || !Floor(z) || s.Y!=z.Y || z.VSpeed!=0) return null;
            keys.Add(tap); s=z;
        }
        if (dir!=0)
        {
            Input k = dir>0 ? Input.Right : Input.Left;
            while (Prepare(s,k,mode) is State z && z.X==s.X+3*dir && z.RoundedY==s.RoundedY && Floor(z))
            {
                s=z; keys.Add(k);
            }
        }
        return (s,keys);
    }

    internal Answer? Solve(State origin,PhysicsMode mode,int normal,bool fineCapped,
        RescueMode plan,bool allowTap)
    {
        monitor.Check(0);
        if (plan==RescueMode.Off || Remaining<=0 || H(origin)==uint.MaxValue || map.HasApples ||
            map.HasVines || map.Platforms.Count!=0 || map.JtoolPhysics || !Floor(origin) || origin.VSpeed!=0) return null;
        bool adaptive=plan!=RescueMode.Local;
        // Probe between 0.10 and 0.02 when the fine pass was cut off. If it
        // exhausted its queue, vary the relative Y and speed scales instead.
        var key = !adaptive ? StateGrid.Normal : fineCapped ? Middle : new StateGrid(8,6);
        int limit = normal<=4_000_000 ? Math.Min(1_000_000,normal)
            : adaptive ? (int)Math.Min((long)normal*4,20_000_000) : Math.Min(normal,12_000_000);
        var scout = Pass("probe",origin,mode,key,adaptive?3:1,limit,Math.Max(300_000,limit/4));
        if (scout==null) return null;
        if (scout.Solved) return new(scout.Keys,mode,0,"Adaptive grid");
        if (plan==RescueMode.Grid || Remaining<=0 || scout.Keys.Count==0) return null;
        var states = Replay(origin,scout.Keys,mode);
        if (states==null) return null;
        int launch = states.FindLastIndex(Floor);
        if (launch<0) return null;
        int span = scout.End.X-states[launch].X;
        int dir = Math.Sign(span);
        bool early = states[launch].RoundedY==origin.RoundedY && Math.Abs(states[launch].X-origin.X)<=96 &&
            states.Take(launch+1).All(s=>!Floor(s) || s.RoundedY==origin.RoundedY);
        // In a long first gap, try the allowed alternate XA before spending
        // millions of states on the same alignment. A near miss can then
        // identify an edge to revisit. Keep the original landing retries
        // when setup is disallowed or a later landing is the bottleneck.
        bool selective=plan==RescueMode.Late && allowTap && early && Math.Abs(span)>=32;
        // A long flight from the first platform is cheap to retry in one column.
        if (!selective && early && Math.Abs(span)>=96 && Setup(origin,mode,0,dir) is { } prep)
        {
            int edge=prep.S.X*dir;
            var flight=Pass("column",prep.S,mode,StateGrid.Fine,5,600_000,600_000,true,dir,edge,edge+150,true);
            if (flight!=null)
            {
                flight.Keys.InsertRange(0,prep.Keys);
                if (flight.Solved) return new(flight.Keys,mode,0,"Local retry");
                var cross = Replay(origin,flight.Keys,mode);
                if (cross!=null)
                {
                    int at=cross.FindIndex(s=>s.X*dir>scout.End.X*dir && Floor(s));
                    if (at>0)
                    {
                        var onward=Continue(origin,mode,flight.Keys.Take(at).ToList(),cross[at]);
                        if (onward!=null) return onward;
                        return null;
                    }
                }
            }
        }

        // A cut keeps the true velocity, jump flags and alignment. Try the
        // flight itself, then include part of the approach in the new queue.
        var tested = new HashSet<(State,int,int,int)>();
        for (int round=0;!selective && round<4 && Remaining>0;round++)
        {
            var current = scout;
            int previous=-1;
            foreach (int back in new[]{0,3,20})
            {
                int cut=Math.Max(0,launch-back);
                if (cut==previous) continue;
                previous=cut;
                bool hold=back==20 && Math.Abs(span)>=96;
                if (!tested.Add((states[cut],back,hold?states[launch].X:0,hold?scout.End.X:0))) continue;
                var grid=adaptive && back==3 ? new StateGrid(50,20) : StateGrid.Fine;
                int stale=early ? 120_000 : 1_200_000;
                var tail=Pass("cut"+cut,states[cut],mode,grid,hold?5:back==0?1:3,stale*3,stale,false,
                    hold?dir:0,states[launch].X*dir,scout.End.X*dir);
                if (tail==null || (!tail.Solved && tail.H>=scout.H)) continue;
                tail.Keys.InsertRange(0,scout.Keys.Take(cut));
                if (tail.Solved) return new(tail.Keys,mode,0,"Local retry");
                var newer=Replay(origin,tail.Keys,mode);
                if (newer==null) continue;
                int next=newer.FindLastIndex(Floor);
                if (next<0) continue;
                scout=tail; states=newer; launch=next;
                span=scout.End.X-states[launch].X; dir=Math.Sign(span);
                break;
            }
            if (scout==current) break;
        }

        if ((plan!=RescueMode.Full && plan!=RescueMode.Late) || !allowTap || !early || dir==0 || Math.Abs(span)<32 || Remaining<=0) return null;
        // Never carry a Double prefix into a Float32 attempt.
        var root=origin with {Y=PhysicsMode.Float32.Store(origin.Y)};
        foreach(int shift in new[]{dir,-dir})
        {
            bool close=scout.H<=4 && Math.Abs(span)>=96;
            if (Setup(root,PhysicsMode.Float32,shift,close?dir:0) is not { } entry) continue;
            var grid=close ? new StateGrid(50,20) : H(origin)>96 ? Travel : StateGrid.Normal;
            int edge=dir*entry.S.X;
            var r=Pass(shift>0?"setupD":"setupA",entry.S,PhysicsMode.Float32,grid,grid==Travel?2:3,
                4_000_000,close ? 2_000_000 : 350_000,false,close?dir:0,edge,edge+150,close);
            if (selective && !close && r is { Solved:false, H:<=4 } &&
                Math.Abs(r.End.X-entry.S.X)>=96 && Remaining>0 &&
                Setup(root,PhysicsMode.Float32,shift,dir) is { } edgeSetup)
            {
                entry=edgeSetup;
                edge=dir*entry.S.X;
                r=Pass("edgeRetry",entry.S,PhysicsMode.Float32,new StateGrid(50,20),3,
                    4_000_000,2_000_000,false,dir,edge,edge+150,true);
            }
            if (r is not { Solved:true }) continue;
            int locked=entry.Keys.Count;
            r.Keys.InsertRange(0,entry.Keys);
            return new(r.Keys,PhysicsMode.Float32,locked,"Setup retry");
        }
        return null;
    }
    private Answer? Continue(State origin,PhysicsMode mode,List<Input> prefix,State s)
    {
        var rest=Pass("coarse",s,mode,Travel,2,8_000_000,8_000_000);
        if (rest is not {Solved:true}) return null;
        rest.Keys.InsertRange(0,prefix);
        return new(rest.Keys,mode,0,"Local retry");
    }
}
