using static Jump_Bruteforcer.UI.UiText;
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
        if(!automatic)PresentAdvice(null);
        if(!automatic&&(waypoint!=null||pickingVia))SetVia(null);
        autoMode = automatic;
        updatingPreset = true;
        try { SearchSetup.Apply(search, preset); }
        finally { updatingPreset = false; }
        RefreshSetup();
    }

    private void RefreshSetup(bool keepEdits = false)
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
        BudgetLabel.Text = budget == null ? T("Setup.Unlimited") :
            SearchSetup.Count(budget.Value) + (search.CollectEqualSolutions ? T("Setup.Primary") : T("Setup.States"));
        PhysicsLabel.Text = (search.UseJtoolPhysics ? "Jtool GMS" : T("Setup.Legacy")) +
            (search.UseFloat32 ? "  ·  Float32" : "  ·  Double");
        StrategyLabel.Text = SearchSetup.Summary(search);
        RefreshVia();
        if (autoMode) RefreshAutoSummary();
        Advice.Text = SearchSetup.Advice(search);
        AdvicePanel.Visibility = busy || Advice.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        NoRetry.IsChecked = !search.RetryPrecision && !search.RetryMultiState;
        UpdateOptionHints();
        StrategyNote.Text = search.CollisionMap.HasVines ? T("Strategy.Vines") :
            search.UseLayeredBfs ? T("Strategy.Layered") :
            search.CollectEqualSolutions ? T("Strategy.Many") :
            !search.CanAlignLaunch ? T("Strategy.AlignNeeds") :
            search.AllowNudge && search.SetupOnly ? T("Strategy.Approach") :
            T("Strategy.Scan");
        string limit = budget.HasValue ? T("Setup.Count", SearchSetup.Count(budget.Value)) : T("Setup.Unlimited");
        NoRetry.Content = T("Retry.Once") + (search.Tuning.SingleLimit == 0 || search.UseLayeredBfs
            ? T("Setup.Unlimited") : SearchSetup.Count(search.Tuning.SingleLimit) + T("Setup.States"));
        PrecisionRetry.Content = T("Retry.FineLimit", search.Tuning.Precision.Label, SearchSetup.Count(search.PrecisionBudget));
        MultiRetry.Content = T("Retry.MultiLimit", SearchSetup.Count(search.MultiStateBudget));
        string when = search.FirstLimit > 0 ? T("Retry.After", SearchSetup.Count(search.FirstLimit)) : T("Retry.Empty");
        RetryNote.Text = search.UseLayeredBfs ? T("Retry.NoLayered") :
            search.RetryMultiState ? T("Retry.Slots", when, search.Tuning.Slots) :
            search.RetryPrecision ? T("Retry.Total", when, limit) :
            SearchSetup.Cycling(search) ? T("Retry.Apple", limit) :
            T("Retry.Hint");
        string Step(StateGrid grid) => FormattableString.Invariant($"{1d / grid.Y:0.####} / {1d / grid.VY:0.####}");
        GridHint.Text = T("Params.Step", Step(search.Tuning.Primary)) +
            (search.RetryPrecision || search.RetryMultiState ? $"    →    {Step(search.RetryGrid)}" : "");
        if (keepEdits) RefreshParameterHints();
        else if (!autoMode) SyncParameters();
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
        if (autoMode) { SetAutoPolicy(new(Guide:Guidance.Suggest)); return; }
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
        if (open && mapA == null)
        {
            showPresets = true;
            RefreshWorkspace();
        }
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
        RoutePanel.Padding = compact ? new Thickness(16, 5, 16, 8) : new Thickness(16, 12, 16, 12);
        SetupPanel.Padding = compact ? new Thickness(16, 6, 16, 8) : new Thickness(16, 12, 16, 14);
        PresetBar.Margin = compact ? new Thickness(0, 5, 0, 6) : new Thickness(0, 10, 0, 10);
        SolutionPanel.Margin = ProgressPanel.Margin = compact ? new Thickness(16, 7, 16, 6) : new Thickness(16, 12, 16, 12);
    }

    private void ResultResized(object sender, SizeChangedEventArgs e) => LayoutResult();

    private void LayoutResult()
    {
        // Leave room for the action row even when there is no space for a full line of notation.
        bool compact = !expandedResult && SolutionPanel.ActualHeight < (search.Candidates.Count > 1 ? 145 : 90);
        bool link = compact && hasResults && SolutionPanel.ActualHeight >= 66;
        InspectButton.Visibility = CopyMacroButton.Visibility = ShowIf(hasResults && search.Candidates.Count > 0);
        SolutionText.Visibility = ShowIf(!compact && hasResults);
        SolutionHint.Visibility = !compact && !hasResults ? Visibility.Visible : Visibility.Collapsed;
        RoutePicker.Visibility = !compact && hasResults && search.Candidates.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        CompactResult.Visibility = link ? Visibility.Visible : Visibility.Collapsed;
        CompactResult.Content = search.Candidates.Count > 0 ? T("Result.ShowInputs") : T("Result.ShowDetails");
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

    private (SearchPhase Phase, int Visited)? progress;

    private void ShowProgress(SearchPhase phase, int visited)
    {
        progress = (phase, visited);
        PhaseLabel.Text = phase.Label(Current);
        PhaseLabel.ToolTip = PhaseLabel.Text;
        int? limit = autoMode ? autoPolicy.Total : SearchSetup.Budget(search);
        // Alternative runs have their own budgets. Do not show primary usage for them.
        bool bounded = limit.HasValue && !search.CollectEqualSolutions;
        BudgetTrack.Visibility = bounded ? Visibility.Visible : Visibility.Collapsed;
        BudgetUsed.Text = "";
        if (bounded)
        {
            BudgetFill.ScaleX = Math.Clamp((double)visited / limit!.Value, 0, 1);
            BudgetUsed.Text = T("Progress.Percent", BudgetFill.ScaleX);
        }
        if (autoMode) ProgressNote.Text = phase.Stage == "Sections"
            ? T("Progress.SectionNote")
            : T("Progress.Count", visited);
        else if (phase.Key == "Progress.Apple")
        {
            string note = limit.HasValue ? "" : T("Progress.NoLimit");
            if (!limit.HasValue && search.CollisionMap.HasVines) note += T("Progress.TryMaze");
            ProgressNote.Text = T("Progress.AppleNote") + note;
        }
        else if (search.FirstLimit > 0 && phase.Key == "Progress.AStar")
            ProgressNote.Text = T("Progress.First", SearchSetup.Count(search.FirstLimit));
        else if (bounded)
            ProgressNote.Text = T("Progress.Used", visited, limit);
        else if (search.CollectEqualSolutions)
            ProgressNote.Text = T("Progress.Other");
        else
            ProgressNote.Text = T("Progress.Until");
    }
}
