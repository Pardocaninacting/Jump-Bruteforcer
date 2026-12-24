using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Jump_Bruteforcer;
using Jump_Bruteforcer.Precision;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestPrecisionWindow
{
    private static readonly string MapPath = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "TestBrute", "jmaps", "tomo.jmap");

    [Fact]
    public void RealPrecisionWorkflowUsesWpfWindows() => RunWindow(async window =>
    {
        LoadMap(window);
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        var search = (Search)window.DataContext;
        Point floor = Screen(window, 410, 407.7);
        Assert.True(window.BeginSelection(MouseButton.Left, Screen(window, 430, 407.7)));
        window.MoveSelection(floor);
        Assert.True(window.MapHost.IsMouseCaptured);
        Assert.Equal(Visibility.Visible, window.PreviewStartMarker.Visibility);
        Assert.Equal((double)407.4f, window.PreviewStartCircle.Center.Y);
        Assert.Contains("Start 407 · Free", window.GoalRowLabel.Text);
        Assert.NotEqual(410, search.StartX);
        Commit(window, MouseButton.Left, floor);
        Assert.Equal(410, search.StartX);
        Assert.Equal((double)407.4f, search.StartY);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(search.StartY, window.StartCircle.Center.Y);
        Assert.Equal("407.399993896484375", window.StartYField.Text);
        foreach (var field in new[] { window.StartXField, window.GoalXField, window.GoalYField })
        {
            Assert.Equal(field.FontFamily, window.StartYField.FontFamily);
            Assert.Equal(field.FontSize, window.StartYField.FontSize);
            Assert.Equal(field.Padding, window.StartYField.Padding);
        }
        window.StartYField.Text = "invalid";
        window.StartYField.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Assert.True(Validation.GetHasError(window.StartYField));
        Assert.Equal((double)407.4f, search.StartY);
        window.StartYField.Text = "407.489990234375";
        window.StartYField.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Assert.False(Validation.GetHasError(window.StartYField));
        Assert.Equal(407.489990234375, search.StartY);

        window.SnapToFree.IsChecked = false;
        Select(window, MouseButton.Left, floor);
        Assert.Equal(407.7, search.StartY, 10);
        window.SnapToFree.IsChecked = true;
        Select(window, MouseButton.Left, floor);
        Assert.Equal((double)407.4f, search.StartY);

        Assert.True(window.BeginSelection(MouseButton.Left, Screen(window, 430, 407.7)));
        Cancel(window);
        Assert.Equal(410, search.StartX);
        Assert.False(window.MapHost.IsMouseCaptured);
        Assert.False(window.FinishSelection(MouseButton.Left, floor));

        Assert.True(window.BeginSelection(MouseButton.Left, Screen(window, 430, 407.7)));
        window.MapHost.ReleaseMouseCapture();
        Assert.False(window.FinishSelection(MouseButton.Left, floor));
        Assert.Equal(410, search.StartX);

        Assert.True(window.BeginSelection(MouseButton.Right, Screen(window, 480, 347.9)));
        Commit(window, MouseButton.Right, Screen(window, 410, 408.8));
        Assert.Equal((410, 407), (search.GoalX, search.GoalY));
        window.SnapGoal.IsChecked = false;
        Select(window, MouseButton.Right, Screen(window, 410, 408.8));
        Assert.Equal((410, 408), (search.GoalX, search.GoalY));
        window.SnapGoal.IsChecked = true;
        Select(window, MouseButton.Right, Screen(window, 476, 343.8));
        Assert.Equal((476, 343), (search.GoalX, search.GoalY));
        Assert.True(window.BeginSelection(MouseButton.Right, floor));
        window.MoveSelection(new Point(-1, 10));
        Assert.Equal(Visibility.Collapsed, window.PreviewGoalMarker.Visibility);
        Commit(window, MouseButton.Right, new Point(-1, 10));
        Assert.Equal((476, 343), (search.GoalX, search.GoalY));
        bool found = await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!;
        Assert.True(found);
        search = (Search)window.DataContext;
        Assert.Equal((double)407.4f, search.PlayerPath[0].Y);
        Capture(window, "precision-wpf-main");

        var tracks = search.Candidates.Select(candidate => new FrameTrack(candidate)).ToArray();
        var inspector = new FrameInspector(tracks, search.SelectedCandidateIndex, "tomo.jmap", window.ImageJMap.Source);
        inspector.Show();
        Assert.Equal("Y · double", inspector.Format.Text);
        Assert.Contains("407.399993896484375", inspector.YValue.Text);
        Capture(inspector, "precision-wpf-frames");
        inspector.Close();

        var alignment = new AlignmentWindow(search.CollisionMap, 410, search.StartY);
        Assert.Equal(window.StartYField.Text, alignment.StartBox.Text);
        alignment.TargetBox.Text = ".49";
        alignment.Show();
        Assert.Contains("407.399993896484375", alignment.Actual.Text);
        Assert.Contains("407.489990234375", alignment.Actual.Text);
        Capture(alignment, "precision-wpf-alignment");
        alignment.Close();

        var macro = search.Macro;
        Select(window, MouseButton.Left, floor);
        Assert.Equal(macro, search.Macro);
        Assert.True(window.InspectButton.IsEnabled);

        await VerifySmallViewport(window);
    });

    private static async Task VerifySmallViewport(MainWindow window)
    {
        Call(window, "ShowMap", Parser.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(MapPath)!, "ex_hades.jmap"))), "ex_hades.jmap");
        var search = (Search)window.DataContext;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.UpdateLayout();
        Assert.True(window.MapHost.ActualWidth < Map.WIDTH);
        foreach (double x in new[] { 1.0, Map.WIDTH - 2.0 })
        foreach (double y in new[] { 1.0, Map.HEIGHT - 2.0 })
            Assert.IsType<Image>(VisualTreeHelper.HitTest(window.MapHost, Screen(window, x, y)).VisualHit);

        (search.GoalX, search.GoalY) = (20, 119);
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        search = (Search)window.DataContext;
        var old = (search.StartX, search.StartY, search.GoalX, search.GoalY);
        string previous = search.Macro;
        Assert.NotEmpty(previous);
        foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
        {
            Select(window, button, Screen(window, 280, 415));
            Assert.Contains("unchanged", window.Status.Text);
            Assert.Equal(old, (search.StartX, search.StartY, search.GoalX, search.GoalY));
            Assert.Equal(previous, search.Macro);
            Assert.True(window.CopyMacroButton.IsEnabled);
        }
        Point split = Screen(window, 120, 381.75);
        Assert.True(window.BeginSelection(MouseButton.Right, split));
        Assert.Equal("Free", window.CellLabel.Text);
        Assert.Equal("Goal 381 · Free", window.GoalRowLabel.Text);
        Capture(window, "precision-wpf-fit");
        Commit(window, MouseButton.Right, split);
        Assert.Equal((120, 381), (search.GoalX, search.GoalY));
        Point spike = Screen(window, 120, 382.2);
        Assert.True(window.BeginSelection(MouseButton.Right, spike));
        Assert.Equal("Snapped", window.CellLabel.Text);
        Commit(window, MouseButton.Right, spike);
        Assert.Equal((120, 381), (search.GoalX, search.GoalY));
        var wall = Screen(window, 240, 400);
        Assert.True(window.BeginSelection(MouseButton.Right, wall));
        Assert.Equal(Visibility.Visible, window.SnapGuide.Visibility);
        Assert.Equal(375, Canvas.GetTop(window.PreviewGoalMarker));
        Capture(window, "precision-wpf-snap");
        Commit(window, MouseButton.Right, wall);
        Assert.Equal((240, 375), (search.GoalX, search.GoalY));

        Call(window, "Zoom_Click", window.ZoomIn, new RoutedEventArgs());
        Call(window, "Fit_Click", window.FitMap, new RoutedEventArgs());
        window.UpdateLayout();
        Assert.IsType<Image>(VisualTreeHelper.HitTest(window.MapHost, Screen(window, 750, 525)).VisualHit);
    }

    private static void LoadMap(MainWindow window)
    {
        Call(window, "ShowMap", Parser.Parse(File.ReadAllText(MapPath)), "tomo.jmap");
        window.UpdateLayout();
    }

    private static Point Screen(MainWindow window, double x, double y) =>
        window.MapLayers.RenderTransform.Transform(new Point(x + .5, y));

    private static void Select(MainWindow window, MouseButton button, Point cursor)
    {
        Assert.True(window.BeginSelection(button, cursor));
        Commit(window, button, cursor);
    }

    private static void Commit(MainWindow window, MouseButton button, Point cursor)
    {
        Assert.True(window.FinishSelection(button, cursor));
        Assert.False(window.MapHost.IsMouseCaptured);
        Assert.Equal(Visibility.Collapsed, window.SnapGuide.Visibility);
        Assert.Equal(Visibility.Collapsed, window.PreviewStartMarker.Visibility);
        Assert.Equal(Visibility.Collapsed, window.PreviewGoalMarker.Visibility);
    }

    private static void Cancel(MainWindow window)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
            Source = window.MapHost
        };
        Call(window, "Window_PreviewKeyDown", window, args);
        Assert.Equal(Visibility.Collapsed, window.PreviewStartMarker.Visibility);
    }

    private static object? Call(object target, string name, params object?[] args)
    {
        try
        {
            return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static void RunWindow(Func<MainWindow, Task> verify)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            bool ownsApplication = Application.Current == null;
            Application app = Application.Current ?? new App();
            if (ownsApplication) ((App)app).InitializeComponent();
            if (!app.Resources.MergedDictionaries.Any(d =>
                    d.Source?.OriginalString.EndsWith("Jump_Bruteforcer/UI/Workbench.xaml") == true))
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/Jump Bruteforcer;component/Jump_Bruteforcer/UI/Workbench.xaml", UriKind.Absolute)
                });
            }
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            MainWindow? window = null;
            try
            {
                window = new MainWindow();
                window.Show();
                var task = verify(window);
                var frame = new DispatcherFrame();
                task.ContinueWith(_ => window.Dispatcher.BeginInvoke(() => frame.Continue = false),
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                Dispatcher.PushFrame(frame);
                task.GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                window?.Close();
                if (ownsApplication) app.Shutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static void Capture(Window window, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("JUMP_WPF_CAPTURE");
        if (directory == null) return;
        window.UpdateLayout();
        var image = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(window.ActualWidth)),
            Math.Max(1, (int)Math.Ceiling(window.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
        image.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(stream);
    }
}
