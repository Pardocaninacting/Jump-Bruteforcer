using static Jump_Bruteforcer.UI.UiText;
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
        ApplePicker.ItemsSource = Enumerable.Range(0, AppleClock.Period + 2).Select(i => new ComboBoxItem { Content = Tick(i, Current) }).ToArray();
        UiText.Instance.Changed += RefreshLanguage;
        Closed += (_, _) =>
        {
            UiText.Instance.Changed -= RefreshLanguage;
            running?.Cancel();
        };
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        search = new Search((200, 200), (300, 300), new CollisionMap(new Dictionary<(int, int), CollisionType>(), null));
        search.PropertyChanged += SearchChanged;
        DataContextChanged += (_, _) => RefreshSetup();
        DataContext = search;
        foreach (var field in new[] { StartXField, StartYField, GoalXField, GoalYField, SpeedField })
            field.TextChanged += RouteEdited;
        RefreshWorkspace();
    }

    // An unfinished edit may not have reached the binding source yet.
    private void RouteEdited(object sender, TextChangedEventArgs e)
    {
        if (sender != SpeedField) RefreshEndpoints();
        else if (!busy && hasResults && SpeedField.IsKeyboardFocused) ClearResult();
    }

    private Func<string>? statusText;
    private double? durationSeconds;

    private void Toolbar_SizeChanged(object sender, SizeChangedEventArgs e) => RefreshBrand(e.NewSize.Width);

    private void RefreshBrand(double width) =>
        HeaderBrand.Wordmark.Visibility = ShowIf(width >= 1070 || DocumentTools.Visibility != Visibility.Visible);

    private void RefreshLanguage()
    {
        foreach (int tick in new[] { AppleClock.FixedA, AppleClock.FixedB })
            ((ComboBoxItem)ApplePicker.Items[tick]).Content = Tick(tick, Current);
        RefreshSetup(keepEdits: true);
        RefreshResetButton(!autoMode && TuningTab.IsChecked == true);
        if (invalidParameter != null)
        {
            if (autoMode) EditAutoLimits();
            else EditParameters();
        }
        if (busy && progress is { } p)
        {
            ShowProgress(p.Phase, p.Visited);
            CancelSearch.Content = CancelSearch.IsEnabled ? T("Search.Cancel") : T("Status.Canceling");
        }
        if (statusText != null)
        {
            Status.Text = statusText();
            Status.ToolTip = Status.Text;
        }
        if (durationSeconds.HasValue) Duration.Text = T("Status.Duration", durationSeconds);
        if (Probe.IsVisible) UpdateProbe(Mouse.GetPosition(MapHost));
        if (hasResults) RefreshSolution();
        ShowPrevious(editingEndpoints);
        RefreshWalls();
        LayoutResult();
    }

    private void RefreshSolution() => SolutionText.Text = search.DisplayStrategy(Current);

    private void SetStatus(Func<string> message, string color = "Muted")
    {
        statusText = message;
        Status.Text = message();
        Status.ToolTip = Status.Text;
        StatusBar.Visibility = Visibility.Visible;
        Signal.Fill = (Brush)FindResource(color);
    }

    private void SearchChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Search.AppleStart)) UpdateMapImage();
        if (e.PropertyName == nameof(Search.PlayerPath)) UpdateFrameDots();
        if (e.PropertyName == nameof(Search.SelectedCandidateIndex) && hasResults && !busy)
        {
            SelectWallTrail();
            RefreshSolution();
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
        if (routeChanged) RefreshEndpoints();
        if (!busy && hasResults && settingsChanged) ClearResult();
    }

    private void UpdateOptionHints()
    {
        static string Hint(string description, params string?[] steps)
        {
            string missing = string.Join(Environment.NewLine, steps.Where(step => step != null));
            return missing.Length == 0 ? description : missing;
        }

        string? exitOptimalMode = search.UseLayeredBfs ? T("Hint.NoLayered") : null;
        LaunchAssist.ToolTip = Hint(
            T("Hint.Scan") +
            T("Hint.Cactus") +
            T("Hint.Full"),
            search.CollisionMap.HasVines ? T("Hint.Vine") : null,
            search.UseFloat32 ? null : T("Hint.Float"),
            exitOptimalMode,
            search.CollectEqualSolutions ? T("Hint.NoExtra") : null,
            search.StartingVSpeed == 0 ? null : T("Hint.Rest"));
        PrecisionRetry.ToolTip = Hint(
            T("Hint.Retry", SearchSetup.Count(search.PrecisionBudget)),
            exitOptimalMode);
        MultiRetry.ToolTip = Hint(
            T("Hint.Multi", SearchSetup.Count(search.FirstPassBudget)) +
            T("Hint.Slots", search.Tuning.Slots, SearchSetup.Count(search.MultiStateBudget)),
            exitOptimalMode,
            search.CollectEqualSolutions ? T("Hint.NoExtra") : null);
        NudgeCost.ToolTip = Hint(
            T("Hint.Nudge"),
            search.AllowNudge ? null : T("Hint.Allow"),
            exitOptimalMode);
    }

    private void ClearResult()
    {
        hasResults = false;
        completed = null;
        ShowPrevious(false);
        Layers.Visibility = Metrics.Visibility = Visibility.Collapsed;
        ResetWalls();
        PresentAdvice(null);
        ViaInspect.Visibility=Visibility.Collapsed;
        SolutionText.Clear();
        durationSeconds = null;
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
        SetStatus(() => T("Status.Ready"), "GoalColor");
    }

    private void UpdateMapImage() =>
        ImageJMap.Source = mapB != null && AppleClock.IsB(search.InitialTick) ? mapB : mapA;

    private void ShowMap(Map map, string name)
    {
        AnalysisTools.Visibility = Visibility.Collapsed;
        waypoint=null;
        StopVia();
        CloseGuide(false);
        ClearResult();
        if (SettingsPanel.IsVisible) ShowSettings(false);
        FileName.Text = name;
        mapA = CollisionImage.ForDisplay(map.Bmp, map.CollisionMap);
        mapB = map.AppleFrameB == null ? null : CollisionImage.ForDisplay(map.AppleFrameB, map.CollisionMap);
        search.CollisionMap = map.CollisionMap;
        if (!map.HasJtoolObjects) search.UseJtoolPhysics = false;
        VineMode.Visibility = map.HasJtoolObjects ? Visibility.Visible : Visibility.Collapsed;
        ArrangeSpeedField(mapB != null);
        AppleRow.Visibility = mapB == null ? Visibility.Collapsed : Visibility.Visible;
        UpdateMapImage();
        if (map.hasPlayerStart) (search.StartX, search.StartY) = map.PlayerStart;
        if (map.hasWarp) (search.GoalX, search.GoalY) = map.Warp;
        RefreshSetup();
        Welcome.Visibility = Visibility.Collapsed;
        showPresets = false;
        MapHost.Visibility = Visibility.Visible;
        RefreshWorkspace();
        viewport.Fit();
        ApplyViewport();
        AlignmentButton.IsEnabled = RunButton.IsEnabled = true;
        if (!map.hasPlayerStart || !map.hasWarp)
            SetStatus(() => T("Status.Check"));
    }

    private void ButtonSelectJMap_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { DefaultExt = ".jmap", Filter = T("Map.Filter") };
        if (dialog.ShowDialog(this) != true) return;
        ImportMap(dialog.FileName);
    }

    private void ImportMap(string file)
    {
        try { ShowMap(Parser.Parse(Path.GetExtension(file), File.ReadAllText(file)), Path.GetFileName(file)); }
        catch (Exception ex) when (ex is FormatException or OverflowException or IndexOutOfRangeException)
        {
            MessageBox.Show(this, T("Map.BadFormat"), T("Map.Error"));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, T("Map.Error")); }
    }

    private bool ValidStart() =>
        !Validation.GetHasError(StartXField) && !Validation.GetHasError(StartYField)
        && (uint)search.StartX < Map.WIDTH && search.StartY >= 0 && search.StartY < Map.HEIGHT
        && Math.Round(search.EffectiveStartY) < Map.HEIGHT;

    private async void ButtonStartSearch_Click(object sender, RoutedEventArgs e)
    {
        if (busy || ImageJMap.Source == null || !ParametersValid()) return;
        if(pickingVia){SetStatus(()=>T("Via.Prompt"),"Accent");return;}
        // Keyboard shortcuts do not move focus, so commit the active coordinate first.
        if (Keyboard.FocusedElement is TextBox field &&
            (field == StartXField || field == StartYField || field == GoalXField || field == GoalYField))
            field.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (!ValidStart() || Validation.GetHasError(GoalXField) || Validation.GetHasError(GoalYField)
            || Validation.GetHasError(SpeedField) || !double.IsFinite(search.Physics.Store(search.StartingVSpeed)))
        {
            if (SettingsPanel.IsVisible) ShowSettings(false);
            SetStatus(() => T("Error.Coordinates"), "ErrorColor");
            return;
        }
        using var request = new CancellationTokenSource();
        running = request;
        var resume = SuspendResult();
        SetBusy(true);
        try
        {
            if (resume == null) ClearResult();
            await SolveAsync(request.Token);
        }
        catch (OperationCanceledException)
        {
            resume?.Invoke();
            SetStatus(() => T(resume == null ? "Status.Canceled" : "Previous.Canceled"), "Muted");
        }
        catch (Exception ex)
        {
            resume?.Invoke();
            SetStatus(() => ErrorText(ex), "ErrorColor");
        }
        finally { running = null; SetBusy(false); }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        if (value) Probe.Visibility = Visibility.Collapsed;
        UpdateReadout();
        if (value)
        {
            CloseGuide(false);
            if (SettingsPanel.IsVisible) ShowSettings(false);
            ExpandSolution(false);
            ShowProgress(new("Progress.Prepare"), 0);
        }
        else {progress = null; if(!hasResults){ResetWalls();PresentAdvice(null);}}
        Toolbar.IsEnabled = MapColumn.IsEnabled = RoutePanel.IsEnabled = !value;
        SearchHelp.IsEnabled = OpenSettings.IsEnabled = Presets.IsEnabled = !value;
        CancelSearch.Visibility = ProgressPanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        RunButton.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        // LayoutResult needs the available height when the worker returns, even during progress.
        SolutionPanel.Visibility = value ? Visibility.Hidden : ShowIf(mapA != null);
        RefreshWorkspace();
        CancelSearch.IsEnabled = value;
        CancelSearch.Content = T("Search.Cancel");
        RefreshSetup();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        CancelSearch.IsEnabled = false;
        CancelSearch.Content = T("Status.Canceling");
        SetStatus(() => T("Status.Canceling"), "Accent");
        running?.Cancel();
    }

    private async Task<bool> SolveAsync(CancellationToken token, string room = "")
    {
        var monitor = new SearchMonitor(token);
        var elapsed = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        void RefreshProgress()
        {
            if (token.IsCancellationRequested) return;
            if(room.Length==0 && monitor.Suggestion is {} info && info!=shownAdvice)PresentAdvice(info);
            if(room.Length==0 && monitor.WallPrefix is {} prefix && prefix!=wallPreview){
                wallPreview=prefix;
                RefreshWalls();
            }
            var phase = monitor.Phase;
            int visited = monitor.Visited;
            ShowProgress(phase, visited);
            SetStatus(() => (room.Length > 0 ? T("Batch.Room", room) : "") + $"{PhaseLabel.Text} · {FileName.Text}", "Accent");
            Metrics.Visibility = Visibility.Visible;
            NodeCount.Text = visited.ToString("N0");
            durationSeconds = elapsed.Elapsed.TotalSeconds;
            Duration.Text = T("Status.Duration", durationSeconds);
        }
        timer.Tick += (_, _) => RefreshProgress();
        RefreshProgress();
        timer.Start();
        Search result;
        try
        {
            result = await SearchJob.RunAsync(search, monitor, autoMode ? autoPolicy with {Via=room.Length==0 ? waypoint : null,Guide=room.Length==0?autoPolicy.Guide:Guidance.Off} : null);
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            timer.Stop();
            durationSeconds = elapsed.Elapsed.TotalSeconds;
            Duration.Text = T("Status.Duration", durationSeconds);
        }
        hasResults = false;
        search.PropertyChanged -= SearchChanged;
        search = result;
        search.PropertyChanged += SearchChanged;
        DataContext = search;
        hasResults = true;
        RememberRun();
        SolutionPath.Visibility = FrameDots.Visibility = Visibility.Visible;
        InspectButton.IsEnabled = CopyMacroButton.IsEnabled = false;
        wallPreview=room.Length==0?monitor.WallPrefix:null;
        PresentAdvice(room.Length==0?search.Advice:null);
        SelectWallTrail();
        RefreshSolution();
        ExpandSolution(false);
        UpdateFrameDots();
        NodeCount.Text = long.TryParse(search.NodesVisited, out var count) ? count.ToString("N0") : search.NodesVisited;
        Layers.Visibility = Metrics.Visibility = Visibility.Visible;
        VisitsView.IsEnabled = HeuristicView.IsEnabled = true;
        VisitsView.IsChecked = true;
        DisplayLayer();
        SolutionText.ScrollToHome();
        string Mode()
        {
            string mode = search.UseFloat32 ? T("Mode.Float") : "";
            if (search.CollisionMap.JtoolPhysics) mode += T("Mode.Jtool");
            if (autoMode) mode = T("Mode.Auto", Search.StageName(Current, search.AutoStage), search.Physics);
            else if (search.Retried) mode += search.RetryMultiState ? T("Mode.Multi") : T("Mode.Retry", search.RetryGrid.Label);
            if (search.LaunchY is double height)
                mode += T("Mode.Aligned", search.LaunchFrames, search.LaunchX, CoordinateText.Exact(height));
            return mode;
        }
        GuidePanel.SetTopic(ResultHelp, search.Candidates.Count == 0 ? "failure" : "results");
        if (search.Candidates.Count == 0)
        {
            if (autoMode)
            {
                SetStatus(() => search.ViaMark!=null?search.ViaFailure(Current):search.AutoIncomplete ? T("Status.Incomplete") :
                    search.AutoVisited == 0 ? T("Status.Blocked") : T("Report.NotFound"), "ErrorColor");
                return false;
            }
            search.Strat = SearchSetup.FailureDetails(search, TextCatalog.English);
            SetStatus(() =>
            {
                string reason = search.BudgetReached ? T("Status.Capped")
                    : search.Retried ? T("Status.Exhausted") : T("Status.Missing");
                if (search.MissedLaunchColumn) reason += T("Status.SuggestDT");
                return reason + Mode();
            }, "ErrorColor");
            return false;
        }
        InspectButton.IsEnabled = true;
        CopyMacroButton.IsEnabled = search.Macro.Length > 0;
        if (Sidebar.ActualHeight < 570 && room.Length == 0) ExpandSolution(true);
        SetStatus(() => (search.Candidates.Count == 1 ? T("Status.Found") : T("Status.Routes", search.Candidates.Count)) + Mode(), "GoalColor");
        return true;
    }

    private async void BruteforceProjectButton_Click(object sender, RoutedEventArgs e)
    {
        if (busy || !ParametersValid()) return;
        using var dialog = new CommonOpenFileDialog { Title = T("Map.Rooms"), IsFolderPicker = true, Multiselect = true };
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
                string position = $"{i + 1}/{rooms.Length}";
                SetStatus(() => T("Batch.Room", position) + Path.GetFileName(room), "Accent");
                await Dispatcher.Yield(DispatcherPriority.Background);
                request.Token.ThrowIfCancellationRequested();
                try
                {
                    var file = Path.Join(room, "instances.txt");
                    var map = Parser.Parse(".txt", File.ReadAllText(file));
                    if (!map.hasPlayerStart || !map.hasWarp) continue;
                    string name = Path.GetFileName(room);
                    ShowMap(map, Path.Join(name, "instances.txt"));
                    if (!ValidStart() || !await SolveAsync(request.Token, position)) continue;
                    request.Token.ThrowIfCancellationRequested();
                    SetBusy(false);
                    batch.Save(name, search.Macro, ExportImage);
                    saved++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Path.GetFileName(room)); }
                finally { SetBusy(true); }
            }
            SetStatus(() => T("Batch.Done", saved, rooms.Length) + (saved > 0 ? T("Batch.Path", batch.Folder) : ""),
                saved == rooms.Length ? "GoalColor" : "Muted");
        }
        catch (OperationCanceledException)
        {
            SetStatus(() => T("Batch.Canceled", saved, rooms.Length) + (saved > 0 ? T("Batch.Path", batch.Folder) : ""));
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
            SetStatus(() => T("Error.Replay"), "ErrorColor");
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
        inspector.EnableAssist(search, completed?.Source);
        inspector.ShowDialog();
        search.SelectedCandidateIndex = inspector.SelectedTrack;
    }

    private void OpenAlignment_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidStart())
        {
            SetStatus(() => T("Error.Align"), "ErrorColor");
            return;
        }
        new Precision.AlignmentWindow(search.CollisionMap, search.StartX, search.StartY) { Owner = this }.ShowDialog();
    }

    private void Layer_Checked(object sender, RoutedEventArgs e)
    {
        if (ImageHeatMap != null) DisplayLayer();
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

    private void ApplyViewport()
    {
        ApplyTransform();
        double unit = 1 / viewport.Scale;
        UpdateFrameDots();
        PaintVia(waypoint);
        DrawWalls();
        SolutionPath.StrokeThickness = 2 * unit;
        StartCircle.RadiusX = StartCircle.RadiusY = 6 * unit;
        StartMarker.StrokeThickness = 1.5 * unit;
        PreviewStartCircle.RadiusX = PreviewStartCircle.RadiusY = 6 * unit;
        PreviewStartMarker.StrokeThickness = 1.5 * unit;
        OriginalStart.RenderTransform = OriginalGoal.RenderTransform = new ScaleTransform(unit, unit);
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
        if (pickingVia){
            if(e.ChangedButton==MouseButton.Left)BeginVia(cursor);
            else if(e.ChangedButton==MouseButton.Right)StopVia();
            e.Handled=true;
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
        if(startVia!=null&&e.ChangedButton==MouseButton.Left){FinishVia(e.GetPosition(MapHost));e.Handled=true;return;}
        e.Handled = FinishSelection(e.ChangedButton, e.GetPosition(MapHost));
    }

    internal bool FinishSelection(MouseButton button, Point cursor)
    {
        if (selection is not MapSelection drag || drag.Button != button) return false;
        CancelSelection();
        // A release may arrive without a final move, or after zooming during capture.
        if (!new Rect(MapHost.RenderSize).Contains(cursor) || viewport.Pick(cursor) is not MapPick raw) return true;
        if (raw != drag.Raw) drag = CreateSelection(button, raw);
        string Endpoint() => drag.Start ? T("Route.Start") : T("Route.Goal");
        if (drag.Invalid)
        {
            SetStatus(() => drag.Result.Unavailable
                ? T("Pick.None", MapSnap.Radius, Endpoint())
                : T("Pick.Outside"), "ErrorColor");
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

        string ActionName() => drag.Result.Snapped ? T("Pick.Snapped") : T("Pick.Set");
        if (editingEndpoints) SetStatus(PreviousSummary, "Accent");
        else SetStatus(() => T("Pick.Result", Endpoint(), ActionName(), pick.X, CoordinateText.Exact(pick.StartY)), drag.Start ? "StartColor" : "GoalColor");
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
        if(e.Key==Key.Escape&&pickingVia){StopVia();e.Handled=true;return;}
        var modifiers = Keyboard.Modifiers;
        if (e.Key == Key.Z && modifiers == ModifierKeys.Control && editingEndpoints && !busy &&
            Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase { IsReadOnly: false })
        {
            e.Handled = true;
            if (!e.IsRepeat) RestoreLastEndpoints();
            return;
        }
        if (e.Key == Key.O && modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (!e.IsRepeat && CanImport) ButtonSelectJMap_Click(sender, e);
            return;
        }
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
        if (e.Key != Key.Escape || LanguagePicker.IsDropDownOpen) return;
        if (selection != null)
        {
            CancelSelection();
            UpdateProbe(Mouse.GetPosition(MapHost));
        }
        else if (SettingsPanel.IsVisible && !NudgeCost.IsDropDownOpen && !Slots.IsDropDownOpen && !AutoFloat.IsDropDownOpen &&
            !AutoRefine.IsDropDownOpen) ShowSettings(false);
        else if (expandedResult && !RoutePicker.IsDropDownOpen) ExpandSolution(false);
        else if (!busy && AnalysisOpen && !WallMode.IsDropDownOpen && !ViaXA.IsDropDownOpen && !ApplePicker.IsDropDownOpen &&
                 !RoutePicker.IsDropDownOpen && !AdviceMode.IsDropDownOpen && !SettingsPanel.IsVisible)
        {
            if (WallOpen) WallClose(sender, e);
            else ToggleAnalysis(sender, e);
        }
        else if (!busy && mapA == null && showPresets && !SettingsPanel.IsVisible) ToggleStartOptions(sender,e);
        else return;
        e.Handled = true;
    }

    private void EndMapInteraction(object sender, MouseEventArgs e)
    {
        if(startVia!=null){startVia=null;PaintVia(waypoint);}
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
        else if(startVia!=null){
            var area=DragVia(cursor);
            PaintVia(area);
            UpdateProbe(cursor);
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
        UpdateReadout();
        if (!visible || hit is not MapPick raw) return;

        var pick = selection?.Pick ?? new MapPick(raw.X, search.Physics.Store(raw.StartY));
        bool goal = selection?.Button == MouseButton.Right;
        bool invalid = selection?.Invalid ?? !pick.ValidStart;
        var kind = goal ? GoalKind(pick.X, pick.GoalRow) : CollisionAt(pick.X, pick.StartRow);
        string kindLabel = goal ? GoalDescription(pick.X, pick.GoalRow) : KindName(kind);
        PixelLabel.Text = $"X {pick.X}  XA {CoordinateText.XAlign(pick.X)}  Y {CoordinateText.Exact(pick.StartY)}";
        CellLabel.Text = invalid ? (pick.ValidStart ? T("Pick.Invalid") : T("Pick.Out"))
            : selection?.Result.Snapped == true ? T("Pick.Snap") : kindLabel;
        if (!invalid && selection?.Result.Snapped != true && search.CollisionMap.HasVines)
        {
            var vines = search.CollisionMap.GetVineDistances(pick.X, goal ? pick.GoalRow : pick.StartRow);
            bool right = vines.LeftFacingRight != VineDistance.FAR;
            bool left = vines.RightFacingRight != VineDistance.FAR;
            if (left || right)
                CellLabel.Text += " · " + T("Cell.Vine") + (left && right ? " ↔" : left ? " ←" : " →");
        }
        CellLabel.Foreground = (Brush)FindResource(invalid ? "ErrorColor" : kind switch
        {
            CollisionType.Killer => "ErrorColor", CollisionType.None => goal ? "GoalColor" : "StartColor",
            CollisionType.Solid => "Muted", _ => "Direction"
        });

        if (selection != null)
        {
            int row = goal ? raw.GoalRow : raw.StartRow;
            string sourceKind = row >= Map.HEIGHT ? T("Pick.Out") : KindName(CollisionAt(raw.X, row));
            StartRowLabel.Text = T("Pick.Cursor", raw.X, row, sourceKind);
            string label = goal ? T("Route.Goal") : T("Route.Start");
            GoalRowLabel.Text = invalid ? T("Pick.Keep", label) :
                $"{label} {(goal ? pick.GoalRow : pick.StartRow)} · {kindLabel}";
            GoalRowLabel.Foreground = (Brush)FindResource(invalid ? "ErrorColor" : goal ? "GoalColor" : "StartColor");
        }
        else
        {
            StartRowLabel.Text = T("Pick.Start", pick.StartRow, pick.ValidStart ? KindName(kind) : T("Pick.Out"));
            GoalRowLabel.Text = T("Pick.Goal", raw.GoalRow, GoalDescription(raw.X, raw.GoalRow));
            GoalRowLabel.Foreground = (Brush)FindResource("GoalColor");
        }
        Probe.ToolTip = T("Pick.Hover", raw.X, CoordinateText.XAlign(raw.X), CoordinateText.Exact(raw.StartY), StartRowLabel.Text, GoalRowLabel.Text);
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
            if (map.GetCollisionTypes(x, row, false, 0) != CollisionType.None) return T("Pick.FreeB");
            if (map.GetCollisionTypes(x, row, false, AppleClock.Hold) != CollisionType.None) return T("Pick.FreeA");
        }
        return KindName(kind);
    }

    private static string KindName(CollisionType kind) => kind == CollisionType.None ? T("Pick.Free") : T("Cell." + kind);

    private void CopyMacroButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(search.Macro);
            SetStatus(() => T(editingEndpoints ? "Previous.Copied" : "Status.Copy"), "GoalColor");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetStatus(() => T("Error.Clipboard"), "ErrorColor");
        }
    }
}
