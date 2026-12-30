using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private bool showPresets;

    private static Visibility ShowIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // The launch screen, manual setup before batch import, and the loaded map
    // share one sidebar. All edits belong to the same search model.
    private void RefreshWorkspace()
    {
        bool loaded = mapA != null;
        StartOptions.Visibility = ShowIf(!loaded);
        SidePane.Visibility = ShowIf(loaded || showPresets || busy);
        DocumentTools.Visibility = ShowIf(loaded || Guide.Visibility == Visibility.Visible);
        RefreshBrand(WorkspaceRoot.ActualWidth);
        UpdateReadout();
        if (!busy) SolutionPanel.Visibility = ShowIf(loaded);
        MapTools.Visibility = AlignmentButton.Visibility = ShowIf(loaded);
        RunArea.Visibility = RunSettings.Visibility = ShowIf(loaded || busy);
        StatusBar.Visibility = ShowIf(loaded || busy || statusText != null);
        SetToolActive(StartOptions, showPresets && !loaded);
        SetToolActive(GuideButton, Guide.Visibility == Visibility.Visible);
        LayoutResult();
    }

    private void ToggleStartOptions(object sender, RoutedEventArgs e)
    {
        if (busy || mapA != null) return;
        if (SettingsPanel.Visibility == Visibility.Visible) ShowSettings(false);
        showPresets = !showPresets;
        RefreshWorkspace();
    }

    private void SetToolActive(Button button, bool selected)
    {
        if (selected)
        {
            button.Background = (Brush)FindResource("Inset");
            button.Foreground = (Brush)FindResource("Accent");
            button.BorderBrush = (Brush)FindResource("Outline");
        }
        else
        {
            button.ClearValue(BackgroundProperty);
            button.ClearValue(ForegroundProperty);
            button.ClearValue(BorderBrushProperty);
        }
    }

    private bool AnalysisOpen => AnalysisTools.Visibility == Visibility.Visible;

    private void ToggleAnalysis(object sender, RoutedEventArgs e)
    {
        if (busy || mapA == null) return;
        AnalysisTools.Visibility = ShowIf(!AnalysisOpen);
        if (!AnalysisOpen)
        {
            if (WallOpen) WallClose(sender, e);
            // Cancel an unfinished selection, but keep a pinned constraint visible.
            StopVia();
            return;
        }
        RefreshVia();
        if (ShowSuggestion) SelectWallTrail();
    }

    private void RefreshMapTools()
    {
        if (WallBar == null || WaypointStrip == null) return;
        WaypointStrip.Visibility = ShowIf(!WallOpen);
        SetToolActive(AnalysisButton, AnalysisOpen);
        AnalysisChevron.ScaleX = AnalysisOpen ? -1 : 1;
        SetToolActive(WallsButton, WallOpen);
        SetToolActive(ViaPick, pickingVia || waypoint != null);
    }

    private void ArrangeSpeedField(bool hasClock)
    {
        Grid.SetColumn(SpeedField, hasClock ? 0 : 1);
        Grid.SetColumnSpan(SpeedField, hasClock ? 2 : 1);
        Grid.SetRow(SpeedField, hasClock ? 1 : 0);
        SpeedLabel.Margin = hasClock ? new Thickness(0,0,0,4) : new Thickness(0,0,12,0);
    }

    // Reserve the toolbar height even for the two-line exact Y readout.
    // On narrow windows reuse the left of the status bar while hovering.
    private void MapToolbarResized(object sender, SizeChangedEventArgs e)
    {
        if (SmallReadout == null) return;
        var host = e.NewSize.Width < 344 ? SmallReadout : ReadoutArea;
        if (Probe.Parent != host)
        {
            ((Panel)Probe.Parent).Children.Remove(Probe);
            host.Children.Add(Probe);
        }
        LegendSlot.Visibility = ShowIf(e.NewSize.Width >= 160);
        UpdateReadout();
    }

    private void UpdateReadout()
    {
        bool hovering = Probe.Visibility == Visibility.Visible && mapA != null &&
            Guide.Visibility != Visibility.Visible && !busy;
        StatusLine.Visibility = ShowIf(!hovering || Probe.Parent != SmallReadout);
        SmallReadout.Visibility = ShowIf(hovering && Probe.Parent == SmallReadout);
        ClickLegend.Visibility = ShowIf(!hovering || Probe.Parent != ReadoutArea);
    }

    private static string? DroppedMap(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop) ||
            data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } paths) return null;
        return Path.GetExtension(paths[0]).ToLowerInvariant() is ".jmap" or ".cmap" or ".txt" ? paths[0] : null;
    }

    private bool CanImport => !busy && selection == null && panStart == null && startVia == null;

    private void MapFileOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        bool valid = CanImport && e.AllowedEffects.HasFlag(DragDropEffects.Copy) && DroppedMap(e.Data) != null;
        e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        DropFrame.Visibility = ShowIf(valid);
        e.Handled = true;
    }

    private void MapFileLeft(object sender, DragEventArgs e) => DropFrame.Visibility = Visibility.Collapsed;

    private void MapFileDropped(object sender, DragEventArgs e)
    {
        DropFrame.Visibility = Visibility.Collapsed;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (!CanImport || !e.AllowedEffects.HasFlag(DragDropEffects.Copy) || DroppedMap(e.Data) is not string file) return;
        e.Effects = DragDropEffects.Copy;
        ImportMap(file);
    }
}
