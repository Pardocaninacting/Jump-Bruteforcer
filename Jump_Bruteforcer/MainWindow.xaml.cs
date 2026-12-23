using Jump_Bruteforcer.UI;
using Microsoft.Win32;
using Microsoft.WindowsAPICodePack.Dialogs;
using System.ComponentModel;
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

    public MainWindow()
    {
        InitializeComponent();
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
        SetBusy(true);
        try
        {
            ClearResult();
            await SolveAsync();
        }
        catch (Exception ex) { SetStatus(ex.Message, "ErrorColor"); }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        WorkspaceRoot.IsEnabled = !value;
        RunButton.Content = value ? "Searching…" : "Start search";
    }

    private async Task<bool> SolveAsync()
    {
        SetStatus("Searching " + FileName.Text + "…", "Accent");
        var result = await SearchJob.RunAsync(search);
        search.PropertyChanged -= SearchChanged;
        search = result;
        search.PropertyChanged += SearchChanged;
        DataContext = search;
        hasResults = true;
        UpdateFrameDots();
        NodeCount.Text = long.TryParse(search.NodesVisited, out var count) ? count.ToString("N0") : search.NodesVisited;
        Duration.Text = $"{search.SearchElapsed.TotalSeconds:0.00} s";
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
        int saved = 0;
        SetBusy(true);
        try
        {
            foreach (string room in rooms)
            {
                if (!IsLoaded) return;
                try
                {
                    var file = Path.Join(room, "instances.txt");
                    var map = Parser.Parse(".txt", File.ReadAllText(file));
                    if (!map.hasPlayerStart || !map.hasWarp) continue;
                    string name = Path.GetFileName(room);
                    ShowMap(map, Path.Join(name, "instances.txt"));
                    if (!ValidStart() || !await SolveAsync()) continue;
                    if (!IsLoaded) return;
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Join(output, name + ".txt"), search.Macro);
                    SetBusy(false);
                    ExportImage(Path.Join(output, name + ".png"));
                    saved++;
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Path.GetFileName(room)); }
                finally { SetBusy(true); }
            }
            SetStatus($"Exported {saved} of {rooms.Length} rooms to {output}", saved == rooms.Length ? "GoalColor" : "Muted");
        }
        finally { SetBusy(false); }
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
        GoalMarker.RenderTransform = new ScaleTransform(unit, unit);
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

    private static bool InsideMap(Point p) => p.X >= 0 && p.X < Map.WIDTH && p.Y >= 0 && p.Y < Map.HEIGHT;

    private void MapDown(object sender, MouseButtonEventArgs e)
    {
        Point cursor = e.GetPosition(MapHost);
        if (panStart != null) return;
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
        var point = viewport.ToMap(cursor);
        if (!InsideMap(point)) return;
        if (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            InspectRoute(point - new Vector(.5, .5));
            return;
        }
        if (e.ChangedButton == MouseButton.Left)
            (search.StartX, search.StartY) = ((int)point.X, point.Y);
        else if (e.ChangedButton == MouseButton.Right)
            (search.GoalX, search.GoalY) = ((int)point.X, (int)point.Y);
    }

    private void MapUp(object sender, MouseButtonEventArgs e)
    {
        if (MapHost.IsMouseCaptured) MapHost.ReleaseMouseCapture();
    }

    private void EndPan(object sender, MouseEventArgs e)
    {
        panStart = null;
        MapHost.Cursor = null;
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
        else UpdateProbe(cursor);
    }

    private void MapLeave(object sender, MouseEventArgs e) => UpdateProbe(e.GetPosition(MapHost));

    private void UpdateProbe(Point cursor)
    {
        var p = viewport.ToMap(cursor);
        bool visible = MapHost.IsMouseOver && InsideMap(p);
        Probe.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ClickLegend.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (!visible) return;
        int x = (int)p.X, y = (int)p.Y;
        var kind = search.CollisionMap.GetHighestPriorityCollisionType(x, y, false);
        PixelLabel.Text = $"X {x,3}  Y {y,3}";
        CellLabel.Text = kind == CollisionType.None ? "Free" : kind.ToString();
        CellLabel.Foreground = (Brush)FindResource(kind switch
        {
            CollisionType.Killer => "ErrorColor", CollisionType.None => "StartColor",
            CollisionType.Solid => "Muted", _ => "Direction"
        });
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
