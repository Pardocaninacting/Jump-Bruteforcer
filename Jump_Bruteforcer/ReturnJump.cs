namespace Jump_Bruteforcer;
internal sealed partial class Rescue
{
    internal Waypoint? NextSurface {get;init;}
    private readonly HashSet<int> launchSamples=[];
    private bool CanTestReturn(State s,Waypoint mark,Waypoint next){
        bool right=next.Left+next.Right>mark.Left+mark.Right;
        return s.VSpeed>0 && mark.Inside(s.X,s.RoundedY) && !mark.Inside(s.X+(right?3:-3),s.RoundedY)
            && launchSamples.Count<12 && launchSamples.Add((int)Math.Round(s.Y*10000));
    }

    // Try an actual landing (including its fractional Y) and replay the entire
    // approach + onward jump before putting that entry in the platform queue.
    private bool ConnectReturn(State s,Waypoint mark,Waypoint next,PhysicsMode mode,Landings guide,
        PathLinkStore links,int child,ref int used){
        for(int wait=0;wait<=3;wait++){
            if(mark.Matches(s,map)){
                var samples=new Advisor(map,distance,[],mode,monitor,5500);
                var jump=samples.Depart(s,mark,next,5500);
                used+=samples.Spent;
                if(jump==null)return false;
                var path=new List<Input>(guide.Prefix);
                path.AddRange(SearchOutput.GetInputs(child,links));
                for(int i=0;i<wait;i++)path.Add(Input.Neutral);
                int launch=path.Count;
                path.AddRange(jump);
                var steps=Replay(viaOrigin,path,mode);
                if(steps==null || !mark.Matches(steps[launch],map) || !next.Matches(steps[^1],map))return false;
                for(int i=0;i<steps.Count;i++)if(map.ReachesGoal(steps[i],goal))return false;
                if(!guide.ContinueAt(steps[^1],path))return false;
                monitor.WallPrefix=PhaseTrail.Read(map,viaOrigin,path.Take(launch).ToArray(),mode,goal,mark,
                    SurveyOffset+Used+used,prefix:true,token:monitor.Cancellation)??monitor.WallPrefix;
                return true;
            }
            if(wait==3)break;
            used++;
            if(Player.Update(s,0,map,mode) is not State t||!Player.IsAlive(t))break;
            s=t;
        }
        return false;
    }
}
