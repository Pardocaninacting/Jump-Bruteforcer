using System.Windows;
using System.Windows.Controls;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private bool autoMode = true;
    private AutoPolicy autoPolicy = new();
    private bool loadingAuto;
    private TextBox[] AutoFields => [AutoFirst, AutoCompact, AutoSwap, AutoWeighted, AutoFine];

    private void InitializeAuto()
    {
        foreach (var box in AutoFields) box.TextChanged += (_, _) => EditAutoLimits();
        AutoReplanLimit.TextChanged += (_, _) => EditAutoLimits();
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
        PhysicsLabel.Text = autoPolicy.FloatOnly ? "Float32 only" : autoPolicy.FloatFallback ? "Double → Float32 fallback" : "Double only";
        BudgetLabel.Text = SearchSetup.Count(autoPolicy.Total) + (autoPolicy.Replan
            ? " + " + SearchSetup.Count(autoPolicy.ReplanLimit) : " max");
        string? blocked = SectionRestriction();
        StrategyLabel.Text = $"Up to {(blocked == null ? 7 : 6)} passes  ·  " + (nudge ? "A/D for setup only" : "A/D off") +
            (align ? "  ·  Align Y" : "");
        AutoSectionsNote.Text = blocked ??
            "If a precision course is detected, try a Double route between platforms. Replay the full route from Start.";
        AutoScaleNotes();
    }

    // Room detection and full validation run on the worker, only after ordinary passes fail.
    private string? SectionRestriction()
    {
        var map = search.CollisionMap;
        if (autoPolicy.FloatOnly) return "Skipped. Sections needs Double. Choose fallback or Double only.";
        if (search.StartingVSpeed != 0) return "Skipped. Start on solid ground with zero vertical speed.";
        if (map.HasApples || map.HasVines || map.Platforms.Count > 0)
            return "Skipped on maps with apples, vines or one-way platforms.";
        if (mapA == null) return "For static rooms with precise landings. Start on solid ground and target a warp.";
        if (!map.onWarp(search.GoalX, search.GoalY)) return "Skipped. Place the goal on a warp to try Sections.";
        if ((uint)search.StartX >= Map.WIDTH || !(search.StartY >= 0 && search.StartY < Map.HEIGHT)
            || (map.GetCollisionTypes(search.StartX, search.StartY + 1, false) & CollisionType.Solid) == 0)
            return "Skipped. Start on solid ground to try Sections.";
        return null;
    }

    private void AutoScaleNotes()
    {
        AutoTotal.Text = SearchSetup.Count(autoPolicy.Total) + " max";
        AutoWeightLabel.Text = autoPolicy.FloatFallback ? "Precision" : "Double";
        AutoFineLabel.Text = autoPolicy.FloatOnly ? "Fine Float32" : "Fine Double";
        System.Windows.Automation.AutomationProperties.SetName(AutoFine, AutoFineLabel.Text + " state limit");
        string? reason = !autoPolicy.FloatFallback ? "Choose a Float32 mode for launch alignment and A/D." :
            search.CollisionMap.HasVines ? "Launch alignment and A/D are unavailable on vine maps." :
            search.StartingVSpeed != 0 ? "Set initial vertical speed to zero for alignment and A/D." :
            search.CollisionMap.HasApples ? "Setup nudges are unavailable on apple maps." : null;
        AutoNudge.IsEnabled = reason == null;
        AutoNudge.IsChecked = AutoNudge.IsEnabled && autoPolicy.SetupNudge;
        AutoNudge.ToolTip = reason ?? "Allow one-pixel A/D taps only to reach a detected launch column in step 04.";
        AutoPhysicsNote.Text = (autoPolicy.FloatOnly ? "All steps use Float32. " :
            autoPolicy.FloatFallback ? "Only step 04 uses Float32. " : "All steps use Double. ") +
            (reason ?? "Disable A/D if your game has no d-trick.");
        GuidePanel.SetTopic(AutoRefine, AutoRefine.SelectedIndex switch
        {
            1 => "replan", 2 => "fixed", 3 => "raw", _ => "shorten"
        });
        AutoRefineNote.Text = AutoRefine.SelectedIndex switch
        {
            1 => "Also search for shortcuts around long turns. This uses a separate state budget.",
            2 => "Reduce key changes and keep the frame count. The path can still change.",
            3 => "Keep the first solution with ordinary input simplification. Skip extra edits.",
            _ => search.CollisionMap.HasApples
                ? "Reduce key changes and frames. Keep valid apple start ticks."
                : "Reduce key changes, then try to save frames without adding actions."
        };
    }

    private void ShowAutoSettings()
    {
        ManualTabs.Visibility = autoMode ? Visibility.Collapsed : Visibility.Visible;
        AutoTitle.Visibility = AutoSettings.Visibility = autoMode ? Visibility.Visible : Visibility.Collapsed;
        bool tuning = !autoMode && TuningTab.IsChecked == true;
        SettingsScroll.Visibility = !autoMode && !tuning ? Visibility.Visible : Visibility.Collapsed;
        TuningScroll.Visibility = tuning ? Visibility.Visible : Visibility.Collapsed;
        ResetOptions.Content = tuning ? "Defaults" : "Reset";
        ResetOptions.ToolTip = autoMode ? "Restore Auto settings." :
            tuning ? "Restore numeric defaults." : "Restore Standard options.";
        if (autoMode)
        {
            LoadAutoLimits();
            RefreshAutoSummary();
        }
    }

    private void LoadAutoLimits()
    {
        loadingAuto = true;
        try
        {
            MarkError(null);
            var p = autoPolicy;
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
            MarkError(AutoReplanLimit, "Give replanning a positive state limit.");
            return;
        }
        var fields = AutoFields;
        int[] v = new int[5];
        long total = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            if (!SearchSetup.TryNumber(fields[i].Text, true, out v[i]) || v[i] <= 0)
            {
                MarkError(fields[i], "Each limit needs a positive state count.");
                return;
            }
            if ((total += v[i]) > int.MaxValue)
            {
                MarkError(fields[i], "Keep the combined limit under 2,147,483,648.");
                return;
            }
        }
        // Preserve the preference while a map or physics choice prevents A/D.
        bool nudge = AutoNudge.IsEnabled ? AutoNudge.IsChecked == true : autoPolicy.SetupNudge;
        var next = new AutoPolicy(v[0], v[1], v[2], v[3], v[4], AutoFloat.SelectedIndex != 1, nudge, AutoFloat.SelectedIndex == 2,
            AutoRefine.SelectedIndex != 3, AutoRefine.SelectedIndex is 0 or 1, replan, extra, AutoScreenTurns.IsChecked == true, AutoRepeat.IsChecked == true);
        if (autoPolicy == next) return;
        autoPolicy = next;
        if (hasResults) ClearResult();
        RefreshAutoSummary();
    }
}
