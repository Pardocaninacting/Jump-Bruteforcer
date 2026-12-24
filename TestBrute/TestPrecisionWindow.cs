using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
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
        var search = (Search)window.DataContext;
        Select(window, MouseButton.Left, new MapPick(410, 407.7));
        Assert.Equal(Visibility.Visible, window.PreviewStartMarker.Visibility);
        Assert.Equal((double)407.4f, window.PreviewStartCircle.Center.Y);
        Commit(window, MouseButton.Left);
        Assert.Equal(410, search.StartX);
        Assert.Equal((double)407.4f, search.StartY);
        Assert.Equal("407.399993896484375", CoordinateText.Exact(search.StartY));

        window.SnapToFree.IsChecked = false;
        Select(window, MouseButton.Left, new MapPick(410, 407.7));
        Commit(window, MouseButton.Left);
        Assert.Equal(407.7, search.StartY);
        window.SnapToFree.IsChecked = true;
        Select(window, MouseButton.Left, new MapPick(410, 407.7));
        Commit(window, MouseButton.Left);
        Assert.Equal((double)407.4f, search.StartY);

        Select(window, MouseButton.Left, new MapPick(430, 407.7));
        Cancel(window);
        Assert.Equal(410, search.StartX);
        Assert.Null(Field(window, "selection").GetValue(window));

        Select(window, MouseButton.Left, new MapPick(430, 407.7));
        Assert.True(window.MapHost.CaptureMouse());
        window.MapHost.ReleaseMouseCapture();
        Assert.Null(Field(window, "selection").GetValue(window));
        Assert.Equal(410, search.StartX);

        Select(window, MouseButton.Right, new MapPick(480, 347.9));
        Commit(window, MouseButton.Right);
        Assert.Equal(480, search.GoalX);
        Assert.Equal(347, search.GoalY);
        (search.StartX, search.StartY, search.GoalX, search.GoalY) = (410, (double)407.4f, 476, 343);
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
        alignment.StartBox.Text = "407.4";
        alignment.TargetBox.Text = ".49";
        alignment.Show();
        Assert.Contains("407.399993896484375", alignment.Actual.Text);
        Assert.Contains("407.489990234375", alignment.Actual.Text);
        Capture(alignment, "precision-wpf-alignment");
        alignment.Close();
    });

    private static void LoadMap(MainWindow window) =>
        Call(window, "ShowMap", Parser.Parse(File.ReadAllText(MapPath)), "tomo.jmap");

    private static void Select(MainWindow window, MouseButton button, MapPick pick)
    {
        var selection = Call(window, "CreateSelection", button, pick);
        Field(window, "selection").SetValue(window, selection);
        Call(window, "UpdateSelectionPreview");
    }

    private static void Commit(MainWindow window, MouseButton button)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button)
        {
            RoutedEvent = Mouse.MouseUpEvent,
            Source = window.MapHost
        };
        Call(window, "MapUp", window.MapHost, args);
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

    private static FieldInfo Field(object target, string name) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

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
