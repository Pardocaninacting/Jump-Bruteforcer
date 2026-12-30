using System.Windows;
using System.Windows.Media;
using static Jump_Bruteforcer.UI.UiText;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;
public partial class MainWindow
{
    private Advice? shownAdvice;

    private void PresentAdvice(Advice? info)
    {
        shownAdvice=info?.Pick!=null ? info : null;
        RefreshWalls();
        RefreshAdvice();
        PaintVia(waypoint);
    }

    private void RefreshAdvice()
    {
        if(AdviceBar==null)return;
        bool visible=autoMode && !pickingVia && waypoint==null && shownAdvice?.Pick!=null;
        AdviceBar.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        if(!visible||shownAdvice?.Pick is not {} pick)return;
        var a=pick.Floor;
        AdviceArea.Text=T("Suggest.Gate",a.Left,a.Right,a.Top,a.XA);
        string evidence=T("Suggest.Hint",pick.Next.Top,a.XA,pick.Hits,pick.Samples);
        FitAdviceEvidence(evidence);
        AdviceEvidence.ToolTip=AdviceArea.ToolTip=T("Suggest.Detail",pick.X,pick.Y,
            pick.Next.Left,pick.Next.Right,pick.Next.Top,pick.Samples);
        AdviceArea.ToolTip=AdviceEvidence.ToolTip=evidence + "\n" + AdviceEvidence.ToolTip;
        AdviceStatus.Text=T("Suggest."+(busy?shownAdvice.Attempted&&!shownAdvice.Confirmed?"Miss":autoPolicy.Guide is Guidance.Try or Guidance.FirstWall?"Working":"Pending":
            shownAdvice.Confirmed?"Good":shownAdvice.Attempted?"Miss":search.Candidates.Count>0?"Mismatch":"Local"));
        AdviceStatus.Foreground=(Brush)FindResource(!busy && shownAdvice.Confirmed?"StartColor":"GoalColor");
        bool seek=!busy && hasResults && shownAdvice.Confirmed && search.SuggestedFrame>=0;
        AdviceFrame.Visibility=seek?Visibility.Visible:Visibility.Collapsed;
        if(seek)AdviceFrame.Content=T("Via.Inspect",search.SuggestedFrame);
        AdvicePin.Visibility=HideAdvice.Visibility=busy?Visibility.Collapsed:Visibility.Visible;
    }

    private void AdviceEvidenceResized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && shownAdvice?.Pick is {} p)
            FitAdviceEvidence(T("Suggest.Hint", p.Next.Top, p.Floor.XA, p.Hits, p.Samples));
    }

    private void FitAdviceEvidence(string text)
    {
        if (shownAdvice?.Pick is not {} p) return;
        AdviceEvidence.Text = AdviceEvidence.ActualWidth switch
        {
            < 115 => $"Y{p.Next.Top} · {p.Hits}/{p.Samples}",
            < 320 => $"XA{p.Floor.XA} → Y{p.Next.Top} · {p.Hits}/{p.Samples}",
            _ => text
        };
    }

    private void AdvicePinClick(object sender,RoutedEventArgs e)
    {
        if(busy||!autoMode||shownAdvice?.Pick is not {} p)return;
        SetVia(p.Floor);
    }
    private void AdviceHideClick(object sender,RoutedEventArgs e)=>PresentAdvice(null);
    private void AdviceFrameClick(object sender,RoutedEventArgs e)
    {
        if(busy || !hasResults || shownAdvice?.Confirmed!=true || search.SuggestedFrame<0 || search.SelectedCandidateIndex<0)return;
        tracks??=search.Candidates.Select(c=>new FrameTrack(c)).ToArray();
        tracks[search.SelectedCandidateIndex].Seek(search.SuggestedFrame);
        InspectRoute();
    }

    private void RefreshAdviceMode()
    {
        bool unavailable=search.CollisionMap.HasApples||search.CollisionMap.HasVines||search.CollisionMap.JtoolPhysics||
            search.CollisionMap.Platforms.Count!=0||search.StartingVSpeed!=0;
        AdviceMode.IsEnabled=waypoint==null&&!unavailable;
        if(!unavailable && waypoint==null && autoPolicy.Guide==Guidance.FirstWall){
            AdviceNote.Text=T("Walls.FirstHelp");
            return;
        }
        AdviceNote.Text=T("Suggest."+(waypoint!=null?"Already":unavailable?"NotAvailable":
            autoPolicy.Guide==Guidance.Off?"No":autoPolicy.Guide==Guidance.Try?"HowTry":"How"));
    }
}
