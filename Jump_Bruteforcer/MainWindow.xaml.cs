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
        ImageJMap.Source = map.Bmp;
        search.CollisionMap = map.CollisionMap;
        if (map.hasPlayerStart) (search.StartX, search.StartY) = map.PlayerStart;
        if (map.hasWarp) (search.GoalX, search.GoalY) = map.Warp;
        Welcome.Visibility = Visibility.Collapsed;
        MapHost.Visibility = Visibility.Visible;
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

    private void ImageJMap_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(ImageJMap);
        (search.StartX, search.StartY) = ((int)point.X, point.Y);
    }

    private void ImageJMap_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(ImageJMap);
        (search.GoalX, search.GoalY) = ((int)point.X, (int)point.Y);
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
