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
    private bool busy, hasResults;
    private FrameTrack[]? tracks;
    private readonly MapViewport viewport = new();
    private Point? panStart;
    private MapSelection? selection;
    private readonly record struct MapSelection(MouseButton Button, MapPick Raw, MapPick Pick, bool Snapped, bool Unavailable);
    private CancellationTokenSource? running;

    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => running?.Cancel();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        search = new Search((200, 200), (300, 300), new CollisionMap(new Dictionary<(int, int), CollisionType>(), null));
        search.PropertyChanged += SearchChanged;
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
        Signal.Fill = (Brush)FindResource(color);
    }

    private void SearchChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Search.PlayerPath)) UpdateFrameDots();
        if (busy || !hasResults) return;
        if (e.PropertyName is nameof(Search.SelectedCandidateIndex))
        {
            SolutionText.ScrollToHome();
            CopyMacroButton.IsEnabled = search.Macro.Length > 0;
        }
        if (e.PropertyName is nameof(Search.StartX) or nameof(Search.StartY) or nameof(Search.GoalX)
            or nameof(Search.GoalY) or nameof(Search.StartingVSpeed) or nameof(Search.DisableCactus)
            or nameof(Search.AllowNudge) or nameof(Search.NudgePenalty) or nameof(Search.PreferConcise)
            or nameof(Search.CandidateCount))
            ClearResult();
    }

    private void Optimal_Click(object sender, RoutedEventArgs e)
    {
        if (hasResults) ClearResult();
    }

    private void ClearResult()
    {
        hasResults = false;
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
        SolutionHint.Visibility = Visibility.Visible;
        SetStatus("Ready to search", "GoalColor");
    }

    private void ShowMap(Map map, string name)
    {
        ClearResult();
        Inspector.ScrollToTop();
        FileName.Text = name;
        ImageJMap.Source = CollisionImage.ForDisplay(map.Bmp);
        search.CollisionMap = map.CollisionMap;
        if (map.hasPlayerStart) (search.StartX, search.StartY) = map.PlayerStart;
        if (map.hasWarp) (search.GoalX, search.GoalY) = map.Warp;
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
        && Math.Round(search.StartY) < Map.HEIGHT;

    private async void ButtonStartSearch_Click(object sender, RoutedEventArgs e)
    {
        if (busy || ImageJMap.Source == null) return;
        if (!ValidStart() || Validation.GetHasError(GoalXField) || Validation.GetHasError(GoalYField)
            || Validation.GetHasError(SpeedField) || !double.IsFinite(search.StartingVSpeed))
        {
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
        Toolbar.IsEnabled = WorkArea.IsEnabled = !value;
        CancelSearch.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        CancelSearch.IsEnabled = value;
        RunButton.Content = value ? "Searching…" : "Start search";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        CancelSearch.IsEnabled = false;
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
            NodeCount.Text = monitor.Visited.ToString("N0");
            Duration.Text = $"{elapsed.Elapsed.TotalSeconds:0.00} s";
        }
        timer.Tick += (_, _) => RefreshProgress();
        RefreshProgress();
        timer.Start();
        Search result;
        try
        {
            result = await SearchJob.RunAsync(search, monitor);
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
        UpdateFrameDots();
        NodeCount.Text = long.TryParse(search.NodesVisited, out var count) ? count.ToString("N0") : search.NodesVisited;
        SolutionHint.Visibility = Visibility.Collapsed;
        VisitsView.IsEnabled = HeuristicView.IsEnabled = true;
        VisitsView.IsChecked = true;
        SolutionText.ScrollToHome();
        if (search.Candidates.Count == 0)
        {
            SetStatus("No route found. Check the endpoints or adjust the search options.", "ErrorColor");
            return false;
        }
        RoutePicker.Visibility = search.Candidates.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        InspectButton.IsEnabled = true;
        CopyMacroButton.IsEnabled = search.Macro.Length > 0;
        Inspector.ScrollToBottom();
        SetStatus(search.Candidates.Count == 1 ? "Route found" : $"{search.Candidates.Count} routes found", "GoalColor");
        return true;
    }

    private async void BruteforceProjectButton_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        using var dialog = new CommonOpenFileDialog { IsFolderPicker = true, Multiselect = true };
        if (dialog.ShowDialog() != CommonFileDialogResult.Ok) return;
        var rooms = dialog.FileNames.ToArray();
        string output = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jump Bruteforcer macros");
        await SolveRoomsAsync(rooms, output);
    }

    private async Task SolveRoomsAsync(string[] rooms, string output)
    {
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
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Join(output, name + ".txt"), search.Macro);
                    SetBusy(false);
                    ExportImage(Path.Join(output, name + ".png"));
                    saved++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Path.GetFileName(room)); }
                finally { SetBusy(true); }
            }
            SetStatus($"Exported {saved} of {rooms.Length} rooms to {output}", saved == rooms.Length ? "GoalColor" : "Muted");
        }
        catch (OperationCanceledException)
        {
            SetStatus($"Batch canceled · {saved} of {rooms.Length} rooms exported", "Muted");
        }
        finally { running = null; SetBusy(false); }
    }

    private void ExportImage(string file)
    {
        WorkspaceRoot.UpdateLayout();
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
            context.DrawRectangle(new VisualBrush(WorkspaceRoot), null, new Rect(WorkspaceRoot.RenderSize));
        var bitmap = new RenderTargetBitmap((int)WorkspaceRoot.ActualWidth, (int)WorkspaceRoot.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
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
        var inspector = new FrameInspector(tracks, search.SelectedCandidateIndex, FileName.Text, ImageJMap.Source)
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
        UpdateProbe(Mouse.GetPosition(MapHost));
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
        if (button == MouseButton.Right) return new(button, raw, raw, false, false);
        var snap = MapSnap.Start(search.CollisionMap, raw, SnapToFree.IsChecked == true);
        return new(button, raw, snap.Pick, snap.Snapped, snap.Unavailable);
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
        if (viewport.Pick(cursor) is not MapPick pick) return;
        if (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            InspectRoute(viewport.ToMap(cursor) - new Vector(.5, .5));
            return;
        }
        if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Right) return;
        if (e.ChangedButton == MouseButton.Left && !pick.ValidStart && SnapToFree.IsChecked != true) return;
        if (!MapHost.CaptureMouse()) return;
        selection = CreateSelection(e.ChangedButton, pick);
        Keyboard.Focus(MapHost);
        UpdateSelectionPreview();
        e.Handled = true;
    }

    private void MapUp(object sender, MouseButtonEventArgs e)
    {
        if (panStart != null)
        {
            if (MapHost.IsMouseCaptured) MapHost.ReleaseMouseCapture();
            e.Handled = true;
            return;
        }
        if (selection is not MapSelection drag || drag.Button != e.ChangedButton) return;
        selection = null;
        HideSelectionPreview();
        if (MapHost.IsMouseCaptured) MapHost.ReleaseMouseCapture();
        if (drag.Button == MouseButton.Left)
        {
            (search.StartX, search.StartY) = (drag.Pick.X, drag.Pick.StartY);
            string y = CoordinateText.Exact(drag.Pick.StartY);
            if (drag.Snapped) SetStatus($"Start snapped to X {drag.Pick.X}, Y {y}", "StartColor");
            else if (drag.Unavailable) SetStatus("No free start within 32 px. Original position kept.", "ErrorColor");
            else SetStatus("Start set", "StartColor");
        }
        else
        {
            (search.GoalX, search.GoalY) = (drag.Pick.X, drag.Pick.GoalRow);
            SetStatus($"Goal set to X {search.GoalX}, Y {search.GoalY}", "GoalColor");
        }
        UpdateProbe(e.GetPosition(MapHost));
        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || selection == null) return;
        selection = null;
        HideSelectionPreview();
        if (MapHost.IsMouseCaptured) MapHost.ReleaseMouseCapture();
        UpdateProbe(Mouse.GetPosition(MapHost));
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
        else if (selection is MapSelection drag && viewport.Pick(cursor) is MapPick pick)
        {
            selection = CreateSelection(drag.Button, pick);
            UpdateSelectionPreview();
        }
        else UpdateProbe(cursor);
    }

    private void MapLeave(object sender, MouseEventArgs e) => UpdateProbe(e.GetPosition(MapHost));

    private void SnapOption_Click(object sender, RoutedEventArgs e)
    {
        if (selection is MapSelection drag)
        {
            selection = CreateSelection(drag.Button, drag.Raw);
            UpdateSelectionPreview();
        }
        else UpdateProbe(Mouse.GetPosition(MapHost));
    }

    private void HideSelectionPreview()
    {
        PreviewStartMarker.Visibility = PreviewGoalMarker.Visibility = Visibility.Collapsed;
    }

    private void UpdateSelectionPreview()
    {
        if (selection is not MapSelection drag) return;
        bool start = drag.Button == MouseButton.Left;
        PreviewStartMarker.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
        PreviewGoalMarker.Visibility = start ? Visibility.Collapsed : Visibility.Visible;
        if (start) PreviewStartCircle.Center = new Point(drag.Pick.X, drag.Pick.StartY);
        else
        {
            Canvas.SetLeft(PreviewGoalMarker, drag.Pick.X);
            Canvas.SetTop(PreviewGoalMarker, drag.Pick.GoalRow);
        }
        UpdateProbe(Mouse.GetPosition(MapHost));
    }

    private void UpdateProbe(Point cursor)
    {
        var hit = viewport.Pick(cursor);
        bool visible = (MapHost.IsMouseOver || selection != null) && hit.HasValue;
        Probe.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ClickLegend.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (!visible || hit is not MapPick hovered) return;
        var drag = selection;
        bool goal = drag?.Button == MouseButton.Right;
        MapPick raw = drag?.Raw ?? hovered;
        MapPick pick = goal || drag == null ? raw : drag.Value.Pick;
        PixelLabel.Text = goal
            ? $"X {pick.X}  Y {pick.GoalRow}"
            : $"X {pick.X}  Y {CoordinateText.Exact(pick.StartY)}";
        string startKind = raw.ValidStart
            ? KindName(search.CollisionMap.GetHighestPriorityCollisionType(raw.X, raw.StartRow, false))
            : "Outside";
        string goalKind = KindName(search.CollisionMap.GetHighestPriorityCollisionType(raw.X, raw.GoalRow, false));
        StartRowLabel.Text = $"Start {raw.StartRow} · {startKind}";
        StartRowLabel.Foreground = (Brush)FindResource(raw.ValidStart ? "Muted" : "ErrorColor");
        GoalRowLabel.Text = $"Goal {raw.GoalRow} · {goalKind}";
        CellLabel.Text = drag?.Unavailable == true ? "No free point" : drag?.Snapped == true ? "Snapped" : startKind;
        CellLabel.Foreground = (Brush)FindResource(drag?.Snapped == true ? "StartColor" :
            !raw.ValidStart || drag?.Unavailable == true ? "ErrorColor" : ResourceForCollision(raw));
        Probe.ToolTip = drag?.Snapped == true
            ? $"Cursor  X {raw.X}  Y {CoordinateText.Exact(raw.StartY)}\nSnapped  X {pick.X}  Y {CoordinateText.Exact(pick.StartY)}"
            : $"X {raw.X}  Y {CoordinateText.Exact(raw.StartY)}\nStart row {raw.StartRow} · {startKind}\nGoal row {raw.GoalRow} · {goalKind}";
    }

    private string KindName(CollisionType kind) => kind == CollisionType.None ? "Free" : kind.ToString();

    private string ResourceForCollision(MapPick pick)
    {
        var kind = search.CollisionMap.GetHighestPriorityCollisionType(pick.X, pick.StartRow, false);
        return kind switch
        {
            CollisionType.Killer => "ErrorColor", CollisionType.None => "StartColor",
            CollisionType.Solid => "Muted", _ => "Direction"
        };
    }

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
