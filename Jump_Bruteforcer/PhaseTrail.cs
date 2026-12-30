using System.Windows;
namespace Jump_Bruteforcer;

internal enum ShiftKind { Wall, Nudge, Other }
internal readonly record struct Shift(int Frame,int From,int X,int Probe,int Row,ShiftKind Kind,Input Key)
{
    internal int Enter=>From%3;
    internal int Exit=>X%3;
    internal int Sign=>Math.Sign(X-From);
}

// Keep the first continuous prefix separately. Route refinement may change
// both the frame numbers and the wall choices. Never splice between them.
internal sealed record PhaseTrail(Shift[] Changes,int Frames,int MarkFrame,int Visited,PhysicsMode Physics,
    Input[]? Keys=null,Point[]? Points=null)
{
    internal static Shift Observe(CollisionMap map,State a,Input k,State b,int frame)
    {
        bool flip=(a.Flags&Bools.InvertedGravity)!=0;
        bool old=(a.Flags&Bools.ParentInvertedGravity)!=0;
        double y=a.Y+(flip==old?0:flip?-4:4);
        int row=(int)Math.Round(y+(flip?map.InvertedOffset:0));
        int sign=Math.Sign(b.X-a.X);
        bool stop=(map.GetCollisionTypes(b.X+sign,y,flip)&CollisionType.Solid)!=0;
        // A changed phase alone cannot identify a wall. With A/D present
        // do not claim a plain wall acquisition, even beside a solid.
        var kind=(k&(Input.NudgeLeft|Input.NudgeRight))!=0?ShiftKind.Nudge:
                 stop?ShiftKind.Wall:ShiftKind.Other;
        return new(frame,a.X,b.X,row,b.RoundedY,kind,k);
    }
    internal static PhaseTrail? Read(CollisionMap map,State root,IReadOnlyList<Input> keys,PhysicsMode physics,
        (int X,int Y) goal,Waypoint? mark=null,int visited=0,bool prefix=false,
        IList<Point>? expected=null,CancellationToken token=default)
    {
        if(expected!=null&&(expected.Count!=keys.Count+1||expected[0].X!=root.X||expected[0].Y!=root.Y))return null;
        var trace=new List<Shift>();
        Point[]? points=prefix?new Point[keys.Count+1]:null;
        int hit=-1;
        State s=root;
        for(int i=0;;i++){
            if((i&255)==0)token.ThrowIfCancellationRequested();
            if(hit<0&&mark!=null&&mark.Matches(s,map))hit=i;
            if(points!=null)points[i]=new(s.X,s.Y);
            bool end=i==keys.Count;
            if(prefix?map.ReachesGoal(s,goal):end?!map.ReachesGoal(s,goal):map.OnWarp(s))return null;
            if(end)break;
            if(Player.Update(s,keys[i],map,physics) is not State t||!Player.IsAlive(t))return null;
            if(expected!=null&&(t.X!=expected[i+1].X||t.Y!=expected[i+1].Y))return null;
            if(s.X%3!=t.X%3)trace.Add(Observe(map,s,keys[i],t,i+1));
            s=t;
        }
        if(prefix&&(hit!=keys.Count||trace.Count==0))return null;
        return new(trace.ToArray(),keys.Count,hit,visited,physics,prefix?keys.ToArray():null,points);
    }
}
