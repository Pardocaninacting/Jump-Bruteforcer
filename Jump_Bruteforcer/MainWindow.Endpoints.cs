using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jump_Bruteforcer.UI;
using static Jump_Bruteforcer.UI.UiText;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    // Only the latest completed run owns the visible outputs. The editor
    // is free to move either endpoint for the next job.
    private sealed record CompletedRun(FloorAssist.Source Source, ImageSource Visits, ImageSource Heuristic);
    private CompletedRun? completed;
    private bool editingEndpoints, restoringEndpoints;

    private void RememberRun()
    {
        completed = new(new(search.StartX, search.StartY, (search.GoalX, search.GoalY)),
            VisualizeSearch.stateMap, VisualizeSearch.heuristicMap);
        tracks = null;
        ShowPrevious(false);
    }

    private void RefreshEndpoints()
    {
        if (busy || !hasResults || restoringEndpoints || completed == null) return;
        var p = completed.Source;
        // LostFocus bindings can contain a partial or invalid value. Never
        // rewrite that value or mistake it for an already submitted endpoint.
        bool Same(TextBox field, double coordinate) => field == StartYField
            ? double.TryParse(field.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double y) && y == coordinate
            : int.TryParse(field.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i == coordinate;
        bool changed = search.StartX != p.X || search.StartY != p.Y ||
            (search.GoalX, search.GoalY) != p.Goal ||
            !Same(StartXField, p.X) || !Same(StartYField, p.Y) ||
            !Same(GoalXField, p.Goal.X) || !Same(GoalYField, p.Goal.Y);
        if (changed != editingEndpoints)
        {
            ShowPrevious(changed);
            if (changed) SetStatus(PreviousSummary, "Accent");
            else SetStatus(() => T("Previous.Restored"), "StartColor");
        }
    }

    private string PreviousSummary()
    {
        if (completed == null) return T("Status.Ready");
        var p = completed.Source;
        return T("Previous.Origin", p.X, CoordinateText.Exact(p.Y), p.Goal.X, p.Goal.Y);
    }

    private void ShowPrevious(bool previous)
    {
        editingEndpoints = previous;
        RestoreEndpoints.Visibility = ShowIf(previous);
        if (WallOpen) RefreshWalls();
        SolutionHeading.Text = previous ? T("Previous.Title") : T("Result.Title");
        SolutionHeading.Foreground = (Brush)FindResource(previous ? "Accent" : "Ink");
        OriginalStart.Visibility = OriginalGoal.Visibility = ShowIf(previous);
        SolutionPath.Opacity = FrameDots.Opacity = previous ? .64 : 1;
        ImageHeatMap.Opacity = previous ? .55 : 1;
        if (previous && completed != null)
        {
            var p = completed.Source;
            Canvas.SetLeft(OriginalStart, p.X);
            Canvas.SetTop(OriginalStart, search.Physics.Store(p.Y));
            Canvas.SetLeft(OriginalGoal, p.Goal.X);
            Canvas.SetTop(OriginalGoal, p.Goal.Y);
            RestoreEndpoints.ToolTip = PreviousSummary() + Environment.NewLine + T("Previous.Help");
            SolutionHeading.ToolTip = PreviousSummary();
        }
        else SolutionHeading.ToolTip = null;
    }

    private void RestoreClick(object sender, RoutedEventArgs e) => RestoreLastEndpoints();

    private void RestoreLastEndpoints()
    {
        if (completed == null || !editingEndpoints || busy || !hasResults) return;
        if (selection != null) CancelSelection();
        var p = completed.Source;
        restoringEndpoints = true;
        try
        {
            (search.StartX, search.StartY) = (p.X, p.Y);
            (search.GoalX, search.GoalY) = p.Goal;
            foreach (var box in new[] { StartXField, StartYField, GoalXField, GoalYField })
                box.GetBindingExpression(TextBox.TextProperty)!.UpdateTarget();
        }
        finally { restoringEndpoints = false; }
        ShowPrevious(false);
        SetStatus(() => T("Previous.Restored"), "StartColor");
    }

    // Keep the last completed run until the worker actually publishes a
    // replacement. An aborted attempt must not replace its maps or timings.
    private Action? SuspendResult()
    {
        if (completed == null || !hasResults) return null;
        var previous = completed;
        string nodes = NodeCount.Text;
        var seconds = durationSeconds;
        var info = shownAdvice;
        var prefix = wallPreview;
        var route = wallRoute;
        int index = focus;
        bool open = WallOpen;
        bool expanded = expandedResult;
        bool edited = editingEndpoints;
        hasResults = false;
        ShowPrevious(false);
        ResetWalls();
        PresentAdvice(null);
        ViaInspect.Visibility = Visibility.Collapsed;
        Layers.Visibility = Visibility.Collapsed;
        ImageHeatMap.Source = null;
        SolutionPath.Visibility = FrameDots.Visibility = Visibility.Collapsed;
        return () =>
        {
            if (!ReferenceEquals(previous, completed)) return;
            hasResults = true;
            SolutionPath.Visibility = FrameDots.Visibility = Visibility.Visible;
            NodesAndTime(nodes, seconds);
            Layers.Visibility = Metrics.Visibility = Visibility.Visible;
            DisplayLayer();
            wallPreview = prefix;
            wallRoute = route;
            focus = index;
            WallBar.Visibility = ShowIf(open);
            RefreshMapTools();
            PresentAdvice(info);
            RefreshSolution();
            ExpandSolution(expanded);
            ShowPrevious(edited);
        };
    }

    private void NodesAndTime(string nodes, double? seconds)
    {
        NodeCount.Text = nodes;
        durationSeconds = seconds;
        Duration.Text = seconds.HasValue ? T("Status.Duration", seconds.Value) : "—";
    }

    private void DisplayLayer() =>
        ImageHeatMap.Source = VisitsView.IsChecked == true ? completed?.Visits :
            HeuristicView.IsChecked == true ? completed?.Heuristic : null;
}
