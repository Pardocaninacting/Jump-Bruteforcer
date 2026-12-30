namespace Jump_Bruteforcer;

public partial class Search
{
    internal int LandingWaits { get; private set; }

    // Some engines require the floor collision to have completed before a fresh
    // ground jump. Preserve BH when a neutral frame would alter the jump.
    private void ResolveTouchdowns(PlayerNode root)
    {
        State s=root.State;
        var edits=new List<Input>(lastInputs.Count);
        foreach (var k in lastInputs)
        {
            if (Player.Update(s,k,CollisionMap,Physics) is not State n || !Player.IsAlive(n)) return;
            if ((k&Input.Jump)!=0 && (s.VSpeed>0 || edits.Count==0) && (s.Flags & Bools.InvertedGravity)==0 &&
                (CollisionMap.GetCollisionTypes(s.X,s.Y+1,false) & CollisionType.Solid)!=0 &&
                Player.Update(s,Input.Neutral,CollisionMap,Physics) is State rest &&
                rest.X==s.X && rest.Y==s.Y && rest.VSpeed==0 && Player.IsAlive(rest) &&
                !CollisionMap.ReachesGoal(rest,goal) &&
                Player.Update(rest,k,CollisionMap,Physics) is State after && after==n)
            {
                edits.Add(Input.Neutral);
            }
            edits.Add(k);
            s=n;
        }
        if (edits.Count==lastInputs.Count || !ReachesGoal(edits)) return;
        var other=new Search(start,goal,CollisionMap)
        {
            StartingVSpeed=this.StartingVSpeed, UseFloat32=!UseFloat32, Monitor=this.Monitor
        };
        if (other.ReachesGoal(lastInputs) && !other.ReachesGoal(edits)) return;
        LandingWaits=edits.Count-lastInputs.Count;
        SetSolution(root,edits);
    }
}
