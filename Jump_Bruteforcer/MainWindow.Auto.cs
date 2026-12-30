using static Jump_Bruteforcer.UI.UiText;
using System.Windows;
using System.Windows.Controls;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private bool autoMode = true;
    private AutoPolicy autoPolicy = new(Guide:Guidance.Suggest);
    private bool loadingAuto;
    private TextBox[] AutoFields => [AutoFirst, AutoCompact, AutoSwap, AutoWeighted, AutoFine];

    private void InitializeAuto()
    {
        foreach (var box in AutoFields) box.TextChanged += (_, _) => EditAutoLimits();
        AutoReplanLimit.TextChanged += (_, _) => EditAutoLimits();
        AdviceMode.SelectionChanged += (_,_)=>EditAutoLimits();
        AutoFloat.SelectionChanged += (_, _) => EditAutoLimits();
        AutoNudge.Click += (_, _) => EditAutoLimits();
        AutoRepeat.Click += (_, _) => EditAutoLimits();
        AutoScreenTurns.Click += (_, _) => EditAutoLimits();
        AutoRefine.SelectionChanged += (_, _) => EditAutoLimits();
        LoadAutoLimits();
    }

    private void RefreshAutoSummary()
    {
        bool align = !search.CollisionMap.HasVines && search.StartingVSpeed == 0 && autoPolicy.FloatFallback;
        bool nudge = align && autoPolicy.SetupNudge && !search.CollisionMap.HasApples;
        PhysicsLabel.Text = autoPolicy.FloatOnly ? T("Auto.Float") : autoPolicy.FloatFallback ? T("Auto.PreferDouble") : T("Auto.Double");
        BudgetLabel.Text = SearchSetup.Count(autoPolicy.Total) + (autoPolicy.Replan
            ? " + " + SearchSetup.Count(autoPolicy.ReplanLimit) : T("Auto.Max"));
        string? blocked = SectionRestriction();
        bool retry = mapA != null && search.StartingVSpeed == 0 && !search.CollisionMap.HasVines &&
            !search.CollisionMap.HasApples && !search.CollisionMap.JtoolPhysics && search.CollisionMap.Platforms.Count == 0 &&
            (uint)search.StartX < Map.WIDTH && search.StartY >= 0 && search.StartY < Map.HEIGHT &&
            (search.CollisionMap.GetCollisionTypes(search.StartX, search.StartY + 1, false) & CollisionType.Solid) != 0;
        StrategyLabel.Text = T("Auto.Steps", (blocked == null ? 7 : 6) + (retry ? 1 : 0) + (retry?Math.Min(2,(int)autoPolicy.Guide):0)) + (nudge ? T("Auto.SetupOnly") : T("Auto.NoNudge")) +
            (align ? T("Auto.Align") : "");
        if(waypoint!=null)StrategyLabel.Text=T("Via.Plan");
        AutoSectionsNote.Text = waypoint!=null?T("Via.Note"):blocked ??
            T("Auto.SectionNote");
        RefreshAdviceMode();
        AutoScaleNotes();
    }

    // Room detection and full validation run on the worker, only after ordinary passes fail.
    private string? SectionRestriction()
    {
        var map = search.CollisionMap;
        if (autoPolicy.FloatOnly) return T("Auto.NeedDouble");
        if (search.StartingVSpeed != 0) return T("Auto.NeedRest");
        if (map.HasApples || map.HasVines || map.Platforms.Count > 0)
            return T("Auto.Unsupported");
        if (mapA == null) return T("Auto.Static");
        if (!map.onWarp(search.GoalX, search.GoalY)) return T("Auto.NeedWarp");
        if ((uint)search.StartX >= Map.WIDTH || !(search.StartY >= 0 && search.StartY < Map.HEIGHT)
            || (map.GetCollisionTypes(search.StartX, search.StartY + 1, false) & CollisionType.Solid) == 0)
            return T("Auto.NeedSolid");
        return null;
    }

    private void AutoScaleNotes()
    {
        AutoTotal.Text = SearchSetup.Count(autoPolicy.Total) + T("Auto.Max");
        AutoWeightLabel.Text = autoPolicy.FloatFallback ? T("Preset.Precision") : "Double";
        AutoFineLabel.Text = autoPolicy.FloatOnly ? T("Pass.FineFloat") : T("Auto.FineDouble");
        System.Windows.Automation.AutomationProperties.SetName(AutoFine, AutoFineLabel.Text + T("Auto.LimitSuffix"));
        string? reason = waypoint!=null?T("Via.Note"):!autoPolicy.FloatFallback ? T("Auto.NeedFloat") :
            search.CollisionMap.HasVines ? T("Auto.Vines") :
            search.StartingVSpeed != 0 ? T("Auto.Speed") :
            search.CollisionMap.HasApples ? T("Auto.Apples") : null;
        AutoNudge.IsEnabled = reason == null;
        AutoNudge.IsChecked = AutoNudge.IsEnabled && autoPolicy.SetupNudge;
        AutoNudge.ToolTip = reason ?? T("Auto.SetupTip");
        AutoPhysicsNote.Text = waypoint!=null?T("Via.Plan"):(autoPolicy.FloatOnly ? T("Auto.AllFloat") :
            autoPolicy.FloatFallback ? T("Auto.OneFloat") : T("Auto.AllDouble")) +
            (reason ?? T("Auto.NoDT"));
        GuidePanel.SetTopic(AutoRefine, AutoRefine.SelectedIndex switch
        {
            1 => "replan", 2 => "fixed", 3 => "raw", _ => "shorten"
        });
        AutoRefineNote.Text = AutoRefine.SelectedIndex switch
        {
            1 => T("Auto.ReplanNote"),
            2 => T("Auto.FixedNote"),
            3 => T("Auto.RawNote"),
            _ => search.CollisionMap.HasApples
                ? T("Auto.AppleNote")
                : T("Auto.ShortNote")
        };
    }

    private void ShowAutoSettings()
    {
        ManualTabs.Visibility = autoMode ? Visibility.Collapsed : Visibility.Visible;
        AutoTitle.Visibility = AutoSettings.Visibility = autoMode ? Visibility.Visible : Visibility.Collapsed;
        bool tuning = !autoMode && TuningTab.IsChecked == true;
        SettingsScroll.Visibility = !autoMode && !tuning ? Visibility.Visible : Visibility.Collapsed;
        TuningScroll.Visibility = tuning ? Visibility.Visible : Visibility.Collapsed;
        RefreshResetButton(tuning);
        if (autoMode)
        {
            LoadAutoLimits();
            RefreshAutoSummary();
        }
    }

    private void RefreshResetButton(bool tuning)
    {
        ResetOptions.Content = tuning ? T("Params.Defaults") : T("Setup.Reset");
        ResetOptions.ToolTip = autoMode ? T("Auto.ResetTip") :
            tuning ? T("Params.ResetAll") : T("Setup.ResetTip");
    }

    private void LoadAutoLimits()
    {
        loadingAuto = true;
        try
        {
            MarkError(null);
            var p = autoPolicy;
            AdviceMode.SelectedIndex = p.Guide switch { Guidance.Off => 0, Guidance.Try => 2, _ => 1 };
            AutoFloat.SelectedIndex = p.FloatOnly ? 2 : p.FloatFallback ? 0 : 1;
            AutoNudge.IsChecked = AutoNudge.IsEnabled && p.SetupNudge && p.FloatFallback;
            AutoRefine.SelectedIndex = !p.Refine ? 3 : !p.Shorten ? 2 : p.Replan ? 1 : 0;
            AutoReplanLimit.Text = SearchSetup.EditCount(p.ReplanLimit);
            AutoScreenTurns.IsChecked = p.ScreenTurns;
            AutoRepeat.IsChecked = p.Adaptive;
            AutoRepeat.Visibility = p.Shorten && p.Refine ? Visibility.Visible : Visibility.Collapsed;
            ReplanPanel.Visibility = p.Replan ? Visibility.Visible : Visibility.Collapsed;
            int[] counts = [p.First, p.Compact, p.Swap, p.Weighted, p.Fine];
            var boxes = AutoFields;
            for (int i = 0; i < boxes.Length; i++) boxes[i].Text = SearchSetup.EditCount(counts[i]);
        }
        finally { loadingAuto = false; }
    }

    private void SetAutoPolicy(AutoPolicy settings)
    {
        autoPolicy = settings;
        LoadAutoLimits();
        RefreshAutoSummary();
        if (hasResults) ClearResult();
    }

    private void EditAutoLimits()
    {
        if (!autoMode || loadingAuto) return;
        MarkError(null);
        bool replan = AutoRefine.SelectedIndex == 1;
        AutoRepeat.Visibility = AutoRefine.SelectedIndex is 0 or 1 ? Visibility.Visible : Visibility.Collapsed;
        ReplanPanel.Visibility = replan ? Visibility.Visible : Visibility.Collapsed;
        int extra = autoPolicy.ReplanLimit;
        if (replan && (!SearchSetup.TryNumber(AutoReplanLimit.Text, true, out extra) || extra <= 0))
        {
            MarkError(AutoReplanLimit, T("Error.Replan"));
            return;
        }
        var fields = AutoFields;
        int[] v = new int[5];
        long total = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            if (!SearchSetup.TryNumber(fields[i].Text, true, out v[i]) || v[i] <= 0)
            {
                MarkError(fields[i], T("Error.Count"));
                return;
            }
            if ((total += v[i]) > int.MaxValue)
            {
                MarkError(fields[i], T("Error.Sum"));
                return;
            }
        }
        // Preserve the preference while a map or physics choice prevents A/D.
        bool nudge = AutoNudge.IsEnabled ? AutoNudge.IsChecked == true : autoPolicy.SetupNudge;
        var next = new AutoPolicy(v[0], v[1], v[2], v[3], v[4], AutoFloat.SelectedIndex != 1, nudge, AutoFloat.SelectedIndex == 2,
            AutoRefine.SelectedIndex != 3, AutoRefine.SelectedIndex is 0 or 1, replan, extra, AutoScreenTurns.IsChecked == true, AutoRepeat.IsChecked == true,
            Guide: AdviceMode.SelectedIndex switch { 0 => Guidance.Off, 2 => Guidance.Try, _ => Guidance.Suggest });
        if (autoPolicy == next) return;
        autoPolicy = next;
        if (hasResults) ClearResult();
        RefreshAutoSummary();
    }
}
