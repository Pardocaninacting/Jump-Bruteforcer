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

        VerifyOptionDependencies(window);
        VerifyNudgeCost(window);
        await VerifyPrecisionOptions(window);
        await VerifyAppleTiming(window);
        await VerifySimpleRoute(window);
        await VerifySmallViewport(window);
        await VerifyBatchExport(window);
    });

    private static async Task VerifyBatchExport(MainWindow window)
    {
        string root = Directory.CreateTempSubdirectory("jb-rooms-").FullName;
        try
        {
            string Room(string project, int warpX)
            {
                string folder = Directory.CreateDirectory(Path.Combine(root, project, "Room01")).FullName;
                var lines = new List<string>
                {
                    "objPlayerStart,96,384,0,0,1,1,0,0,0", $"objWarp,{warpX},384,0,0,1,1,0,0,0"
                };
                for (int x = 96; x < 224; x += 32) lines.Add($"objBlock,{x},416,0,0,1,1,0,0,0");
                File.WriteAllLines(Path.Combine(folder, "instances.txt"), lines);
                return folder;
            }
            var rooms = new[] { Room("A", 144), Room("B", 176) };
            string output = Path.Combine(root, "results");
            await (Task)Call(window, "SolveRoomsAsync", rooms, output)!;
            string batch = Assert.Single(Directory.GetDirectories(output));
            Assert.Contains(batch, window.Status.Text);
            Assert.Equal(4, Directory.GetFiles(batch).Length);
            foreach (var (stem, frames) in new[] { ("Room01", 10), ("Room01 (2)", 20) })
            {
                Assert.Equal(frames, File.ReadAllText(Path.Combine(batch, stem + ".txt")).Count(c => c == '>'));
                using var png = File.OpenRead(Path.Combine(batch, stem + ".png"));
                Assert.Single(new PngBitmapDecoder(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames);
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static async Task VerifySimpleRoute(MainWindow window)
    {
        var map = Parser.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(MapPath)!, "45.jmap")));
        Call(window, "ShowMap", map, "45.jmap");
        var model = (Search)window.DataContext;
        (model.StartX, model.StartY, model.GoalX, model.GoalY) = (401, 407, 434, 263);
        model.DisableCactus = true;
        Assert.True(window.Simplify.IsChecked);
        Assert.False(window.Optimal.IsChecked);
        Assert.False(window.Alternatives.IsChecked);
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        model = (Search)window.DataContext;
        Assert.Equal(43, Assert.Single(model.Candidates).Frames);
        Assert.Contains("43R", window.SolutionText.Text);
        Assert.Equal(Visibility.Collapsed, window.RoutePicker.Visibility);
        Capture(window, "simple-45");
        model.DisableCactus = false;
    }

    private static async Task VerifyAppleTiming(MainWindow window)
    {
        Assert.Equal(Visibility.Collapsed, window.AppleRow.Visibility);
        Call(window, "ShowMap", TestAppleClock.Tunnel(), "apple.jmap");
        Assert.Equal(Visibility.Visible, window.AppleRow.Visibility);
        var model = (Search)window.DataContext;
        (model.StartX, model.StartY, model.GoalX, model.GoalY) = (150, 407.4, 153, 407);
        window.ApplePicker.SelectedIndex = 15;
        var b = window.ImageJMap.Source;
        window.ApplePicker.SelectedIndex = 14;
        Assert.Equal(14, model.AppleStart);
        var a = window.ImageJMap.Source;
        Assert.NotSame(a, b);
        Assert.Equal("Free in B", Call(window, "GoalDescription", 153, 407));
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        var route = Assert.Single(((Search)window.DataContext).Candidates);
        Assert.Equal(2, route.Frames);
        Assert.Equal((byte)14, route.AppleStart);
        Assert.Contains("14–28", route.Strat);
        window.MapView.IsChecked = true;
        Capture(window, "apple-wpf-main");
        var inspector = new FrameInspector(new[] { new FrameTrack(route) }, 0, "apple.jmap", a, b);
        inspector.Show();
        inspector.Seek(1);
        Assert.Same(a, inspector.Plot.MapImage);
        Assert.Equal("Apple 14 · A", inspector.AppleReadout.Text);
        inspector.Seek(2);
        Assert.Same(b, inspector.Plot.MapImage);
        Assert.Same(b, inspector.Loupe.MapImage);
        Assert.Equal("Apple 15 · B", inspector.AppleReadout.Text);
        Capture(inspector, "apple-wpf-frames");
        inspector.Seek(0);
        Assert.Same(a, inspector.Loupe.MapImage);
        inspector.Close();
        window.ApplePicker.SelectedIndex = AppleClock.FixedA;
        Assert.Equal("Killer", Call(window, "GoalDescription", 153, 407));
        Assert.False(window.InspectButton.IsEnabled);
        Assert.Empty(((Search)window.DataContext).Macro);
        window.ApplePicker.SelectedIndex = 0;
    }

    private static async Task VerifyPrecisionOptions(MainWindow window)
    {
        Assert.Equal("Float32 (Y, VY)", window.FloatPhysics.Content);
        window.FloatPhysics.IsChecked = true;
        window.UpdateLayout();
        Assert.True(window.LaunchAssist.IsVisible);
        window.PrecisionRetry.IsChecked = true;
        string maps = Path.GetDirectoryName(MapPath)!;
        Call(window, "ShowMap", Parser.Parse(File.ReadAllText(Path.Combine(maps, "needle_extremity_2_6.jmap"))), "n6.jmap");
        var model = (Search)window.DataContext;
        (model.StartX, model.StartY, model.GoalX, model.GoalY) = (434, 407.4, 509, 407);
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        model = (Search)window.DataContext;
        Assert.True(model.Retried);
        Assert.True(window.PrecisionRetry.IsChecked);
        Assert.Contains("0.02", window.Status.Text);
        Capture(window, "precision-retry");
        var track = new FrameTrack(Assert.Single(model.Candidates));
        var inspector = new FrameInspector(new[] { track }, 0, "n6.jmap", window.ImageJMap.Source);
        inspector.Show();
        Assert.Equal("Y · float32", inspector.Format.Text);
        Assert.Contains("407.399993896484375", inspector.YValue.Text);
        inspector.Close();

        // Locally supplied research maps are not part of the repository.
        string local = Path.Combine(maps, "high_precision", "0.jmap");
        if (File.Exists(local))
        {
            Call(window, "ShowMap", Parser.Parse(File.ReadAllText(local)), "0.jmap");
            model.StartY = 343.489990234375;
            Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
            model = (Search)window.DataContext;
            var exact = Assert.Single(model.Candidates);
            Assert.Equal(47, exact.Frames);
            Assert.True(exact.Effort.Actions <= 7);
            Assert.False(model.Retried);
            model.StartY = 343;
            window.LaunchAssist.IsChecked = true;
            Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
            model = (Search)window.DataContext;
            Assert.Equal(82, Assert.Single(model.Candidates).Frames);
            Assert.Equal(343, model.PlayerPath[0].Y);
            Assert.Equal(343.489990234375, model.LaunchY);
            Assert.Equal(35, model.LaunchFrames);
            Assert.Equal(model.LaunchY, model.PlayerPath[35].Y);
            Capture(window, "precision-launch");
            foreach (var (y, frames) in new[] { (343.489959716796875, 75), (343.490020751953125, 85), (343.4, 80) })
            {
                model.StartY = y;
                Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
                model = (Search)window.DataContext;
                Assert.Equal(frames, Assert.Single(model.Candidates).Frames);
                Assert.Equal(343.489990234375, model.LaunchY);
                if (y == 343.4) Assert.True(model.Candidates[0].Effort.Actions <= 11);
            }
        }
        window.FloatPhysics.IsChecked = false;
        Assert.False(window.LaunchAssist.IsChecked);
        Assert.False(window.LaunchAssist.IsEnabled);
        Assert.True(window.PrecisionRetry.IsChecked);
        window.PrecisionRetry.IsChecked = false;
    }

    private static void VerifyOptionDependencies(MainWindow window)
    {
        var search = (Search)window.DataContext;
        var launch = window.LaunchAssist;
        var retry = window.PrecisionRetry;
        Assert.True(ToolTipService.GetShowOnDisabled(launch));
        Assert.True(ToolTipService.GetShowOnDisabled(retry));
        Assert.True(ToolTipService.GetShowOnDisabled(window.NudgeCost));

        void CheckLaunch(bool enabled, string? reason = null)
        {
            Assert.Equal(enabled, launch.IsEnabled);
            Assert.False(launch.IsChecked);
            Assert.False(search.AlignLaunch);
            if (reason != null) Assert.Contains(reason, Assert.IsType<string>(launch.ToolTip));
        }

        CheckLaunch(false, "Float32");
        window.FloatPhysics.IsChecked = true;
        Assert.Empty(search.Macro);
        CheckLaunch(true);
        launch.IsChecked = retry.IsChecked = true;
        Assert.True(search.AlignLaunch && search.RetryPrecision);
        Call(window, "SetBusy", true);
        Call(window, "SetBusy", false);
        Assert.True(launch.IsChecked);
        Assert.True(retry.IsChecked);

        window.FloatPhysics.IsChecked = false;
        CheckLaunch(false, "Float32");
        Assert.True(retry.IsChecked);
        window.FloatPhysics.IsChecked = true;
        CheckLaunch(true);
        launch.IsChecked = true;
        window.Alternatives.IsChecked = true;
        CheckLaunch(false, "Collect alternative routes");
        Assert.True(retry.IsChecked);
        window.Alternatives.IsChecked = false;
        CheckLaunch(true);
        launch.IsChecked = true;
        window.SpeedField.Text = "-1.5";
        CheckLaunch(false, "Initial vertical speed");
        window.SpeedField.Text = "0";
        CheckLaunch(true);

        launch.IsChecked = true;
        window.Optimal.IsChecked = true;
        CheckLaunch(false, "Minimize frames");
        Assert.True(window.Simplify.IsChecked);
        window.Simplify.IsChecked = false;
        Assert.False(search.PreferConcise);
        Assert.True(search.UseLayeredBfs);
        Assert.False(retry.IsEnabled);
        Assert.False(retry.IsChecked);
        Assert.False(search.RetryPrecision);
        Assert.Contains("Minimize frames", Assert.IsType<string>(retry.ToolTip));
        window.UpdateLayout();
        Capture(window, "precision-options-optimal");
        window.FloatPhysics.IsChecked = false;
        CheckLaunch(false, "Float32");
        CheckLaunch(false, "Minimize frames");
        window.Optimal.IsChecked = false;
        Assert.False(window.Simplify.IsChecked);
        window.Simplify.IsChecked = true;
        Assert.True(search.PreferConcise);
        Assert.False(search.UseLayeredBfs);
        Assert.True(retry.IsEnabled);
        Assert.False(retry.IsChecked);
        window.FloatPhysics.IsChecked = true;
        CheckLaunch(true);
        window.FloatPhysics.IsChecked = false;
    }

    private static void VerifyNudgeCost(MainWindow window)
    {
        bool original = Player.AllowNudge;
        var cost = window.NudgeCost;
        int originalCost = cost.SelectedIndex;
        try
        {
            window.Nudge.IsChecked = true;
            cost.SelectedIndex = 2;
            window.Nudge.IsChecked = false;
            Assert.False(cost.IsEnabled);
            Assert.Contains("Allow A/D", Assert.IsType<string>(cost.ToolTip));
            window.Optimal.IsChecked = true;
            Assert.Contains("Allow A/D", Assert.IsType<string>(cost.ToolTip));
            Assert.Contains("Minimize frames", Assert.IsType<string>(cost.ToolTip));
            window.Nudge.IsChecked = true;
            Assert.False(cost.IsEnabled);
            Assert.DoesNotContain("Allow A/D", Assert.IsType<string>(cost.ToolTip));
            window.Optimal.IsChecked = false;
            Assert.True(cost.IsEnabled);
            Assert.Equal(2, cost.SelectedIndex);
            Assert.Equal(2, ((Search)window.DataContext).NudgePenalty);
        }
        finally
        {
            cost.SelectedIndex = originalCost;
            window.Nudge.IsChecked = original;
        }
    }

    private static async Task VerifySmallViewport(MainWindow window)
    {
        Call(window, "ShowMap", Parser.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(MapPath)!, "ex_hades.jmap"))), "ex_hades.jmap");
        Assert.Equal(Visibility.Collapsed, window.AppleRow.Visibility);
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
