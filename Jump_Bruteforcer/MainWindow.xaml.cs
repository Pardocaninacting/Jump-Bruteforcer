using Jump_Bruteforcer.UI;
using Microsoft.Win32;
using Microsoft.WindowsAPICodePack.Dialogs;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Threading;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer;

public partial class MainWindow : Window
{
    private Search search;
    private ImageSource? mapA, mapB;
    private bool busy, hasResults;
    private FrameTrack[]? tracks;
    private readonly MapViewport viewport = new();
    private Point? panStart;
    private MapSelection? selection;
    private readonly record struct MapSelection(MouseButton Button, MapPick Raw, MapSnapResult Result)
    {
        public bool Start => Button == MouseButton.Left;
        public MapPick Pick => Result.Pick;
        public bool Invalid => Result.Unavailable || !Pick.ValidStart;
    }
    private CancellationTokenSource? running;

    public MainWindow()
    {
        InitializeComponent();
        Guide.Dismissed += (_, _) => CloseGuide();
        InitializeParameters();
        InitializeAuto();
        ApplePicker.ItemsSource = Enumerable.Range(0, AppleClock.Period + 2).Select(AppleClock.Label).ToArray();
        Closed += (_, _) => running?.Cancel();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        search = new Search((200, 200), (300, 300), new CollisionMap(new Dictionary<(int, int), CollisionType>(), null));
        search.PropertyChanged += SearchChanged;
        DataContextChanged += (_, _) => RefreshSetup();
        DataContext = search;
        foreach (var field in new[] { StartXField, StartYField, GoalXField, GoalYField, SpeedField })
            field.TextChanged += RouteEdited;
    }

    // An invalid edit cannot reach the numeric binding but still invalidates the old macro.
    private void RouteEdited(object sender, TextChangedEventArgs e)
    {
        if (!busy && hasResults && ((TextBox)sender).IsKeyboardFocused) ClearResult();
    }

    private void SetStatus(string message, string color = "Muted")
    {
        Status.Text = message;
        Status.ToolTip = message;
        Signal.Fill = (Brush)FindResource(color);
    }

    private void SearchChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Search.AppleStart)) UpdateMapImage();
        if (e.PropertyName == nameof(Search.PlayerPath)) UpdateFrameDots();
        if (e.PropertyName == nameof(Search.SelectedCandidateIndex) && hasResults && !busy)
        {
            SolutionText.ScrollToHome();
            CopyMacroButton.IsEnabled = search.Macro.Length > 0;
        }
        bool routeChanged = e.PropertyName is nameof(Search.StartX) or nameof(Search.StartY) or nameof(Search.GoalX)
            or nameof(Search.GoalY);
        bool settingsChanged = e.PropertyName is nameof(Search.Tuning) or nameof(Search.StartingVSpeed) or nameof(Search.DisableCactus)
            or nameof(Search.AllowNudge) or nameof(Search.SetupOnly) or nameof(Search.NudgePenalty) or nameof(Search.PreferConcise)
            or nameof(Search.CandidateCount) or nameof(Search.UseLayeredBfs)
            or nameof(Search.AlignLaunch) or nameof(Search.UseFloat32) or nameof(Search.RetryPrecision) or nameof(Search.RetryMultiState)
            or nameof(Search.AppleStart) or nameof(Search.UseJtoolPhysics);
        if (settingsChanged) RefreshSetup();
        else if (routeChanged && autoMode) RefreshAutoSummary();
        if (!busy && hasResults && (routeChanged || settingsChanged)) ClearResult();
    }

    private void UpdateOptionHints()
    {
        static string Hint(string description, params string?[] steps)
        {
            string missing = string.Join(Environment.NewLine, steps.Where(step => step != null));
            return missing.Length == 0 ? description : missing;
        }

        string? exitOptimalMode = search.UseLayeredBfs ? "Turn off Minimize frames." : null;
        LaunchAssist.ToolTip = Hint(
            "Scan for a precise straight jump here or after reaching a narrow passage.\n" +
            "Intermediate alignment needs cactus enabled. Some launch columns also need A/D.\n" +
            "The route includes all inputs from the original start.",
            search.CollisionMap.HasVines ? "Launch alignment is unavailable on maps with vines." : null,
            search.UseFloat32 ? null : "Turn on Float32 (Y, VY).",
            exitOptimalMode,
            search.CollectEqualSolutions ? "Turn off Collect alternative routes." : null,
            search.StartingVSpeed == 0 ? null : "Set Initial vertical speed to 0.");
        PrecisionRetry.ToolTip = Hint(
            $"Retry with a separate Y and VY grid. All primary passes share {SearchSetup.Count(search.PrecisionBudget)} states.",
            exitOptimalMode);
        MultiRetry.ToolTip = Hint(
            $"Retry after exhaustion or {SearchSetup.Count(search.FirstPassBudget)} states.\n" +
            $"Keep up to {search.Tuning.Slots} states per key near obstacles. {SearchSetup.Count(search.MultiStateBudget)} states total. May use several GB.",
            exitOptimalMode,
            search.CollectEqualSolutions ? "Turn off Collect alternative routes." : null);
        NudgeCost.ToolTip = Hint(
            "Setup only permits A/D while walking to a detected launch column.\nThe other choices allow A/D during the whole search at different costs.",
            search.AllowNudge ? null : "Turn on Allow A/D (d-trick).",
            exitOptimalMode);
    }

    private void ClearResult()
    {
        hasResults = false;
        GuidePanel.SetTopic(ResultHelp, "results");
        ExpandSolution(false);
        tracks = null;
        InspectButton.IsEnabled = false;
        search.Candidates.Clear();
        search.PlayerPath = new();
        search.Strat = search.Macro = "";
        NodeCount.Text = Duration.Text = "—";
        RoutePicker.Visibility = Visibility.Collapsed;
        CopyMacroButton.IsEnabled = VisitsView.IsEnabled = HeuristicView.IsEnabled = false;
        ImageHeatMap.Source = null;
        MapView.IsChecked = true;
        SetStatus("Ready to search", "GoalColor");
    }

    private void UpdateMapImage() =>
        ImageJMap.Source = mapB != null && AppleClock.IsB(search.InitialTick) ? mapB : mapA;

    private void ShowMap(Map map, string name)
    {
        CloseGuide(false);
        ClearResult();
        if (SettingsPanel.IsVisible) ShowSettings(false);
        FileName.Text = name;
        mapA = CollisionImage.ForDisplay(map.Bmp);
        mapB = map.AppleFrameB == null ? null : CollisionImage.ForDisplay(map.AppleFrameB);
        search.CollisionMap = map.CollisionMap;
        if (!map.HasJtoolObjects) search.UseJtoolPhysics = false;
        VineMode.Visibility = map.HasJtoolObjects ? Visibility.Visible : Visibility.Collapsed;
        AppleRow.Visibility = mapB == null ? Visibility.Collapsed : Visibility.Visible;
        UpdateMapImage();
        if (map.hasPlayerStart) (search.StartX, search.StartY) = map.PlayerStart;
        if (map.hasWarp) (search.GoalX, search.GoalY) = map.Warp;
        RefreshSetup();
        Welcome.Visibility = Visibility.Collapsed;
        MapHost.Visibility = ZoomTools.Visibility = Visibility.Visible;
        viewport.Fit();
        ApplyViewport();
        AlignmentButton.IsEnabled = RunButton.IsEnabled = true;
        if (!map.hasPlayerStart || !map.hasWarp)
            SetStatus("Check the start and goal before searching.");
    }

    private void ButtonSelectJMap_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { DefaultExt = ".jmap", Filter = "Map files|*.jmap;*.cmap;*.txt" };
        if (dialog.ShowDialog(this) != true) return;
        try { ShowMap(Parser.Parse(Path.GetExtension(dialog.FileName), File.ReadAllText(dialog.FileName)), dialog.SafeFileName); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cannot open map"); }
    }

    private bool ValidStart() =>
        !Validation.GetHasError(StartXField) && !Validation.GetHasError(StartYField)
        && (uint)search.StartX < Map.WIDTH && search.StartY >= 0 && search.StartY < Map.HEIGHT
        && Math.Round(search.EffectiveStartY) < Map.HEIGHT;

    private async void ButtonStartSearch_Click(object sender, RoutedEventArgs e)
    {
        if (busy || ImageJMap.Source == null || !ParametersValid()) return;
        // Keyboard shortcuts do not move focus, so commit the active coordinate first.
        if (Keyboard.FocusedElement is TextBox field &&
            (field == StartXField || field == StartYField || field == GoalXField || field == GoalYField))
            field.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (!ValidStart() || Validation.GetHasError(GoalXField) || Validation.GetHasError(GoalYField)
            || Validation.GetHasError(SpeedField) || !double.IsFinite(search.Physics.Store(search.StartingVSpeed)))
        {
            if (SettingsPanel.IsVisible) ShowSettings(false);
            SetStatus("Check the coordinates and initial speed. X ranges from 0 to 800 and Y from 0 to 608.", "ErrorColor");
            return;
        }
        using var request = new CancellationTokenSource();
        running = request;
        SetBusy(true);
        try
        {
            ClearResult();
            await SolveAsync(request.Token);
        }
        catch (OperationCanceledException) { SetStatus("Search canceled", "Muted"); }
        catch (Exception ex) { SetStatus(ex.Message, "ErrorColor"); }
        finally { running = null; SetBusy(false); }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        if (value)
        {
            CloseGuide(false);
            if (SettingsPanel.IsVisible) ShowSettings(false);
            ExpandSolution(false);
            ShowProgress("Preparing map", 0);
        }
        Toolbar.IsEnabled = MapColumn.IsEnabled = RoutePanel.IsEnabled = !value;
        SearchHelp.IsEnabled = OpenSettings.IsEnabled = Presets.IsEnabled = !value;
        CancelSearch.Visibility = ProgressPanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        RunButton.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        // LayoutResult needs the available height when the worker returns, even during progress.
        SolutionPanel.Visibility = value ? Visibility.Hidden : Visibility.Visible;
        CancelSearch.IsEnabled = value;
        CancelSearch.Content = "Cancel search";
        RefreshSetup();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        CancelSearch.IsEnabled = false;
        CancelSearch.Content = "Canceling…";
        SetStatus("Canceling…", "Accent");
        running?.Cancel();
    }

    private async Task<bool> SolveAsync(CancellationToken token, string prefix = "")
    {
        var monitor = new SearchMonitor(token);
        var elapsed = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        void RefreshProgress()
        {
            if (token.IsCancellationRequested) return;
            SetStatus($"{prefix}{monitor.Phase} · {FileName.Text}", "Accent");
            ShowProgress(monitor.Phase, monitor.Visited);
            NodeCount.Text = monitor.Visited.ToString("N0");
            Duration.Text = $"{elapsed.Elapsed.TotalSeconds:0.00} s";
        }
        timer.Tick += (_, _) => RefreshProgress();
        RefreshProgress();
        timer.Start();
        Search result;
        try
        {
            result = await SearchJob.RunAsync(search, monitor, autoMode ? autoPolicy : null);
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            timer.Stop();
            Duration.Text = $"{elapsed.Elapsed.TotalSeconds:0.00} s";
        }
        search.PropertyChanged -= SearchChanged;
        search = result;
        search.PropertyChanged += SearchChanged;
        DataContext = search;
        hasResults = true;
        ExpandSolution(false);
        UpdateFrameDots();
        NodeCount.Text = long.TryParse(search.NodesVisited, out var count) ? count.ToString("N0") : search.NodesVisited;
        VisitsView.IsEnabled = HeuristicView.IsEnabled = true;
        VisitsView.IsChecked = true;
        SolutionText.ScrollToHome();
        string mode = search.UseFloat32 ? " · float32" : "";
        if (search.CollisionMap.JtoolPhysics) mode += " · Jtool GMS physics";
        if (autoMode) mode = $" · Auto · {search.AutoStage} · {search.Physics}";
        else if (search.Retried) mode += search.RetryMultiState ? " · multi-state retry" : $" · {search.RetryGrid.Label} retry";
        if (search.LaunchY is double height)
            mode += $" · aligned at F{search.LaunchFrames} · X {search.LaunchX} · Y {CoordinateText.Exact(height)}";
        GuidePanel.SetTopic(ResultHelp, search.Candidates.Count == 0 ? "failure" : "results");
        if (search.Candidates.Count == 0)
        {
            if (autoMode)
            {
                SetStatus(search.AutoIncomplete ? "Auto search incomplete. See the pass log in Solution." :
                    search.AutoVisited == 0 ? "No path in the distance map. Check the endpoints." : "No route found in the tested grids.", "ErrorColor");
                return false;
            }
            search.Strat = SearchSetup.FailureDetails(search);
            string reason = search.BudgetReached ? "State limit reached · search incomplete"
                : search.Retried ? "Both A* passes exhausted" : "No route found. Check the endpoints or adjust the search options.";
            if (search.MissedLaunchColumn) reason += " · Try Allow A/D if supported by your game.";
            SetStatus(reason + mode, "ErrorColor");
            return false;
        }
        InspectButton.IsEnabled = true;
        CopyMacroButton.IsEnabled = search.Macro.Length > 0;
        if (Sidebar.ActualHeight < 570 && string.IsNullOrEmpty(prefix)) ExpandSolution(true);
        SetStatus((search.Candidates.Count == 1 ? "Route found" : $"{search.Candidates.Count} routes found") + mode, "GoalColor");
        return true;
    }

    private async void BruteforceProjectButton_Click(object sender, RoutedEventArgs e)
    {
        if (busy || !ParametersValid()) return;
        using var dialog = new CommonOpenFileDialog { IsFolderPicker = true, Multiselect = true };
        if (dialog.ShowDialog() != CommonFileDialogResult.Ok) return;
        var rooms = dialog.FileNames.ToArray();
        string output = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jump Bruteforcer macros");
        await SolveRoomsAsync(rooms, output);
    }

    private async Task SolveRoomsAsync(string[] rooms, string output)
    {
        var batch = new BatchExport(output);
        int saved = 0;
        using var request = new CancellationTokenSource();
        running = request;
        SetBusy(true);
        try
        {
            for (int i = 0; i < rooms.Length; i++)
            {
                string room = rooms[i];
                string prefix = $"Room {i + 1}/{rooms.Length} · ";
                SetStatus(prefix + Path.GetFileName(room), "Accent");
                await Dispatcher.Yield(DispatcherPriority.Background);
                request.Token.ThrowIfCancellationRequested();
                try
                {
                    var file = Path.Join(room, "instances.txt");
                    var map = Parser.Parse(".txt", File.ReadAllText(file));
                    if (!map.hasPlayerStart || !map.hasWarp) continue;
                    string name = Path.GetFileName(room);
                    ShowMap(map, Path.Join(name, "instances.txt"));
                    if (!ValidStart() || !await SolveAsync(request.Token, prefix)) continue;
                    request.Token.ThrowIfCancellationRequested();
                    SetBusy(false);
                    batch.Save(name, search.Macro, ExportImage);
                    saved++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Path.GetFileName(room)); }
                finally { SetBusy(true); }
            }
            SetStatus($"Exported {saved} of {rooms.Length} rooms" + (saved > 0 ? $" to {batch.Folder}" : ""),
                saved == rooms.Length ? "GoalColor" : "Muted");
        }
        catch (OperationCanceledException)
        {
            SetStatus($"Batch canceled · {saved} of {rooms.Length} rooms exported" + (saved > 0 ? $" to {batch.Folder}" : ""));
        }
        finally { running = null; SetBusy(false); }
    }

    private void ExportImage(Stream stream)
    {
        WorkspaceRoot.UpdateLayout();
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
            context.DrawRectangle(new VisualBrush(WorkspaceRoot), null, new Rect(WorkspaceRoot.RenderSize));
        var bitmap = new RenderTargetBitmap((int)WorkspaceRoot.ActualWidth, (int)WorkspaceRoot.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(stream);
    }

    private void Inspect_Click(object sender, RoutedEventArgs e) => InspectRoute();

    private void InspectRoute(Point? cursor = null)
    {
        if (busy || search.SelectedCandidateIndex < 0 || !hasResults) return;
        if (search.Candidates.Any(c => c.Inputs.Length + 1 != c.Points.Count))
        {
            SetStatus("Cannot inspect an incomplete replay. Run the search again.", "ErrorColor");
            return;
        }
        tracks ??= search.Candidates.Select(candidate => new FrameTrack(candidate)).ToArray();
        if (cursor is Point location)
        {
            var track = tracks[search.SelectedCandidateIndex];
            track.Seek(track.NearestFrame(track.Points, location));
        }
        var inspector = new FrameInspector(tracks, search.SelectedCandidateIndex, FileName.Text, mapA, mapB)
        {
            Owner = this
        };
        inspector.ShowDialog();
        search.SelectedCandidateIndex = inspector.SelectedTrack;
    }

    private void OpenAlignment_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidStart())
        {
            SetStatus("Enter a valid start position for alignment.", "ErrorColor");
            return;
        }
        new Precision.AlignmentWindow(search.CollisionMap, search.StartX, search.StartY) { Owner = this }.ShowDialog();
    }

    private void Layer_Checked(object sender, RoutedEventArgs e)
    {
        if (ImageHeatMap == null) return;
        ImageHeatMap.Source = sender == VisitsView ? VisualizeSearch.stateMap :
            sender == HeuristicView ? VisualizeSearch.heuristicMap : null;
    }

    private void UpdateFrameDots()
    {
        FrameDots.Data = null;
        if (viewport.Scale < 4 || search.PlayerPath.Count == 0) return;
        double unit = 1 / viewport.Scale;
        var dots = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var context = dots.Open())
        {
            double r = 2.5 * unit;
            foreach (Point p in search.PlayerPath)
            {
                context.BeginFigure(new Point(p.X - r, p.Y - r), true, true);
                context.LineTo(new Point(p.X + r, p.Y - r), true, false);
                context.LineTo(new Point(p.X + r, p.Y + r), true, false);
                context.LineTo(new Point(p.X - r, p.Y + r), true, false);
            }
        }
        dots.Freeze();
        FrameDots.StrokeThickness = unit;
        FrameDots.Data = dots;
    }

    private void ApplyTransform()
    {
        MapLayers.RenderTransform = new MatrixTransform(viewport.Transform);
        MoveSelection(Mouse.GetPosition(MapHost));
    }

    private void MapToolbarResized(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 790;
        Grid.SetColumn(ZoomTools, narrow ? 0 : 1);
        ZoomTools.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Grid.SetRow(ReadoutArea, narrow ? 1 : 0);
        Grid.SetColumnSpan(ReadoutArea, narrow ? 3 : 1);
        ReadoutArea.Margin = narrow ? new Thickness(0, 6, 0, 0) : default;
    }

    private void ApplyViewport()
    {
        ApplyTransform();
        double unit = 1 / viewport.Scale;
        UpdateFrameDots();
        SolutionPath.StrokeThickness = 2 * unit;
        StartCircle.RadiusX = StartCircle.RadiusY = 6 * unit;
        StartMarker.StrokeThickness = 1.5 * unit;
        PreviewStartCircle.RadiusX = PreviewStartCircle.RadiusY = 6 * unit;
        PreviewStartMarker.StrokeThickness = 1.5 * unit;
        GoalMarker.RenderTransform = new ScaleTransform(unit, unit);
        PreviewGoalMarker.RenderTransform = new ScaleTransform(unit, unit);
        ScaleLabel.Text = $"{viewport.Scale * 100:0}%";
        ZoomOut.IsEnabled = FitMap.IsEnabled = !viewport.IsFit;
        ZoomIn.IsEnabled = viewport.CanZoomIn;
    }

    private void MapResized(object sender, SizeChangedEventArgs e)
    {
        viewport.Resize(e.NewSize);
        ApplyViewport();
    }

    private void Zoom_Click(object sender, RoutedEventArgs e)
    {
        viewport.Zoom(viewport.Center, sender == ZoomIn);
        ApplyViewport();
    }

    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        viewport.Fit();
        ApplyViewport();
    }

    private void MapWheel(object sender, MouseWheelEventArgs e)
    {
        viewport.Zoom(e.GetPosition(MapHost), e.Delta > 0);
        ApplyViewport();
        e.Handled = true;
    }

    private MapSelection CreateSelection(MouseButton button, MapPick raw)
    {
        var snap = button == MouseButton.Right
            ? MapSnap.Goal(search.CollisionMap, raw, SnapGoal.IsChecked == true, search.InitialTick)
            : MapSnap.Start(search.CollisionMap, raw, SnapToFree.IsChecked == true, search.Physics, search.InitialTick);
        return new(button, raw, snap);
    }

    private void MapDown(object sender, MouseButtonEventArgs e)
    {
        Point cursor = e.GetPosition(MapHost);
        if (panStart != null || selection != null) return;
        if (e.ChangedButton == MouseButton.Middle ||
            (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            if (!viewport.IsFit && MapHost.CaptureMouse())
            {
                panStart = cursor;
                MapHost.Cursor = Cursors.ScrollAll;
            }
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (!viewport.Pick(cursor).HasValue) return;
            e.Handled = true;
            InspectRoute(viewport.ToMap(cursor) - new Vector(.5, .5));
            return;
        }
        if (e.ChangedButton is MouseButton.Left or MouseButton.Right)
            e.Handled = BeginSelection(e.ChangedButton, cursor);
    }

    internal bool BeginSelection(MouseButton button, Point cursor)
    {
        if (viewport.Pick(cursor) is not MapPick pick || !MapHost.CaptureMouse()) return false;
        Keyboard.Focus(MapHost);
        selection = CreateSelection(button, pick);
        UpdateSelectionPreview();
        UpdateProbe(cursor);
        return true;
    }

    private void MapUp(object sender, MouseButtonEventArgs e)
    {
        if (panStart != null)
        {
            if (MapHost.IsMouseCaptured) MapHost.ReleaseMouseCapture();
            e.Handled = true;
            return;
        }
        e.Handled = FinishSelection(e.ChangedButton, e.GetPosition(MapHost));
    }

    internal bool FinishSelection(MouseButton button, Point cursor)
    {
        if (selection is not MapSelection drag || drag.Button != button) return false;
        CancelSelection();
        // A release may arrive without a final move, or after zooming during capture.
        if (!new Rect(MapHost.RenderSize).Contains(cursor) || viewport.Pick(cursor) is not MapPick raw) return true;
        if (raw != drag.Raw) drag = CreateSelection(button, raw);
        string name = drag.Start ? "Start" : "Goal";
        if (drag.Invalid)
        {
            SetStatus(drag.Result.Unavailable
                ? $"No valid point within {MapSnap.Radius} px. {name} unchanged."
                : "Outside the map. Start unchanged.", "ErrorColor");
            return true;
        }

        var pick = drag.Pick;
        if (drag.Start)
        {
            if (search.StartX != pick.X || search.StartY != pick.StartY)
                (search.StartX, search.StartY) = (pick.X, pick.StartY);
        }
        else if (search.GoalX != pick.X || search.GoalY != pick.GoalRow)
            (search.GoalX, search.GoalY) = (pick.X, pick.GoalRow);

        string action = drag.Result.Snapped ? "snapped" : "set";
        SetStatus($"{name} {action} to X {pick.X}, Y {CoordinateText.Exact(pick.StartY)}", drag.Start ? "StartColor" : "GoalColor");
        UpdateProbe(cursor);
        return true;
    }

    private void CancelSelection()
    {
        selection = null;
        HideSelectionPreview();
        if (MapHost.IsMouseCaptured) MapHost.ReleaseMouseCapture();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (GuideShortcut(e))
        {
            e.Handled = true;
            return;
        }
        var modifiers = Keyboard.Modifiers;
        if ((e.Key == Key.F5 && modifiers == ModifierKeys.None) ||
            (e.Key == Key.Enter && modifiers == ModifierKeys.Control))
        {
            e.Handled = true;
            if (!e.IsRepeat && !busy && selection == null) ButtonStartSearch_Click(sender, e);
            return;
        }
        if (e.Key == Key.F5 && modifiers == ModifierKeys.Shift && busy)
        {
            e.Handled = true;
            if (!e.IsRepeat && CancelSearch.IsEnabled) Cancel_Click(sender, e);
            return;
        }
        if (e.Key == Key.OemComma && modifiers == ModifierKeys.Control && !busy)
        {
            e.Handled = true;
            if (!e.IsRepeat)
            {
                if (expandedResult) ExpandSolution(false);
                ShowSettings(!SettingsPanel.IsVisible);
            }
            return;
        }
        if (e.Key != Key.Escape) return;
        if (selection != null)
        {
            CancelSelection();
            UpdateProbe(Mouse.GetPosition(MapHost));
        }
        else if (SettingsPanel.IsVisible && !NudgeCost.IsDropDownOpen && !Slots.IsDropDownOpen && !AutoFloat.IsDropDownOpen &&
            !AutoRefine.IsDropDownOpen) ShowSettings(false);
        else if (expandedResult && !RoutePicker.IsDropDownOpen) ExpandSolution(false);
        else return;
        e.Handled = true;
    }

    private void EndMapInteraction(object sender, MouseEventArgs e)
    {
        panStart = null;
        selection = null;
        MapHost.Cursor = null;
        HideSelectionPreview();
        UpdateProbe(e.GetPosition(MapHost));
    }

    private void MapMove(object sender, MouseEventArgs e)
    {
        var cursor = e.GetPosition(MapHost);
        if (panStart is Point start)
        {
            viewport.Pan(cursor - start);
            panStart = cursor;
            ApplyTransform();
        }
        else MoveSelection(cursor);
    }

    internal void MoveSelection(Point cursor)
    {
        if (selection is MapSelection drag)
        {
            if (new Rect(MapHost.RenderSize).Contains(cursor) && viewport.Pick(cursor) is MapPick pick)
            {
                selection = CreateSelection(drag.Button, pick);
                UpdateSelectionPreview();
            }
            else HideSelectionPreview();
        }
        UpdateProbe(cursor);
    }

    private void MapLeave(object sender, MouseEventArgs e) => MoveSelection(e.GetPosition(MapHost));

    private void SnapOption_Click(object sender, RoutedEventArgs e) => MoveSelection(Mouse.GetPosition(MapHost));

    private void HideSelectionPreview()
    {
        SnapGuide.Visibility = PreviewStartMarker.Visibility = PreviewGoalMarker.Visibility = Visibility.Collapsed;
    }

    private void UpdateSelectionPreview()
    {
        if (selection is not MapSelection drag) return;
        if (drag.Invalid)
        {
            HideSelectionPreview();
            return;
        }
        bool start = drag.Start;
        PreviewStartMarker.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
        PreviewGoalMarker.Visibility = start ? Visibility.Collapsed : Visibility.Visible;
        if (start) PreviewStartCircle.Center = new Point(drag.Pick.X, drag.Pick.StartY);
        else
        {
            Canvas.SetLeft(PreviewGoalMarker, drag.Pick.X);
            Canvas.SetTop(PreviewGoalMarker, drag.Pick.GoalRow);
        }

        // Stop the guide at the marker so the selected pixel stays visible at high zoom.
        var from = new Point(drag.Raw.X, start ? drag.Raw.StartY : drag.Raw.GoalRow);
        var delta = new Point(drag.Pick.X, drag.Pick.StartY) - from;
        double length = delta.Length * viewport.Scale;
        SnapGuide.Visibility = drag.Result.Snapped && length > 12 ? Visibility.Visible : Visibility.Collapsed;
        if (SnapGuide.Visibility == Visibility.Visible)
        {
            Point end = from + delta * (1 - 9 / length);
            SnapGuide.StrokeThickness = 1.5 / viewport.Scale;
            (SnapGuide.X1, SnapGuide.Y1, SnapGuide.X2, SnapGuide.Y2) = (from.X, from.Y, end.X, end.Y);
        }
    }

    private void UpdateProbe(Point cursor)
    {
        var hit = viewport.Pick(cursor);
        bool visible = (MapHost.IsMouseOver || selection != null) && hit.HasValue &&
                       new Rect(MapHost.RenderSize).Contains(cursor);
        Probe.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ClickLegend.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (!visible || hit is not MapPick raw) return;

        var pick = selection?.Pick ?? new MapPick(raw.X, search.Physics.Store(raw.StartY));
        bool goal = selection?.Button == MouseButton.Right;
        bool invalid = selection?.Invalid ?? !pick.ValidStart;
        var kind = goal ? GoalKind(pick.X, pick.GoalRow) : CollisionAt(pick.X, pick.StartRow);
        string kindLabel = goal ? GoalDescription(pick.X, pick.GoalRow) : KindName(kind);
        PixelLabel.Text = $"X {pick.X}  XA {CoordinateText.XAlign(pick.X)}  Y {CoordinateText.Exact(pick.StartY)}";
        CellLabel.Text = invalid ? (pick.ValidStart ? "No match" : "Outside")
            : selection?.Result.Snapped == true ? "Snapped" : kindLabel;
        CellLabel.Foreground = (Brush)FindResource(invalid ? "ErrorColor" : kind switch
        {
            CollisionType.Killer => "ErrorColor", CollisionType.None => goal ? "GoalColor" : "StartColor",
            CollisionType.Solid => "Muted", _ => "Direction"
        });

        if (selection != null)
        {
            int row = goal ? raw.GoalRow : raw.StartRow;
            string sourceKind = row >= Map.HEIGHT ? "Outside" : KindName(CollisionAt(raw.X, row));
            StartRowLabel.Text = $"Cursor {raw.X},{row} · {sourceKind}";
            string label = goal ? "Goal" : "Start";
            GoalRowLabel.Text = invalid ? $"{label} unchanged" :
                $"{label} {(goal ? pick.GoalRow : pick.StartRow)} · {kindLabel}";
            GoalRowLabel.Foreground = (Brush)FindResource(invalid ? "ErrorColor" : goal ? "GoalColor" : "StartColor");
        }
        else
        {
            StartRowLabel.Text = $"Start {pick.StartRow} · {(pick.ValidStart ? KindName(kind) : "Outside")}";
            GoalRowLabel.Text = $"Goal {raw.GoalRow} · {GoalDescription(raw.X, raw.GoalRow)}";
            GoalRowLabel.Foreground = (Brush)FindResource("GoalColor");
        }
        Probe.ToolTip = $"Cursor  X {raw.X}  XA {CoordinateText.XAlign(raw.X)}  Y {CoordinateText.Exact(raw.StartY)}\n{StartRowLabel.Text}    {GoalRowLabel.Text}";
    }

    private CollisionType CollisionAt(int x, int row) =>
        search.CollisionMap.GetHighestPriorityCollisionType(x, row, false, search.InitialTick);

    private CollisionType GoalKind(int x, int row) =>
        (CollisionType)CollisionMap.UnsetAllBitsExceptMSB((int)search.CollisionMap.GoalCollisions(x, row, search.InitialTick));

    private string GoalDescription(int x, int row)
    {
        var kind = GoalKind(x, row);
        var map = search.CollisionMap;
        if (kind == CollisionType.None && map.HasApples && search.InitialTick < AppleClock.Period)
        {
            if (map.GetCollisionTypes(x, row, false, 0) != CollisionType.None) return "Free in B";
            if (map.GetCollisionTypes(x, row, false, AppleClock.Hold) != CollisionType.None) return "Free in A";
        }
        return KindName(kind);
    }

    private static string KindName(CollisionType kind) => kind == CollisionType.None ? "Free" : kind.ToString();

    private void CopyMacroButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(search.Macro);
            SetStatus("Macro copied", "GoalColor");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetStatus("The clipboard is busy. Try again.", "ErrorColor");
        }
    }
}
