namespace Jump_Bruteforcer;

// X is the player's origin, one pixel outside the solid column. The row
// belongs to the horizontal collision probe, not to the resulting pose.
internal readonly record struct Face(int X,int Top,int Bottom,int Sign,int Mask)
{
    internal int Phase=>X%3;
    internal bool Covers(int x,int y,int sign)=>X==x && Top<=y && y<=Bottom && sign==Sign;
    internal int Gap(int y)=>Math.Max(0,Math.Max(Top-y,y-Bottom));
}
internal static class WallMap
{
    internal static Face[] Find(CollisionMap map,CancellationToken cancel=default){
        const int W=Map.WIDTH,H=Map.HEIGHT;
        var list=new List<Face>();
        var cells=map.Collision;
        bool Solid(int x,int y)=>(cells[x,y]&CollisionType.Solid)!=0;
        bool Clear(int x,int y)=>(cells[x,y]&(CollisionType.Solid|CollisionType.Killer|CollisionType.Warp))==0;
        for(int x=1;x<W-1;x++){
            if((x&31)==0)cancel.ThrowIfCancellationRequested();
            for(int sign=-1;sign<=1;sign+=2){
                int top=0,mask=0;
                for(int y=0;y<=H;y++){
                    int next=0;
                    if(y<H && Solid(x+sign,y) && !Solid(x,y)){
                        // A step is shortened only when the attempted endpoint
                        // is also solid at the original Y. Ignore jumps through
                        // a one-pixel solid, and include near-corner exits.
                        for(int d=1;d<3;d++){
                            int prev=x-d*sign, end=prev+3*sign;
                            if((uint)prev>=W||(uint)end>=W||Solid(prev,y))break;
                            if(Solid(end,y)&&Clear(prev,y))next|=1<<(prev%3);
                        }
                    }
                    if(next!=mask){
                        if(mask!=0)list.Add(new(x,top,y-1,sign,mask));
                        top=y;mask=next;
                    }
                }
            }
        }
        return list.ToArray();
    }
}
