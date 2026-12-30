namespace Jump_Bruteforcer;

internal sealed partial class Rescue
{
    // A contact is a replayable arrival, not a location we can teleport to.
    // Keep the complete incoming state, including vertical speed and jump flags.
    private sealed class Landings(Rescue search, CollisionMap map, (int X,int Y) goal, uint[,] distance)
    {
        private readonly record struct Surface(int Left, int Right, int Row);
        private sealed record Arrival(State State, List<Input> Keys, int Floor, int Ordinal, bool Passed=false);
        private readonly int[] index = new int[Map.WIDTH*Map.HEIGHT];
        private readonly List<Surface> floors = [default]; // number 0 denotes the actual goal
        private readonly List<Arrival> arrivals = [];
        private readonly HashSet<int> reached = [];
        private readonly HashSet<int> phases = [];
        private readonly HashSet<int> physical = [];
        private readonly HashSet<(int Source,int Target,int Trial)> attempted = [];
        private int target, entrance;
        private Arrival source=null!;

        private int At(State s) => index[s.RoundedY*Map.WIDTH+s.X];
        private bool Foot(int x,int y) => distance[x,y]!=uint.MaxValue &&
            (map.Collision[x,y] & (CollisionType.Solid|CollisionType.Killer))==0 &&
            (map.Collision[x,y+1] & CollisionType.Solid)!=0;

        private void Index()
        {
            for (int y=0; y<Map.HEIGHT-1; y++)
            {
                if ((y&31)==0) search.CheckProgress();
                for (int x=0; x<Map.WIDTH; x++)
                {
                    if (!Foot(x,y)) continue;
                    int left=x;
                    while (x+1<Map.WIDTH && Foot(x+1,y)) x++;
                    Array.Fill(index, floors.Count, y*Map.WIDTH+left, x-left+1);
                    floors.Add(new(left,x,y));
                }
            }
        }

        // Only the local queue is biased toward an unexplored floor.
        // An arrival there never satisfies the actual goal on its own.
        internal bool Detour(Waypoint mark) => entrance!=0 && target==0 && mark.Stand &&
            mark.XA>=0 && source.State.X%3!=mark.XA && source.State.RoundedY==mark.Top &&
            source.State.X>=mark.Left && source.State.X<=mark.Right;
        internal bool ContinueAt(State state,List<Input> prefix){
            int floor=At(state);
            if(floor==0)return false;
            arrivals.Add(new(state,prefix,floor,arrivals.Count,true));
            phases.Add(3*floor+state.X%3+3*floors.Count);
            reached.Add(floor);
            return true;
        }
        internal IReadOnlyList<Input> Prefix => source.Keys;
        internal bool ToGoal => target==0 && entrance==0;
        internal uint Score(State s)
        {
            if (target==0) return distance[s.X,s.RoundedY];
            var p=floors[target];
            return (uint)Math.Max(Math.Max(p.Left-s.X,s.X-p.Right)/3,Math.Abs(p.Row-s.RoundedY)/7)+1;
        }

        internal bool Hit(State s) => target>0 && At(s)==target && search.Floor(s);

        internal bool Capture(State s,int link,PathLinkStore links,bool passed=false)
        {
            int floor=At(s);
            if (floor==0 || !search.Floor(s) || !phases.Add(3*floor+s.X%3+(passed ? 3*floors.Count : 0))) return false;
            physical.Add(3*floor+s.X%3);
            var keys=new List<Input>(source.Keys);
            keys.AddRange(SearchOutput.GetInputs(link,links));
            reached.Add(floor);
            arrivals.Add(new(s,keys,floor,arrivals.Count,passed));
            // Once all three phases have come back, spend the remaining
            // budget on the outgoing jumps instead of enumerating more returns.
            return floor==entrance && physical.Contains(3*floor) && physical.Contains(3*floor+1) && physical.Contains(3*floor+2);
        }

        internal Answer? Route(State active,List<Input> prefix,PhysicsMode mode,bool passed=false)
        {
            Index();
            entrance=At(active);
            if (entrance==0 || floors.Count>257)
            {
                var rest=search.gate==null ? search.Pass("coarse",active,mode,Travel,2,8_000_000,8_000_000)
                    : search.GuidedPass(active,mode,Travel,2,8_000_000,8_000_000,passed);
                if (rest is not { Solved:true }) return null;
                return new([..prefix,..rest.Keys],mode,0,"Local retry");
            }

            int goalFloor=index[goal.Y*Map.WIDTH+goal.X];
            physical.Add(3*entrance+active.X%3);
            phases.Add(3*entrance+active.X%3+(passed?3*floors.Count:0));
            reached.Add(entrance);
            arrivals.Add(new(active,prefix,entrance,0,passed));

            Answer? Probe(Arrival from,int to,StateGrid grid,int weight,int cap)
            {
                source=from;
                target=to;
                var path=search.gate==null
                    ? search.Pass(entrance>0?"coarse":"floors",from.State,mode,grid,weight,cap,to==0?cap:500_000,guide:this)
                    : search.GuidedPass(from.State,mode,grid,weight,cap,to==0?cap:500_000,from.Passed,this);
                search.TraceVia($"floor {from.Floor}.{from.State.X%3}/{from.Passed} -> {to}  {search.Used}");
                if (path is not { Solved:true } || !map.ReachesGoal(path.End,goal)) return null;
                return new([..from.Keys,..path.Keys],mode,0,"Landings");
            }

            var solution=Probe(arrivals[0],0,Travel,2,8_000_000);
            if (solution!=null) return solution;
            entrance=0;
            for (int it=0;it<160 && search.Remaining>0;it++)
            {
                search.CheckProgress();
                double best=double.PositiveInfinity;
                int chosen=-1,to=-1,trial=-1;
                foreach (var n in arrivals)
                {
                    var a=floors[n.Floor];
                    void Consider(int dest,int variant,double score)
                    {
                        if (n.Passed && search.gate!=null) score-=650;
                        else if (search.gate is {} candidate && candidate.Inside(n.State.X,n.State.RoundedY)) score-=350;
                        if (score>=best || attempted.Contains((n.Ordinal,dest,variant))) return;
                        best=score;
                        chosen=n.Ordinal;
                        to=dest;
                        trial=variant;
                    }

                    if (n.Floor==goalFloor) Consider(0,0,-1000);
                    int height=goal.Y-a.Row;
                    if (height>=0)
                    {
                        Consider(0,0,245-height/2);
                        if (height>=96)
                        {
                            Consider(0,1,255-height/2);
                            Consider(0,2,265-height/2);
                        }
                    }

                    // Rank nearby jumps by horizontal gap, height and approach.
                    // These are scheduling hints, never geometry or physics changes.
                    for (int id=1;id<floors.Count;id++)
                    {
                        if (reached.Contains(id)) continue;
                        var b=floors[id];
                        int dx=Math.Max(0,Math.Max(a.Left-b.Right,b.Left-a.Right));
                        int rise=a.Row-b.Row;
                        if (rise>145 || dx>240+Math.Max(0,-rise)/3) continue;
                        int walk=Math.Max(0,Math.Max(n.State.X-b.Right,b.Left-n.State.X))-dx;
                        double score=dx+Math.Abs(rise)*0.72+walk*0.33+(rise<0?14:0);
                        if (id==goalFloor) score-=80;
                        for (int j=0;j<3;j++) Consider(id,j,score+j*38+n.Ordinal*.01);
                    }
                }

                if (chosen<0) break;
                attempted.Add((chosen,to,trial));
                var from=arrivals[chosen];
                var grid=trial switch { 0=>Travel, 1=>new StateGrid(6,8), _=>new StateGrid(4,3) };
                int weight=trial==1?4:trial==2 && to==0?2:3;
                int cap=to==0?2_500_000:trial==0?950_000:trial==1?1_200_000:1_000_000;
                solution=Probe(from,to,grid,weight,cap);
                if (solution!=null) return solution;
            }
            return null;
        }
    }
    private void CheckProgress()=>monitor.Check(Used);

    private Answer? CrossGap(State origin,PhysicsMode mode,int dir,int previousX, out bool landed)
    {
        landed=false;
        if (Setup(origin,mode,0,dir) is not { } prep) return null;
        int edge=prep.S.X*dir;
        var flight=Pass("column",prep.S,mode,StateGrid.Fine,5,600_000,600_000,true,dir,edge,edge+150,true);
        if (flight==null) return null;
        flight.Keys.InsertRange(0,prep.Keys);
        if (flight.Solved) return new(flight.Keys,mode,0,"Local retry");
        var cross=Replay(origin,flight.Keys,mode);
        if (cross==null) return null;
        int at=cross.FindIndex(s=>s.X*dir>previousX*dir && Floor(s));
        if (at<=0 || Remaining<=0) return null;
        landed=true;
        return new Landings(this,map,goal,distance).Route(cross[at],flight.Keys.Take(at).ToList(),mode);
    }
}
