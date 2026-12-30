namespace Jump_Bruteforcer;
public partial class Search
{
    // Invoked on demand for the selected final candidate only, after solving.
    internal PhaseTrail? ChangesFor(SolutionCandidate route,Waypoint? mark)
    {
        bool saved=Player.AllowNudge;
        try{
            Player.AllowNudge=route.Inputs.Any(k=>(k&(Input.NudgeLeft|Input.NudgeRight))!=0);
            var state=Root().State with {Y=route.Physics.Store(StartY),VSpeed=route.Physics.Store(StartingVSpeed),
                AppleTick=route.AppleStart??InitialTick};
            return PhaseTrail.Read(CollisionMap,state,route.Inputs,route.Physics,goal,mark,expected:route.Points);
        }finally{Player.AllowNudge=saved;}
    }
}
