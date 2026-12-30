using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using Jump_Bruteforcer.UI;
using static Jump_Bruteforcer.UI.UiText;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private bool pickingVia, syncingVia;
    private MapPick? startVia;
    private Waypoint? waypoint;

    private void ToggleVia(object sender,RoutedEventArgs e)
    {
        if(busy||!autoMode||mapA==null)return;
        if (WallOpen) WallClose(sender, e);
        CancelSelection();
        pickingVia=!pickingVia;
        RefreshVia();
    }

    private void StopVia()
    {
        pickingVia=false;
        if(startVia!=null){
            startVia=null;
            if(MapHost.IsMouseCaptured)MapHost.ReleaseMouseCapture();
        }
        RefreshVia();
    }

    private void RemoveVia(object sender,RoutedEventArgs e)=>SetVia(null);
    private void SetVia(Waypoint? next)
    {
        if(waypoint!=next&&!busy&&hasResults){
            if(!editingEndpoints && next!=null && search.CheckExisting(next)){
                RefreshSolution();
                SolutionText.ScrollToHome();
                SetStatus(()=>T("Via.Kept",search.ViaFrame),"GoalColor");
            }else ClearResult();
        }
        shownAdvice=null;
        waypoint=next;
        StopVia();
        if(autoMode)RefreshAutoSummary();
    }

    private void EditVia(object sender,RoutedEventArgs e)
    {
        if(syncingVia||waypoint==null||ViaXA.SelectedIndex<0||busy)return;
        SetVia(waypoint with{XA=ViaXA.SelectedIndex-1,Stand=ViaStand.IsChecked==true,
            Jump=waypoint.Stand?waypoint.Jump:ViaJump.IsChecked==true});
    }

    private void RefreshVia()
    {
        if(ViaBar==null||ViaShape==null)return;
        RefreshAdvice();
        ViaPick.IsEnabled=autoMode;
        ViaPick.ToolTip=autoMode?T("Via.Tip"):T("Via.Manual");
        ViaText.Text = pickingVia ? T("Via.Cancel") : T("Via.Name");
        System.Windows.Automation.AutomationProperties.SetName(ViaPick, ViaText.Text);
        RefreshMapTools();
        ViaBar.Visibility=autoMode&&(pickingVia||waypoint!=null)?Visibility.Visible:Visibility.Collapsed;
        ViaOptions.Visibility=pickingVia?Visibility.Collapsed:Visibility.Visible;
        ViaHint.Visibility=pickingVia?Visibility.Visible:Visibility.Collapsed;
        if(waypoint is {} mark){
            syncingVia=true;
            try{
                ViaXA.SelectedIndex=mark.XA+1;
                ViaStand.IsChecked=mark.Stand;
                ViaStand.Content=T(mark.Stand?"Via.StandLabel":"Via.Stand");
                ViaJump.Visibility=mark.Stand?Visibility.Collapsed:Visibility.Visible;
                ViaJump.IsChecked=mark.Stand||mark.Jump;
                ViaScope.Text=Caption(mark);
                string? reason=mark.Invalid(search.CollisionMap);
                ViaWarning.Text=reason==null?"":T("Via."+reason);
                ViaWarning.Visibility=reason!=null&&!pickingVia?Visibility.Visible:Visibility.Collapsed;
            }finally{syncingVia=false;}
        }else ViaWarning.Visibility=Visibility.Collapsed;
        ViaInspect.Visibility=hasResults&&search.Candidates.Count>0&&search.ViaFrame>=0&&waypoint!=null?Visibility.Visible:Visibility.Collapsed;
        if(ViaInspect.Visibility==Visibility.Visible)ViaInspect.Content=T("Via.Inspect",search.ViaFrame);
        PaintVia(waypoint);
    }
    private void InspectVia(object sender,RoutedEventArgs e)
    {
        if(busy||!hasResults||search.Candidates.Count==0||search.ViaFrame<0)return;
        tracks??=search.Candidates.Select(candidate=>new FrameTrack(candidate)).ToArray();
        tracks[search.SelectedCandidateIndex].Seek(search.ViaFrame);
        InspectRoute();
    }
    private static string Caption(Waypoint mark)
    {
        string Range(int l,int r)=>l==r?l.ToString():$"{l}–{r}";
        return T("Via.Area",Range(mark.Left,mark.Right),Range(mark.Top,mark.Bottom));
    }
    private void PaintVia(Waypoint? mark)
    {
        bool suggested=mark==null&&!pickingVia&&autoMode&&shownAdvice?.Pick!=null;
        if(suggested)mark=shownAdvice!.Pick!.Floor;
        ViaShape.StrokeDashArray=suggested?new System.Windows.Media.DoubleCollection{4,2}:null;
        ViaArrow.Visibility=ViaShape.Visibility=mark==null?Visibility.Collapsed:Visibility.Visible;
        if(mark==null)return;
        double stroke=Math.Max(.25,1.6/viewport.Scale);
        ViaShape.StrokeThickness=stroke;
        double px=1/viewport.Scale;
        ViaArrow.RenderTransform=new System.Windows.Media.ScaleTransform(px,mark.Top<20? -px : px);
        Canvas.SetLeft(ViaArrow,(mark.Left+mark.Right)*0.5);
        Canvas.SetTop(ViaArrow,mark.Top<20 ? mark.Bottom+px : mark.Top-px);
        Canvas.SetLeft(ViaShape,mark.Left-.5-stroke/2);
        Canvas.SetTop(ViaShape,mark.Top-.5-stroke/2);
        ViaShape.Width=mark.Right-mark.Left+1+stroke;
        ViaShape.Height=mark.Bottom-mark.Top+1+stroke;
    }
    private bool BeginVia(Point cursor)
    {
        if(!pickingVia||viewport.Pick(cursor) is not MapPick pick||!MapHost.CaptureMouse())return false;
        Keyboard.Focus(MapHost);
        startVia=pick;
        return true;
    }
    private Waypoint? DragVia(Point cursor)
    {
        if(startVia is not MapPick a||viewport.Pick(cursor) is not MapPick b)return null;
        return new(Math.Min(a.X,b.X),Math.Min(a.GoalRow,b.GoalRow),Math.Max(a.X,b.X),Math.Max(a.GoalRow,b.GoalRow));
    }
    private void FinishVia(Point cursor)
    {
        var rect=DragVia(cursor);
        startVia=null;
        if(MapHost.IsMouseCaptured)MapHost.ReleaseMouseCapture();
        if(rect==null){RefreshVia();return;}
        bool click=rect.Left==rect.Right&&rect.Top==rect.Bottom;
        SetVia(click?Waypoint.Select(search.CollisionMap,rect.Left,rect.Top):rect);
    }
}
