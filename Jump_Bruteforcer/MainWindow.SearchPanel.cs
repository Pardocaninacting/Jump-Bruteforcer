using Jump_Bruteforcer.UI;
using System.Windows;
using System.Windows.Controls;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private bool updatingPreset;
    private bool expandedResult;

    private void Preset_Checked(object sender, RoutedEventArgs e)
    {
        if (updatingPreset || busy) return;
        if (sender == AutoPreset)
        {
            ApplyPreset(SearchPreset.Standard, automatic: true);
            return;
        }
        ApplyPreset(sender == MazePreset ? SearchPreset.XaMaze :
            sender == FinePreset ? SearchPreset.Precision : SearchPreset.Standard);
    }

    private void ApplyPreset(SearchPreset preset, bool automatic = false)
    {
        autoMode = automatic;
        updatingPreset = true;
        try { SearchSetup.Apply(search, preset); }
        finally { updatingPreset = false; }
        RefreshSetup();
    }

    private void RefreshSetup()
    {
        if (updatingPreset) return;
        updatingPreset = true;
        try
        {
            var current = autoMode ? SearchPreset.Custom : SearchSetup.Current(search);
            AutoPreset.IsChecked = autoMode;
            StandardPreset.IsChecked = current == SearchPreset.Standard;
            FinePreset.IsChecked = current == SearchPreset.Precision;
            MazePreset.IsChecked = current == SearchPreset.XaMaze;
            MazePreset.Visibility = search.CollisionMap.HasVines ? Visibility.Visible : Visibility.Collapsed;
            CustomLabel.Visibility = !autoMode && current == SearchPreset.Custom ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { updatingPreset = false; }

        var budget = SearchSetup.Budget(search);
        BudgetLabel.Text = budget == null ? "No state limit" :
            SearchSetup.Count(budget.Value) + (search.CollectEqualSolutions ? " primary" : " states");
        PhysicsLabel.Text = (search.UseJtoolPhysics ? "Jtool GMS" : "Legacy") +
            (search.UseFloat32 ? "  ·  Float32" : "  ·  Double");
        StrategyLabel.Text = SearchSetup.Summary(search);
        if (autoMode) RefreshAutoSummary();
        Advice.Text = SearchSetup.Advice(search);
        AdvicePanel.Visibility = busy || Advice.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        NoRetry.IsChecked = !search.RetryPrecision && !search.RetryMultiState;
        UpdateOptionHints();
        StrategyNote.Text = search.CollisionMap.HasVines ? "Launch alignment is unavailable on vine maps." :
            search.UseLayeredBfs ? "Minimizing frames adds a search and disables alignment and retries." :
            search.CollectEqualSolutions ? "Extra routes take longer. Alignment and multi-state retry are off." :
            !search.CanAlignLaunch ? "Align Y requires Float32, zero initial speed and one A* route." :
            search.AllowNudge && search.SetupOnly ? "A/D is allowed only to reach the launch X." :
            "Align Y scans for a precise straight jump.";
        string limit = budget.HasValue ? $"{SearchSetup.Count(budget.Value)} states" : "No state limit";
        NoRetry.Content = "Single pass  ·  " + (search.Tuning.SingleLimit == 0 || search.UseLayeredBfs
            ? "No state limit" : SearchSetup.Count(search.Tuning.SingleLimit) + " states");
        PrecisionRetry.Content = $"Fine retry  ·  {search.Tuning.Precision.Label}  ·  {SearchSetup.Count(search.PrecisionBudget)} states";
        MultiRetry.Content = $"Multi-state retry  ·  {SearchSetup.Count(search.MultiStateBudget)} states";
        string when = search.FirstLimit > 0 ? $"after {SearchSetup.Count(search.FirstLimit)} states or exhaustion" : "on exhaustion";
        RetryNote.Text = search.UseLayeredBfs ? "Turn off Minimize frames to use a retry." :
            search.RetryMultiState ? $"Retry {when}. Up to {search.Tuning.Slots} states per key. May use several GB." :
            search.RetryPrecision ? $"Retry {when}. Both passes share {limit}." :
            SearchSetup.Cycling(search) ? $"A* can revisit a state at 30 apple ticks. {limit}." :
            "Edit the state limit, grid and weight in Parameters.";
        string Step(StateGrid grid) => FormattableString.Invariant($"{1d / grid.Y:0.####} / {1d / grid.VY:0.####}");
        GridHint.Text = $"Y / VY step    {Step(search.Tuning.Primary)}" +
            (search.RetryPrecision || search.RetryMultiState ? $"    →    {Step(search.RetryGrid)}" : "");
        if (!autoMode) SyncParameters();
    }

    private void NoRetry_Click(object sender, RoutedEventArgs e)
    {
        search.RetryPrecision = search.RetryMultiState = false;
    }

    private void UseSuggestedPreset_Click(object sender, RoutedEventArgs e)
    {
        ApplyPreset(SearchPreset.XaMaze);
        RunButton.Focus();
    }

    private void ResetOptions_Click(object sender, RoutedEventArgs e)
    {
        if (autoMode) { SetAutoPolicy(new()); return; }
        if (TuningTab.IsChecked == true)
        {
            search.Tuning = SearchTuning.Default;
            SyncParameters();
        }
        else ApplyPreset(SearchPreset.Standard);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings(sender == OpenSettings);

    private void ShowSettings(bool open)
    {
        if (open) ShowAutoSettings();
        else if (autoMode && invalidParameter != null) LoadAutoLimits();
        SettingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Sidebar.Visibility = open ? Visibility.Hidden : Visibility.Visible;
        if (open)
        {
            SettingsPanel.UpdateLayout();
            if (autoMode) AutoFloat.Focus();
            else if (TuningTab.IsChecked != true) GeneralTab.Focus();
            else if (lastParameter is { IsVisible: true, IsEnabled: true })
            {
                lastParameter.Focus();
                lastParameter.SelectAll();
            }
            else TuningTab.Focus();
        }
        else
        {
            if (invalidParameter != null) SyncParameters();
            OpenSettings.Focus();
        }
    }

    private void SidebarResized(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Height < 600;
        RoutePanel.Padding = compact ? new Thickness(18, 5, 18, 8) : new Thickness(18, 12, 18, 15);
        SetupPanel.Padding = compact ? new Thickness(18, 7, 18, 9) : new Thickness(18, 13, 18, 16);
        PresetBar.Margin = compact ? new Thickness(0, 5, 0, 6) : new Thickness(0, 10, 0, 10);
        SolutionPanel.Margin = ProgressPanel.Margin = compact ? new Thickness(18, 7, 18, 6) : new Thickness(18, 14, 18, 16);
    }

    private void ResultResized(object sender, SizeChangedEventArgs e) => LayoutResult();

    private void LayoutResult()
    {
        // Leave room for the action row even when there is no space for a full line of notation.
        bool compact = !expandedResult && SolutionPanel.ActualHeight < (search.Candidates.Count > 1 ? 145 : 90);
        bool link = compact && hasResults && SolutionPanel.ActualHeight >= 66;
        SolutionText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SolutionHint.Visibility = !compact && !hasResults ? Visibility.Visible : Visibility.Collapsed;
        RoutePicker.Visibility = !compact && hasResults && search.Candidates.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        CompactResult.Visibility = link ? Visibility.Visible : Visibility.Collapsed;
        CompactResult.Content = search.Candidates.Count > 0 ? "View route inputs" : "View search details";
    }

    private void ExpandResult_Click(object sender, RoutedEventArgs e) => ExpandSolution(!expandedResult);

    private void ExpandSolution(bool expand)
    {
        expandedResult = expand;
        RoutePanel.Visibility = SetupPanel.Visibility = SolutionHeading.Visibility =
            expand ? Visibility.Collapsed : Visibility.Visible;
        BackToSetup.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        ExpandResult.Visibility = !expand && hasResults ? Visibility.Visible : Visibility.Collapsed;
        LayoutResult();
    }

    private void ShowProgress(string phase, int visited)
    {
        PhaseLabel.Text = phase;
        PhaseLabel.ToolTip = phase;
        int? limit = autoMode ? autoPolicy.Total : SearchSetup.Budget(search);
        // Alternative runs have their own budgets. Do not show primary usage for them.
        bool bounded = limit.HasValue && !search.CollectEqualSolutions;
        BudgetTrack.Visibility = bounded ? Visibility.Visible : Visibility.Collapsed;
        BudgetUsed.Text = "";
        if (bounded)
        {
            BudgetFill.ScaleX = Math.Clamp((double)visited / limit!.Value, 0, 1);
            BudgetUsed.Text = $"{BudgetFill.ScaleX:P0} of budget";
        }
        if (autoMode) ProgressNote.Text = phase.Contains("Sections", StringComparison.Ordinal)
            ? "Linking platforms with the remaining budget. Shift+F5 stops the search."
            : $"{visited:N0} states across all passes. Stop with Shift+F5.";
        else if (phase == "A* · apple timing")
        {
            string note = limit.HasValue ? "" : " This phase has no state limit.";
            if (!limit.HasValue && search.CollisionMap.HasVines) note += " Cancel to try XA maze.";
            ProgressNote.Text = "Checking arrival times across 30 apple ticks." + note;
        }
        else if (search.FirstLimit > 0 && phase == "A* search")
            ProgressNote.Text = $"First pass. Retry after {SearchSetup.Count(search.FirstLimit)} states or when the queue is empty.";
        else if (bounded)
            ProgressNote.Text = $"{visited:N0} of {limit:N0} states used.";
        else if (search.CollectEqualSolutions)
            ProgressNote.Text = "The node count shows the current pass. Each additional route is checked separately.";
        else
            ProgressNote.Text = "The search continues until a route is found or the queue is empty.";
    }
}
