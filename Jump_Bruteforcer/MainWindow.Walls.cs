using static Jump_Bruteforcer.UI.UiText;
using Jump_Bruteforcer.UI;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private PhaseTrail? wallPreview,wallRoute;
    private Face[]? atlas;
    private Face[] faces=[];
    private int focus;
    private bool wallSync;
    private bool WallOpen=>WallBar.Visibility==Visibility.Visible;
    private bool RouteMode=>WallMode.SelectedIndex<=0;
    private bool IsPartial=>wallRoute==null&&wallPreview!=null&&(!hasResults||search.Candidates.Count==0);
    private PhaseTrail? DisplayTrail=>wallRoute??(IsPartial?wallPreview:null);
    private int WallCountNow=>RouteMode?(DisplayTrail?.Changes.Length??0):faces.Length;
    private static readonly Brush[] PhaseColors=[Brushes.Khaki,Brushes.Orchid,Brushes.DeepSkyBlue];

    private void ResetWalls(){
        wallPreview=wallRoute=null;
        atlas=null;faces=[];focus=0;
        WallBar.Visibility=AdviceWalls.Visibility=Visibility.Collapsed;
        WallOverlay.Children.Clear();
        RefreshMapTools();
    }

    private void SelectWallTrail(){
        wallRoute=null;
        if(hasResults && search.SelectedCandidateIndex>=0 && search.SelectedCandidateIndex<search.Candidates.Count &&
            (WallOpen||shownAdvice?.Pick!=null)){
            var c=search.Candidates[search.SelectedCandidateIndex];
            wallRoute=search.ChangesFor(c,waypoint??shownAdvice?.Pick?.Floor,completed?.Source);
        }
        focus=0;
        if(DisplayTrail is {MarkFrame:>=0} t){
            int i=Array.FindLastIndex(t.Changes,v=>v.Frame<=t.MarkFrame);
            if(i>=0)focus=i;
        }
        RefreshWalls();
    }

    private void WallToggle(object sender,RoutedEventArgs e){
        if(WallOpen)WallClose(sender,e);else OpenWalls(false);
    }
    private void WallFocus(object sender,RoutedEventArgs e)=>OpenWalls(true);
    private void OpenWalls(bool chain){
        if(busy||mapA==null)return;
        if (pickingVia) StopVia();
        WallBar.Visibility=Visibility.Visible;
        RefreshMapTools();
        wallSync=true;
        int xa=waypoint?.XA??shownAdvice?.Pick?.Floor.XA??-1;
        WallMode.SelectedIndex=chain||wallPreview!=null||hasResults&&search.Candidates.Count!=0
            ?0:1+(xa<0?(Math.Max(0,search.StartX)+1)%3:xa);
        wallSync=false;
        SelectWallTrail();
    }
    private void WallClose(object sender,RoutedEventArgs e){
        WallBar.Visibility=Visibility.Collapsed;
        WallOverlay.Children.Clear();
        RefreshMapTools();
    }
    private void WallFilterChanged(object sender,SelectionChangedEventArgs e){
        if(wallSync||WallBar==null||WallOverlay==null||!WallOpen)return;
        focus=0;
        if(RouteMode)SelectWallTrail();else RefreshWalls();
    }
    private void WallMove(object sender,RoutedEventArgs e){
        int n=WallCountNow;
        if(n==0)return;
        focus=(focus+(sender==WallPrev?-1:1)+n)%n;
        RefreshWalls();
    }
    private void WallInspect(object sender,RoutedEventArgs e){
        if(!RouteMode||busy||DisplayTrail is not {} t||focus>=t.Changes.Length)return;
        var step=t.Changes[focus];
        if(IsPartial){
            var part=new FrameTrack(t,T("Walls.Prefix"));
            part.SetFilter(FrameFilter.XAlignChange);
            part.Seek(step.Frame);
            var dialog=new FrameInspector([part],0,T("Walls.Proof",FileName.Text),mapA,mapB){Owner=this};
            dialog.ShowDialog();
        }else if(hasResults&&search.SelectedCandidateIndex>=0){
            tracks??=search.Candidates.Select(c=>new FrameTrack(c)).ToArray();
            var active=tracks[search.SelectedCandidateIndex];
            active.SetFilter(FrameFilter.XAlignChange);
            active.Seek(step.Frame);
            InspectRoute();
        }
    }

    private void RefreshWalls(){
        if(WallBar==null||AdviceWalls==null||WallOverlay==null)return;
        var t=DisplayTrail;
        var chain=t?.Changes.Where(e=>e.Frame<=t.MarkFrame&&e.Kind==ShiftKind.Wall).ToArray()??[];
        AdviceWalls.Visibility=shownAdvice?.Pick!=null&&chain.Length>0?Visibility.Visible:Visibility.Collapsed;
        if(chain.Length!=0){
            string xs=string.Join(" → ",chain.Select(e=>"X"+e.X));
            AdviceWalls.Content=T("Walls.Focus",chain.Length<=3?xs:"… → X"+chain[^1].X);
            AdviceWalls.ToolTip=xs+" · "+(IsPartial?T("Walls.Local",t!.Frames):T(editingEndpoints ? "Previous.Title" : "Walls.Full"));
        }
        if(!WallOpen)return;
        if(!RouteMode){
            atlas??=WallMap.Find(search.CollisionMap);
            faces=atlas.Where(w=>w.Phase==WallMode.SelectedIndex-1 &&
                Enumerable.Range(w.Top,w.Bottom-w.Top+1).Any(y=>(search.CollisionMap.Collision[w.X,y]&CollisionType.Killer)==0))
                .OrderByDescending(w=>w.Bottom-w.Top).ThenBy(w=>w.X).ToArray();
        }
        int n=WallCountNow;
        if(focus>=n)focus=0;
        WallPrev.IsEnabled=WallNext.IsEnabled=n>1;
        WallCount.Text=n==0?"0 / 0":$"{focus+1} / {n}";
        WallSeek.Visibility=RouteMode&&n>0?Visibility.Visible:Visibility.Collapsed;
        WallInfo.ToolTip=WallState.ToolTip=T("Walls.Detail");
        if(RouteMode){
            WallState.Text=t==null?T("Walls.Pick"):IsPartial?T("Walls.Local",t.Frames):T(editingEndpoints ? "Previous.Title" : "Walls.Full")+"  ·  "+t.Frames+"f";
            if(t==null||n==0)WallInfo.Text=T(t==null?"Walls.NoRoute":"Walls.NoChange");
            else{
                var e=t.Changes[focus];
                string action=e.Kind==ShiftKind.Wall?T("Walls.Wall",e.Sign<0?"←":"→"):T("Walls."+e.Kind);
                WallInfo.Text=T("Walls.At",e.Enter,e.Exit,action,e.X,e.Kind==ShiftKind.Wall?e.Probe:e.Row);
                if(e.Kind==ShiftKind.Wall)WallInfo.ToolTip=T("Walls.Rows",e.X,e.Row);
                WallSeek.Content=T("Walls.Inspect",e.Frame);
            }
        }else{
            WallState.Text=T("Walls.Candidate");
            WallInfo.Text=T("Walls.None");
            if(n>0){
                var f=faces[focus];
                string source=string.Join("/",Enumerable.Range(0,3).Where(x=>(f.Mask&(1<<x))!=0));
                WallInfo.Text=T("Walls.From",source,f.Sign<0?"←":"→",f.X,f.Top,f.Bottom);
            }
        }
        DrawWalls();
    }

    private void DrawWalls(){
        if(WallOverlay==null)return;
        WallOverlay.Children.Clear();
        if(!WallOpen || viewport.Scale<=0)return;
        double unit=1/viewport.Scale;
        void Spot(int x,int y,int dir,int xa,bool active,string caption,int top,int bottom){
            var ink=PhaseColors[xa];
            if(bottom>=top){
                WallOverlay.Children.Add(new Line{X1=x,X2=x,Y1=top-.5,Y2=bottom+.5,
                    Stroke=ink,StrokeThickness=(active?4:2.4)*unit,Opacity=active?1:.74});
            }
            if(!active && caption.Length==0)return;
            double r=(active?6:4)*unit;
            var dot=new Ellipse{Width=2*r,Height=2*r,Fill=ink,Stroke=Brushes.Black,StrokeThickness=1.5*unit};
            Canvas.SetLeft(dot,x-r);Canvas.SetTop(dot,y-r);WallOverlay.Children.Add(dot);
            if(!active)return;
            var text=new TextBlock{Text=caption,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=ink};
            var card=new Border{BorderBrush=ink,BorderThickness=new(1),Background=Brushes.Black,CornerRadius=new(4),
                Padding=new(6,2,6,2),Child=text,RenderTransform=new ScaleTransform(unit,unit)};
            card.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double width=card.DesiredSize.Width*unit, height=card.DesiredSize.Height*unit;
            double left=dir>0?x-width-10*unit:x+10*unit;
            if(left<1||left+width>Map.WIDTH-1)left=dir>0?x+10*unit:x-width-10*unit;
            Canvas.SetLeft(card,Math.Max(0,left));
            Canvas.SetTop(card,Math.Min(Map.HEIGHT-height,Math.Max(1,y-height/2)));
            WallOverlay.Children.Add(card);
        }
        if(RouteMode&&DisplayTrail is {} t){
            if(IsPartial && t.Points!=null){
                var line=new Polyline{Points=new PointCollection(t.Points),Stroke=Brushes.Khaki,
                    StrokeThickness=1.9*unit,StrokeDashArray=new DoubleCollection{4,2},Opacity=.94};
                WallOverlay.Children.Add(line);
            }
            foreach(int i in Enumerable.Range(0,t.Changes.Length).OrderBy(i=>i==focus)){
                var e=t.Changes[i];
                bool wall=e.Kind==ShiftKind.Wall;
                int y=wall?e.Probe:e.Row;
                string label=wall?$"X{e.X}   XA{e.Exit}":$"F{e.Frame}   XA{e.Exit}";
                Spot(e.X,y,e.Sign,e.Exit,i==focus,wall?(e.Sign>0?label+"  →":"←  "+label):label,1,0);
            }
        }else if(!RouteMode){
            foreach(int i in Enumerable.Range(0,faces.Length).OrderBy(i=>i==focus)){
                var f=faces[i];
                Spot(f.X,(f.Top+f.Bottom)/2,f.Sign,f.Phase,i==focus,
                    i==focus?(f.Sign>0?$"X{f.X}  →":$"←  X{f.X}"):"",f.Top,f.Bottom);
            }
        }
    }
}
