using Jump_Bruteforcer;
using System.IO;
using System.Diagnostics;
using System.Numerics;
using static Jump_Bruteforcer.Input;

namespace Jump_Bruteforcer;
internal static class FloorAssist
{
    internal record Source(int X,double Y,(int X,int Y) Goal) {
        public State Root(PhysicsMode m)=>new PlayerNode(X,Y,0,physics:m).State;
    }
    internal static List<State> Full(Source t,CollisionMap map,List<Input> keys,PhysicsMode mode){
        var states=new List<State>{t.Root(mode)};
        for(int i=0;i<keys.Count;i++){
            var s=states[^1];
            if(map.ReachesGoal(s,t.Goal)||Player.Update(s,keys[i],map,mode) is not State z||!Player.IsAlive(z))
                throw new InvalidOperationException("replay");
            states.Add(z);
        }
        if(!map.ReachesGoal(states[^1],t.Goal))throw new InvalidOperationException("replay");
        return states;
    }
    internal record Option(int After,int XA,int Band=32,bool Plain=false,bool Repair=true,int Limit=40_000,int? Join=null,int ExtraFrames=0,bool RespectPlain=false);
    record Link(State S,int Prev,Input K,int Depth,int Effort,bool Held);
    internal record Patch(List<Input> Keys,int End,int Join,int Extra,int Repaired,int Used,int Work,int Reached);
    static int Cactus(IEnumerable<Input> keys){
        int extra=0;bool down=false;
        foreach(var k in keys){
            if ((k&Jump)!=0) down=true;
            if ((k&Release)!=0){ if (!down) extra++; down=false; }
        }
        return extra;
    }
    // The operator chooses a frame on a platform and an XA for returning to it.
    // Find an old takeoff on that phase and keep its X. Search from the actual
    // incoming state, never from a rounded or artificially aligned state.
    internal static Patch? Assist(Source t,CollisionMap map,List<Input> keys,Option opt,out string info, CancellationToken token=default){
        const PhysicsMode mode=PhysicsMode.Double;
        int begin=opt.After;
        if(begin<0||begin>=keys.Count||opt.XA is <0 or >2||opt.Band<0||opt.Limit<1||opt.ExtraFrames is <0 or >300)throw new ArgumentException();
        if(map.HasApples||map.HasVines||map.JtoolPhysics||map.Platforms.Count>0||keys.Any(k=>((int)k&48)!=0))
            throw new ArgumentException("requires a static solid floor route without A/D");
        var path=Full(t,map,keys,mode);
        var alt=Full(t,map,keys,PhysicsMode.Float32);
        var initial=path[begin];
        int y=initial.RoundedY, xa=opt.XA;
        bool Solid(int x)=>x>=0&&x<Map.WIDTH&&y>=0&&y<Map.HEIGHT-1&&
            (map.Collision[x,y]&(CollisionType.Killer|CollisionType.Solid))==0&&
            (map.Collision[x,y+1]&CollisionType.Solid)!=0;
        int left=initial.X,right=initial.X;
        while(Solid(left-1))left--;
        while(Solid(right+1))right++;
        bool Standing(State s)=>s.RoundedY==y&&s.X>=left&&s.X<=right&&
            s.VSpeed==0&&(s.Flags&(Bools.CanDJump|Bools.InvertedGravity))==Bools.CanDJump;
        if(!Solid(initial.X)||!Standing(initial)||!Standing(alt[begin])||alt[begin].X!=initial.X)throw new ArgumentException("select a settled frame on a solid floor");
        int end=opt.Join??Enumerable.Range(begin+1,keys.Count-begin-1)
            .FirstOrDefault(i=>Standing(path[i])&&path[i].X%3==xa&&Standing(alt[i])&&alt[i].X==path[i].X&&(keys[i]&Jump)!=0);
        info=$"platform={left}..{right}@{y}";
        if(end<=begin || end>=keys.Count || !Standing(path[end])||path[end].X%3!=xa||!Standing(alt[end])||alt[end].X!=path[end].X){
            info+=" no matching takeoff"; return null;
        }
        int target=path[end].X;
        int cap=Math.Min(300,end-begin+opt.ExtraFrames);
        var queue=new PriorityQueue<int,(int,int)>();
        var seen=new Dictionary<(int,int,int,Bools,Input,bool),int>();
        var nodes=new List<Link>{new(initial,-1,0,0,0,false)};
        var options=new NeighborCandidate[PlayerNode.MaxNeighborCount];
        int work=0, reached=0;
        var visited=new HashSet<long>();
        int Distance(State s){
            int x=s.X;
            int Edge(int e)=>Math.Abs(x-e)+Math.Abs(target-e);
            int dx=x%3==xa?Math.Abs(target-x):Math.Min(Edge(left-1),Edge(right+1));
            return (dx+2)/3+(int)Math.Round(Math.Abs(s.Y-y)/4);
        }
        queue.Enqueue(0,(0,0));
        Patch? best=null;
        var initialScore=InputSimplifier.Measure(keys).Actions;
        const int MaxReplays=100_000;
        var next=path.ToArray();
        var floats=alt.ToArray();
        Array.Resize(ref next,next.Length+opt.ExtraFrames);
        Array.Resize(ref floats,floats.Length+opt.ExtraFrames);
        int Walk(List<Input> moves, State[] states, PhysicsMode physics, int from){
            for(int i=from;i<moves.Count;i++){
                if(++work>MaxReplays || Player.Update(states[i],moves[i],map,physics) is not State s ||
                    !Player.IsAlive(s)|| (i+1<moves.Count&&map.ReachesGoal(s,t.Goal)))return i;
                states[i+1]=s;
            }
            State last=states[moves.Count];
            State reference=physics==mode?path[^1]:alt[^1];
            if(!map.ReachesGoal(last,t.Goal)||!map.SameWarp(reference,last)&&
                (map.OnWarp(reference)||map.OnWarp(last)||last.X!=reference.X||reference.VSpeed==0&&last.VSpeed!=0))return moves.Count;
            return moves.Count+1;
        }
        void Connect(int id){
            var link=nodes[id];
            if(!visited.Add(BitConverter.DoubleToInt64Bits(link.S.Y)))return;
            reached++;
            var piece=new Input[link.Depth];
            for(int k=piece.Length-1;k>=0;k--){piece[k]=nodes[id].K;id=nodes[id].Prev;}
            int extra=Cactus(piece);
            if((opt.Plain||opt.RespectPlain)&&extra>0)throw new Exception("unexpected repeated release");
            List<Input> candidate=[..keys.Take(begin),..piece,..keys.Skip(end)];
            int reconnect=begin+link.Depth;
            int stop=Walk(candidate,next,mode,begin);
            if(stop<reconnect||next[reconnect].X!=target||!Standing(next[reconnect]))return;
            bool Save(int changed){
                if(candidate.SequenceEqual(keys)||InputSimplifier.Measure(candidate).Actions>initialScore||
                    Cactus(candidate)>(opt.RespectPlain?0:Cactus(keys))||Walk(candidate,floats,PhysicsMode.Float32,begin)<=candidate.Count||
                    !Standing(floats[reconnect])||floats[reconnect].X!=target)return false;
                for(int f=begin;f<=reconnect;f++)
                    if(Math.Abs(floats[f].RoundedY-y)>opt.Band)return false;
                var rank=(candidate.Count,InputSimplifier.Measure(candidate).Actions,extra);
                if(best==null||rank.CompareTo((best.Keys.Count,InputSimplifier.Measure(best.Keys).Actions,best.Extra))<0)
                    best=new(new(candidate),end,reconnect,extra,changed,0,0,0);
                return true;
            }
            if(stop>candidate.Count&&Save(0)||!opt.Repair)return;
            var releases=Enumerable.Range(reconnect,Math.Min(candidate.Count,stop+1)-reconnect)
                .Where(i=>next[i].VSpeed<0&&(candidate[i]&Jump)==0)
                .OrderByDescending(i=>next[i].VSpeed).ThenByDescending(i=>i).Take(24).ToArray();
            foreach(int at in releases){
                token.ThrowIfCancellationRequested();
                if(work>=MaxReplays)break;
                candidate[at]^=Release;
                bool ok=Walk(candidate,next,mode,begin)>candidate.Count&&Save(at+1);
                candidate[at]^=Release;
                if(ok)break;
            }
        }
        // Prefer near-horizontal walking, then an edge drop and wall contact.
        // The envelope is an explicit user limit, not an impossibility proof.
        int used=0;
        while(queue.TryDequeue(out int index,out _)&&used<opt.Limit&&work<MaxReplays){
            token.ThrowIfCancellationRequested();
            var a=nodes[index];
            if(Standing(a.S)&&a.S.X==target&&a.Depth>0){
                Connect(index);
                if(best!=null && a.Depth<=Math.Ceiling(Distance(initial)*1.2))break;
            }
            if(a.Depth>=cap||best!=null&&begin+a.Depth>=best.Join)continue;
            int n=PlayerNode.GetNeighborCandidates<StaticMap>(a.S,map,options,false,true,mode,grid:StateGrid.Fine,suppressNudges:true);
            for(int j=0;j<n&&used<opt.Limit;j++){
                var s=options[j].State;var k=options[j].Input;
                if(Math.Abs(s.RoundedY-y)>opt.Band||map.ReachesGoal(s,t.Goal)||
                    (s.Flags&Bools.InvertedGravity)!=0)continue;
                bool held=a.Held||(k&Jump)!=0;
                if((k&Release)!=0){
                    if((opt.Plain||opt.RespectPlain)&&!held)continue;
                    held=false;
                }
                int cost=a.Effort+BitOperations.PopCount((uint)(((a.K^k)&(Left|Right))|(k&(Jump|Release))));
                var key=(s.X,(int)Math.Round(s.Y*100),(int)Math.Round(s.VSpeed*100),s.Flags&~Bools.FacingRight,k&(Left|Right),held);
                int g=(a.Depth+1)*3+cost*4;
                if(seen.TryGetValue(key,out int old)&&old<=g)continue;
                seen[key]=g;
                int priority=g+Distance(s)*6;
                queue.Enqueue(nodes.Count,(priority,nodes.Count));
                nodes.Add(new(s,index,k,a.Depth+1,cost,held));used++;
            }
        }
        info+=$" to={end} targetX={target} states={used} replay={work} arrivals={reached}";
        return best==null?null:best with{ Used=used,Work=work,Reached=reached };
    }
}
