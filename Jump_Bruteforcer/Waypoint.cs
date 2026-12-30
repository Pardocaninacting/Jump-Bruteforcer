namespace Jump_Bruteforcer;

// Coordinates describe the player origin on the collision grid, inclusive.
internal sealed record Waypoint(int Left,int Top,int Right,int Bottom,int XA=-1,bool Stand=false,bool Jump=false)
{
    internal bool Inside(int x,int y)=>x>=Left&&x<=Right&&y>=Top&&y<=Bottom&&(XA<0||x%3==XA);
    internal bool Matches(in State s,CollisionMap map)
    {
        if(!Inside(s.X,s.RoundedY)||Jump&&(s.Flags&Bools.CanDJump)==0)return false;
        return !Stand || s.VSpeed==0 && (s.Flags&(Bools.InvertedGravity|Bools.CanDJump))==Bools.CanDJump
            && (map.GetCollisionTypes(s.X,s.Y+1,false)&CollisionType.Solid)!=0;
    }
    internal string? Invalid(CollisionMap map)
    {
        if(Left<0||Left>Right||Right>=Map.WIDTH||Top<0||Top>Bottom||Bottom>=Map.HEIGHT||XA is < -1 or > 2)return "Bounds";
        if(map.HasApples||map.HasVines||map.JtoolPhysics||map.Platforms.Count!=0)return "Static";
        bool any=false,phase=false;
        for(int y=Top;y<=Bottom;y++)
        for(int x=Left;x<=Right;x++)
        {
            if((map.Collision[x,y]&(CollisionType.Solid|CollisionType.Killer))!=0)continue;
            any=true;
            if(!Inside(x,y))continue;
            phase=true;
            if(!Stand||y+1<Map.HEIGHT&&(map.Collision[x,y+1]&CollisionType.Solid)!=0)return null;
        }
        return !any?"Blocked":!phase?"Phase":"Floor";
    }
    internal int Distance(State s)
    {
        int dx=Math.Max(0,Math.Max(Left-s.X,s.X-Right));
        int dy=Math.Max(0,Math.Max(Top-s.RoundedY,s.RoundedY-Bottom));
        return Math.Max((dx+2)/3,(dy+9)/10);
    }
    // A click on a walkable row selects that continuous surface.
    internal static Waypoint Select(CollisionMap map,int x,int y)
    {
        bool Foot(int i,int j) => (uint)i<Map.WIDTH&&(uint)j<Map.HEIGHT-1&&
            (map.Collision[i,j]&(CollisionType.Killer|CollisionType.Solid))==0&&
            (map.Collision[i,j+1]&CollisionType.Solid)!=0;
        for(int r=0;r<=8;r++)
        foreach(int j in new[]{y-r,y+r})
        {
            if(!Foot(x,j))continue;
            int l=x,h=x;
            while(Foot(l-1,j))l--;
            while(Foot(h+1,j))h++;
            return new(l,j,h,j,Stand:true);
        }
        return new(Math.Max(x-4,0),Math.Max(y-4,0),Math.Min(x+4,Map.WIDTH-1),Math.Min(y+4,Map.HEIGHT-1));
    }
}
