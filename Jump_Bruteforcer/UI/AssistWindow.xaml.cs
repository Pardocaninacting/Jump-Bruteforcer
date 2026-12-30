using static Jump_Bruteforcer.UI.UiText;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Jump_Bruteforcer.UI;

public partial class FrameInspector
{
    internal void EnableAssist(Search run, FloorAssist.Source? source=null)
    {
        if (run.ViaMark!=null || run.StartingVSpeed!=0 || run.CollisionMap.HasApples || run.CollisionMap.HasVines ||
            run.CollisionMap.JtoolPhysics || run.CollisionMap.Platforms.Count!=0 ||
            run.Candidates.Any(r=>r.Inputs.Any(k=>(k&(Input.NudgeLeft|Input.NudgeRight))!=0))) return;
        EditFloor.Visibility=Visibility.Visible;
        EditFloor.Click+=(_,_)=>{
            Stop();
            var route=run.Candidates[SelectedTrack];
            new AssistWindow(run, route, track.Frame, FileLabel.Text, mapA, source) { Owner=this }.ShowDialog();
        };
    }
}

public partial class AssistWindow : Window
{
    private readonly Search run;
    private readonly int after;
    private readonly List<Input> inputs;
    private readonly FloorAssist.Source start;
    private readonly string title;
    private readonly ImageSource? picture;
    private readonly PhysicsMode precision;
    private readonly CancellationTokenSource lifetime=new();
    internal FloorAssist.Patch? Proposed {get;private set;}

    internal AssistWindow(Search solver, SolutionCandidate route, int frame,string file,ImageSource? map,FloorAssist.Source? source=null)
    {
        InitializeComponent();
        Closed+=(_,_)=>{closed=true; lifetime.Cancel();};
        run=solver;after=frame;inputs=route.Inputs.ToList();precision=route.Physics;
        start=source??new(run.StartX,run.StartY,(run.GoalX,run.GoalY));
        title=file; picture=map;
        var here=route.Points[frame];
        SourceText.Text=T("Edit.Start",frame,(int)here.X,(int)here.X%3,CoordinateText.Exact(here.Y));
        int xa=(int)here.X%3;
        Phase.ItemsSource=new[]{"XA 0","XA 1","XA 2"};
        Phase.SelectedIndex=xa;
        for(int i=frame+1;i<inputs.Count;i++)
        {
            var p=route.Points[i];
            if((inputs[i]&Input.Jump)!=0 && Math.Round(p.Y)==Math.Round(here.Y) && (int)p.X%3!=xa)
            {Phase.SelectedIndex=(int)p.X%3;break;}
        }
        Plain.IsEnabled=!run.DisableCactus;
        Status.Text=T("Edit.Preview");
        Detail.Text=T("Edit.Scope");
        Phase.SelectionChanged+=(_,_)=>ResetResult();
        foreach(var field in new[]{Extra,Band,Cap}) field.TextChanged+=(_,_)=>ResetResult();
        Plain.Click+=(_,_)=>ResetResult();
        Freeze.Click+=(_,_)=>ResetResult();
    }
    private bool closed;
    private void ResetResult()
    {
        Proposed=null;
        Inspect.IsEnabled=Copy.IsEnabled=false;
        Status.Text=T("Edit.Preview");
        Detail.Text=T("Edit.Scope");
    }
    private async void OnTry(object sender,RoutedEventArgs e)=>await TryLocal();
    internal async Task TryLocal()
    {
        if(!TryNow.IsEnabled || closed)return;
        ResetResult();
        if(!int.TryParse(Extra.Text,out int extra)||extra is <0 or >300||
            !int.TryParse(Band.Text,out int band)||band is <1 or >608||
            !int.TryParse(Cap.Text,out int cap)||cap is <1 or >500000)
        { Status.Text=T("Edit.Bad");Detail.Text=T("Edit.Range");return; }
        if(after>=inputs.Count||run.LaunchFrames>0&&after<=run.LaunchFrames)
        { Status.Text=T("Edit.Rest"); return; }
        var choice=new FloorAssist.Option(after,Phase.SelectedIndex,band,Plain.IsChecked==true,
            Freeze.IsChecked!=true,cap,ExtraFrames:extra,RespectPlain:run.DisableCactus);
        TryNow.IsEnabled=Fields.IsEnabled=false;
        Status.Text=T("Edit.Work");
        try
        {
            var started=Stopwatch.GetTimestamp();
            var (p,missing)=await Task.Run(()=>{
                var result=FloorAssist.Assist(start,run.CollisionMap,inputs,choice,out string info,lifetime.Token);
                return (result,info.EndsWith("no matching takeoff",StringComparison.Ordinal));
            });
            if(closed)return;
            if(p==null)
            {
                Status.Text=T(missing?"Edit.Missing":"Edit.None");
                Detail.Text=T(missing?"Edit.Select":"Edit.Advice");
                return;
            }
            Status.Text=T("Edit.Result",inputs.Count,p.Keys.Count,InputSimplifier.Measure(inputs).Actions,InputSimplifier.Measure(p.Keys).Actions);
            Detail.Text=T("Edit.Done",p.End,p.Join,p.Used,Stopwatch.GetElapsedTime(started).TotalMilliseconds)
                +"\n"+(p.Repaired==0?T("Edit.Same"):T("Edit.Changed",p.Repaired));
            Proposed=p;
            Inspect.IsEnabled=Copy.IsEnabled=true;
        }
        catch(OperationCanceledException) when(closed){}
        catch(ArgumentException){Status.Text=T("Edit.Rest");}
        catch(InvalidOperationException){Status.Text=T("Edit.Dual");}
        finally {if(!closed)TryNow.IsEnabled=Fields.IsEnabled=true;}
    }
    internal FrameTrack[] PreviewTracks()
    {
        FrameTrack Track(int index,List<Input> keys)
        {
            var states=FloorAssist.Full(start,run.CollisionMap,keys,precision);
            var points=new PointCollection(states.Select(s=>new Point(s.X,s.Y)));
            var route=new SolutionCandidate(index,keys.Count,0,0,SearchOutput.GetMacro(keys),"",points,"","")
                {Inputs=keys.ToImmutableArray(),Physics=precision,
                 Timing=GoalTiming.Observe(null,states[^1],keys.Count,run.CollisionMap,start.Goal)};
            var item=new FrameTrack(route);
            item.Seek(after);
            return item;
        }
        return [Track(1,inputs),Track(2,Proposed!.Keys)];
    }
    private void OnView(object sender,RoutedEventArgs e)
    {
        if(Proposed==null)return;
        new FrameInspector(PreviewTracks(),1,title,picture){Owner=this}.ShowDialog();
    }
    private void OnCopy(object sender,RoutedEventArgs e)
    {
        if(Proposed==null)return;
        try {Clipboard.SetText(SearchOutput.GetMacro(Proposed.Keys));Status.Text=T("Edit.Copied");}
        catch(System.Runtime.InteropServices.ExternalException){Status.Text=T("Edit.Clipboard");}
    }
}
