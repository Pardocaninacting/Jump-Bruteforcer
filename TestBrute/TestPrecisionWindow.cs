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
        VerifyVineDisplay(window);
        LoadMap(window);
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        Assert.Equal(3, window.AdviceMode.Items.Count);
        Assert.Equal(1, window.AdviceMode.SelectedIndex);
        VerifyMapTools(window);
        var search = (Search)window.DataContext;
        Point floor = Screen(window, 410, 407.7);
        Assert.True(window.BeginSelection(MouseButton.Left, Screen(window, 430, 407.7)));
        window.MoveSelection(floor);
        Assert.True(window.MapHost.IsMouseCaptured);
        Assert.Equal(Visibility.Visible, window.PreviewStartMarker.Visibility);
        Assert.Equal((double)407.4f, window.PreviewStartCircle.Center.Y);
        Assert.Contains("X 410  XA 2", window.PixelLabel.Text);
        Assert.Contains("Start 407 · Free", window.GoalRowLabel.Text);
        Assert.NotEqual(410, search.StartX);
        Commit(window, MouseButton.Left, floor);
        Assert.Equal(410, search.StartX);
        Assert.Equal((double)407.4f, search.StartY);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(search.StartY, window.StartCircle.Center.Y);
        Assert.Equal("407.399993896484375", window.StartYField.Text);
        Assert.Equal("2", window.StartXA.Text);
        window.StartXField.SetCurrentValue(TextBox.TextProperty, "");
        Assert.Equal("—", window.StartXA.Text);
        window.StartXField.SetCurrentValue(TextBox.TextProperty, "411");
        Assert.Equal("0", window.StartXA.Text);
        window.StartXField.SetCurrentValue(TextBox.TextProperty, "410");
        foreach (var field in new[] { window.StartXField, window.GoalXField, window.GoalYField })
        {
            Assert.Equal(field.FontFamily, window.StartYField.FontFamily);
            Assert.Equal(field.FontSize, window.StartYField.FontSize);
            Assert.Equal(field.Padding, window.StartYField.Padding);
        }
        window.StartYField.Text = "407.";
        window.LanguagePicker.SelectedIndex = 1;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal("zh-CN", window.Language.GetSpecificCulture().Name);
        Assert.Equal(window.Language, window.Guide.Language);
        Assert.Equal("407.", window.StartYField.Text);
        Assert.StartsWith("Segoe UI, Microsoft YaHei UI", window.Status.FontFamily.Source);
        Assert.StartsWith("Consolas, Microsoft YaHei UI", window.SolutionText.FontFamily.Source);
        Assert.Equal(window.Status.FontFamily, window.Guide.Query.FontFamily);
        window.StartYField.Text = "invalid";
        window.StartYField.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Assert.True(Validation.GetHasError(window.StartYField));
        window.LanguagePicker.SelectedIndex = 0;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal("en-US", window.Language.GetSpecificCulture().Name);
        Assert.Equal("invalid", window.StartYField.Text);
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
        Assert.Equal("2", window.GoalXA.Text);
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
        Assert.True(inspector.Arrival.IsVisible);
        Call(inspector.Arrival, "OnClick");
        Assert.Equal(tracks[0].Timing!.Value.Arrival, tracks[0].Frame);
        inspector.Seek(0);
        Assert.Equal("Y · double", inspector.Format.Text);
        Assert.Equal("XA 2", inspector.XAValue.Text);
        Assert.Contains("407.399993896484375", inspector.YValue.Text);
        Capture(inspector, "precision-wpf-frames");
        var report = window.SolutionText.Text;
        var original = search.Strat;
        var inputs = search.Macro;
        inspector.Seek(1);
        window.LanguagePicker.SelectedIndex = 1;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal(window.Language, inspector.Language);
        Assert.Equal("Y · 双精度", inspector.Format.Text);
        Assert.Equal(1, tracks[0].Frame);
        Assert.Equal("逐帧看解", inspector.Title);
        Assert.Contains("总帧数", window.SolutionText.Text);
        Assert.Contains("自动", window.Status.Text);
        Assert.Equal(inputs, search.Macro);
        Assert.Same(search, window.DataContext);
        Assert.Equal(original, search.Strat);
        Assert.Same(tracks[0], inspector.Picker.SelectedItem);
        window.LanguagePicker.SelectedIndex = 0;
        Assert.Equal(report, window.SolutionText.Text);
        Assert.Equal("Y · double", inspector.Format.Text);
        inspector.Close();

        // Arrival and rest must remain independently seekable across language and size changes.
        var columnMap = TestAlignment.Column();
        var solution = AlignmentSolver.Solve(columnMap, 385, 343.4f, 343.489990234375f)!;
        var column = new AlignmentColumn(columnMap, 385, 343.4f, 343.489990234375f);
        var preciseTrack = new FrameTrack(solution, 385, column, solution.Notation(false));
        var moments = new FrameInspector([preciseTrack], 0, "YA");
        moments.Show();
        Assert.True(moments.Arrival.IsVisible && moments.Settled.IsVisible);
        Call(moments.Arrival, "OnClick");
        Assert.Equal(32, preciseTrack.Frame);
        Assert.Contains("F032", moments.Arrival.Content.ToString());
        window.LanguagePicker.SelectedIndex = 1;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Contains("站稳", moments.Settled.Content.ToString());
        Call(moments.Settled, "OnClick");
        Assert.Equal(33, preciseTrack.Frame);
        Capture(moments, "goal-times-zh");
        window.LanguagePicker.SelectedIndex = 0;
        moments.Width = moments.MinWidth;
        moments.Height = moments.MinHeight;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Contains("Settled", moments.Settled.Content.ToString());
        Assert.True(moments.Settled.TranslatePoint(new Point(moments.Settled.ActualWidth, 0), moments.Plot).X <= moments.Plot.ActualWidth);
        Capture(moments, "goal-times-en");
        moments.Close();

        // Exercise the picker templates without depending on random alternative searches.
        var pair = new[] { new FrameTrack(search.Candidates[0]), new FrameTrack(search.Candidates[0]) };
        var compare = new FrameInspector(pair, 1, "tomo.jmap", window.ImageJMap.Source);
        compare.Show();
        compare.Filter.SelectedIndex = (int)FrameFilter.Change;
        compare.Seek(2);
        Call(compare.Compare, "OnClick");
        compare.SyncPicker.SelectedIndex = 1;
        window.LanguagePicker.SelectedIndex = 1;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal("结束对比", compare.Compare.Content);
        Assert.Equal(1, compare.Picker.SelectedIndex);
        Assert.Equal(1, compare.SyncPicker.SelectedIndex);
        Assert.Equal("第 1 跳", compare.SyncPicker.SelectedItem);
        Assert.Equal(2, pair[1].Frame);
        Assert.Equal(FrameFilter.Change, pair[1].Filter);
        Assert.Contains("次操作", pair[1].Label);
        window.LanguagePicker.SelectedIndex = 0;
        compare.Close();

        var alignment = new AlignmentWindow(search.CollisionMap, 410, search.StartY);
        Assert.Equal(window.StartYField.Text, alignment.StartBox.Text);
        alignment.TargetBox.Text = ".49";
        alignment.Show();
        Assert.Contains("407.399993896484375", alignment.Actual.Text);
        Assert.Contains("407.489990234375", alignment.Actual.Text);
        Capture(alignment, "precision-wpf-alignment");
        window.LanguagePicker.SelectedIndex = 1;
        Assert.Equal(window.Language, alignment.Language);
        Assert.Equal("定点调 YA", alignment.Title);
        Assert.Equal(".49", alignment.TargetBox.Text);
        Assert.Contains("407.489990234375", alignment.Actual.Text);
        Assert.Contains("站稳", alignment.Status.Text);
        alignment.XBox.Text = "-1";
        Call(alignment.SolveButton, "OnClick");
        for (int i = 0; i < 100 && alignment.CancelButton.IsEnabled; i++) await Task.Delay(10);
        Assert.Equal(TextCatalog.Chinese.Format("Error.X", Map.WIDTH - 1), alignment.Status.Text);
        window.LanguagePicker.SelectedIndex = 0;
        Assert.Equal(TextCatalog.English.Format("Error.X", Map.WIDTH - 1), alignment.Status.Text);
        Assert.Equal("-1", alignment.XBox.Text);
        alignment.Close();

        var macro = search.Macro;
        Select(window, MouseButton.Left, floor);
        Assert.Equal(macro, search.Macro);
        Assert.True(window.InspectButton.IsEnabled);

        var path = search.PlayerPath;
        var originalVisits = window.ImageHeatMap.Source;
        var saved = search.Candidates[0];
        Select(window, MouseButton.Left, Screen(window, 430, 407.7));
        Select(window, MouseButton.Right, Screen(window, 410, 408.8));
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.Equal((414, 410, 407), (search.StartX, search.GoalX, search.GoalY));
        Assert.Same(saved, search.Candidates[0]);
        Assert.Same(path, search.PlayerPath);
        Assert.Equal(macro, search.Macro);
        Assert.True(window.RestoreEndpoints.IsVisible && window.CopyMacroButton.IsEnabled);
        Assert.Equal(Visibility.Visible, window.OriginalStart.Visibility);
        Assert.Equal(410d, Canvas.GetLeft(window.OriginalStart));
        Assert.Equal((double)407.4f, Canvas.GetTop(window.OriginalStart));
        Assert.Equal(476d, Canvas.GetLeft(window.OriginalGoal));
        Assert.Same(originalVisits, window.ImageHeatMap.Source);
        Assert.Contains("407.399993896484375", window.RestoreEndpoints.ToolTip.ToString());
        window.StartYField.SetCurrentValue(TextBox.TextProperty, "invalid");
        window.StartYField.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Assert.True(Validation.GetHasError(window.StartYField));
        Call(window.RestoreEndpoints, "OnClick");
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.False(Validation.GetHasError(window.StartYField));
        Assert.False(window.RestoreEndpoints.IsVisible);
        Assert.Equal("407.399993896484375", window.StartYField.Text);
        Assert.Equal((410, 476, 343), (search.StartX, search.GoalX, search.GoalY));
        Assert.Equal(1d, window.SolutionPath.Opacity);
        Assert.Equal(macro, search.Macro);
        window.StartYField.SetCurrentValue(TextBox.TextProperty, "invalid");
        window.StartYField.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Assert.True(window.RestoreEndpoints.IsVisible);
        window.StartYField.SetCurrentValue(TextBox.TextProperty, "407.399993896484375");
        window.StartYField.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.False(window.RestoreEndpoints.IsVisible);
        search.StartY = 407.489990234375;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.True(window.RestoreEndpoints.IsVisible);
        Select(window, MouseButton.Left, floor);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.False(window.RestoreEndpoints.IsVisible);
        Assert.True(window.InspectButton.IsEnabled);
        Assert.Equal(macro, search.Macro);

        Assert.True(window.AutoPreset.IsChecked);
        Call(window, "ShowSettings", true);
        Assert.True(window.AutoSettings.IsVisible);
        Assert.False(window.LaunchAssist.IsVisible);
        Assert.Equal("1M", window.AutoFirst.Text);
        VerifyGuide(window);
        Assert.Equal(macro, search.Macro);
        Call(window, "ShowSettings", false);
        Call(window.StandardPreset, "OnClick");
        window.UpdateLayout();
        Assert.True(window.StandardPreset.IsChecked);
        Assert.False(window.AutoPreset.IsChecked);
        VerifyOptionDependencies(window);
        VerifyNudgeCost(window);
        await VerifyPrecisionOptions(window);
        await VerifyAppleTiming(window);
        await VerifySimpleRoute(window);
        await VerifySmallViewport(window);
        await VerifyBatchExport(window);
        await VerifyVineMode(window);
        await VerifySearchPanel(window);
    });

    private static void VerifyVineDisplay(MainWindow window)
    {
        var room = new Map(new()
        {
            new(160, 240, ObjectType.VineLeft), new(320, 240, ObjectType.VineRight),
            new(160, 272, ObjectType.VineLeft), new(160, 304, ObjectType.Block),
            new(320, 304, ObjectType.VineRight), new(320, 304, ObjectType.KillerBlock),
            new(600, 400, ObjectType.Apple), new(420, 200, ObjectType.PlayerStart)
        });
        foreach (var source in new[] { room.Bmp, room.AppleFrameB! })
        {
            var image = CollisionImage.ForDisplay(source, room.CollisionMap);
            uint Pixel(int x, int y)
            {
                uint[] pixel = new uint[1];
                image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
                return pixel[0];
            }
            Assert.NotEqual(0u, Pixel(184, 250));
            Assert.Equal(Pixel(184, 250), Pixel(327, 250));
            Assert.Equal(Pixel(184, 250), Pixel(184, 275));
            Assert.Equal(0u, Pixel(160, 250));
            Assert.Equal(0u, Pixel(350, 250));
            Assert.Equal(0u, Pixel(437, 223));
            // Both faces remain visible inside a solid or killer, without
            // covering the collision boundary or spilling into free space.
            Assert.Equal(0xff384043u, Pixel(190, 310));
            Assert.Equal(0xff78d986u, Pixel(195, 310));
            Assert.Equal(0xff8f999bu, Pixel(196, 310));
            Assert.Equal(0u, Pixel(197, 310));
            Assert.Equal(0xff78d986u, Pixel(316, 310));
            Assert.Equal(0xffef695eu, Pixel(315, 310));
            Assert.Equal(0u, Pixel(314, 310));
        }
        Assert.Equal(CollisionType.None, room.CollisionMap.Collision[190, 250]);
        Assert.Equal(VineDistance.INSIDE, room.CollisionMap.GetVineDistance(190, 250, ObjectType.VineLeft, true));
        Call(window, "ShowMap", new Map(new()
        {
            new(160, 240, ObjectType.VineLeft), new(320, 240, ObjectType.VineRight)
        }), "vine.jmap");
        window.UpdateLayout();
        Assert.True(window.MazePreset.IsVisible);
        Assert.False(window.AdvicePanel.IsVisible);
        Assert.True(window.BeginSelection(MouseButton.Left, Screen(window, 197, 250)));
        Assert.Contains("Vine →", window.CellLabel.Text);
        window.MoveSelection(Screen(window, 314, 250));
        Assert.Contains("Vine ←", window.CellLabel.Text);
        window.MoveSelection(Screen(window, 300, 250));
        Assert.DoesNotContain("Vine", window.CellLabel.Text);
        Call(window, "CancelSelection");
    }

    private static void VerifyMapTools(MainWindow window)
    {
        void Click(Button button)
        {
            Assert.True(button.IsVisible && button.IsEnabled, button.Name);
            Call(button, "OnClick");
            window.UpdateLayout();
        }
        var floor = new Waypoint(400, 407, 420, 407, 1, true);
        var proposal = new Proposal(floor, new(450, 350, 480, 350), 410, 407, 1, 2, 4, 10, .5);
        Call(window, "PresentAdvice", new Advice(proposal, 100, 1, "", ""));
        window.UpdateLayout();
        Assert.False(window.ViaPick.IsVisible || window.WallsButton.IsVisible ||
            window.AdviceBar.IsVisible || window.ViaShape.IsVisible || window.ViaArrow.IsVisible);

        Click(window.AnalysisButton);
        Assert.True(window.ViaPick.IsVisible && window.AdviceBar.IsVisible && window.ViaShape.IsVisible);
        Click(window.WallsButton);
        Assert.True(window.WallBar.IsVisible);
        Click(window.AnalysisButton);
        Assert.False(window.WallBar.IsVisible || window.ViaShape.IsVisible);
        Assert.Empty(window.WallOverlay.Children);

        Click(window.AnalysisButton);
        Click(window.AdvicePin);
        Click(window.AnalysisButton);
        Assert.True(window.ViaBar.IsVisible && window.ViaShape.IsVisible);
        Click(window.ViaClear);
        Assert.False(window.ViaBar.IsVisible || window.ViaShape.IsVisible);
        Click(window.AnalysisButton);
        Click(window.ViaPick);
        Assert.True(window.ViaHint.IsVisible);
        Click(window.AnalysisButton);
        Assert.False(window.ViaHint.IsVisible);
    }

    private static void VerifyGuide(MainWindow window)
    {
        var guide = window.Guide;
        void Press(UIElement control, Key k)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, k)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            control.RaiseEvent(args);
            Assert.True(args.Handled);
        }

        bool chinese = GuideCatalog.UseChinese;
        try
        {
            Assert.Equal("limits", GuidePanel.GetTopic(window.AutoFirst));
            Assert.Equal("launch", GuidePanel.GetTopic(window.LaunchAssist));
            Assert.Equal("scale", GuidePanel.GetTopic(window.RetryYScale));
            Assert.Equal("apple", GuidePanel.GetTopic(window.ApplePicker));
            Assert.Equal("alternatives", GuidePanel.GetTopic(window.RouteCount));
            Assert.Equal("weight", GuidePanel.GetTopic(window.FirstWeight));
            Assert.Equal("multi", GuidePanel.GetTopic(window.MultiRetry));
            window.AutoFirst.Text = "invalid";
            Press(window.AutoFirst, Key.F1);
            window.UpdateLayout();
            Assert.True(guide.IsVisible && window.AutoSettings.IsVisible && window.RunSettings.IsVisible);
            Assert.False(window.MapColumn.IsVisible);
            Assert.Equal("limits", Assert.IsType<GuideTopic>(guide.Entries.Items[0]).Id);
            Press(guide.Query, Key.F5);
            Assert.True(window.ParameterError.IsVisible);
            Assert.Equal("invalid", window.AutoFirst.Text);
            guide.Query.Text = "Sec";
            guide.Query.Text = "Sections";
            Call(chinese ? guide.English : guide.Chinese, "OnClick");
            Assert.Equal("Sections", guide.Query.Text);
            Assert.Equal("sections", Assert.IsType<GuideTopic>(guide.Entries.Items[0]).Id);
            Assert.NotEqual(chinese, GuideCatalog.UseChinese);
            Assert.Equal(chinese ? 0 : 1, window.LanguagePicker.SelectedIndex);
            Assert.True(window.ParameterError.IsVisible);
            Assert.Equal(UiText.T("Error.Count"), window.ParameterError.Text);
            Assert.Equal("invalid", window.AutoFirst.Text);
            guide.Query.Text = "not-in-guide";
            Assert.True(guide.Empty.IsVisible);
            Call(guide.ClearQuery, "OnClick");
            Assert.Equal(GuideCatalog.English.Groups.Length, guide.Groups.Items.Count);
            Press(guide.Query, Key.Escape);
            Assert.True(window.MapColumn.IsVisible && window.SettingsPanel.IsVisible);
            Assert.False(guide.IsVisible);
            Assert.Equal("invalid", window.AutoFirst.Text);
            window.AutoFirst.Text = "1M";
            Assert.False(window.ParameterError.IsVisible);
        }
        finally { GuideCatalog.UseChinese = chinese; }
    }

    private static async Task VerifySearchPanel(MainWindow window)
    {
        // Exercise ToggleButton.OnClick as well as the handlers and two-way bindings.
        static void Click(Control button)
        {
            Assert.True(button.IsVisible && button.IsEnabled, button.Name);
            Call(button, "OnClick");
            button.UpdateLayout();
        }

        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Call(window, "ShowMap", new Map(new()
        {
            new(160, 240, ObjectType.VineLeft), new(600, 400, ObjectType.Apple)
        }), "vines-and-apples.jmap");
        var model = (Search)window.DataContext;
        model.FirstPassBudget = 12_000_000;
        (model.StartX, model.StartY, model.GoalX, model.GoalY) = (197, 242, 212, 233);
        model.StartingVSpeed = 1.5;
        window.ApplePicker.SelectedIndex = 14;
        window.SnapGoal.IsChecked = false;
        window.UpdateLayout();
        Click(window.StandardPreset);
        Assert.Equal("No state limit", window.BudgetLabel.Text);
        Assert.True(window.RunButton.TranslatePoint(new Point(0, window.RunButton.ActualHeight),
            window.Sidebar).Y <= window.Sidebar.ActualHeight);
        Call(window, "SetBusy", true);
        Call(window, "ShowProgress", new SearchPhase("Progress.Apple"), 3000);
        Assert.False(window.BudgetTrack.IsVisible);
        Assert.Contains("no state limit", window.ProgressNote.Text);
        Assert.True(window.LanguagePicker.IsEnabled);
        window.LanguagePicker.SelectedIndex = 1;
        Assert.Contains("苹果相位", window.PhaseLabel.Text);
        Assert.Contains("不限状态数", window.ProgressNote.Text);
        Assert.Equal("取消搜索", window.CancelSearch.Content);
        Assert.False(window.Toolbar.IsEnabled);
        window.LanguagePicker.SelectedIndex = 0;
        Assert.False(window.OpenSettings.IsEnabled);
        Click(window.CancelSearch);
        Assert.False(window.CancelSearch.IsEnabled);
        Call(window, "SetBusy", false);

        Click(window.UseSuggestedPreset);
        Assert.True(window.MazePreset.IsChecked);
        Assert.False(window.AdvicePanel.IsVisible);
        Assert.True(model.UseFloat32 && model.UseJtoolPhysics && model.RetryMultiState);
        Assert.True(model.PreferConcise && !model.DisableCactus && !model.AllowNudge);
        Assert.False(model.UseLayeredBfs || model.CollectEqualSolutions || model.RetryPrecision);
        Assert.Equal((197, 242d, 212, 233), (model.StartX, model.StartY, model.GoalX, model.GoalY));
        Assert.Equal(1.5, model.StartingVSpeed);
        Assert.Equal(14, model.AppleStart);
        Assert.False(window.SnapGoal.IsChecked);
        Assert.Equal("150M states", window.BudgetLabel.Text);
        model.StartingVSpeed = 0;
        Click(window.OpenSettings);
        Assert.False(window.LaunchAssist.IsEnabled);
        Assert.Contains("vine", window.StrategyNote.Text);
        Click(window.PrecisionRetry);
        Assert.True(model.RetryPrecision && !model.RetryMultiState);
        Click(window.MultiRetry);
        Assert.True(model.RetryMultiState && !model.RetryPrecision);
        Click(window.NoRetry);
        Assert.False(model.RetryMultiState || model.RetryPrecision);
        Click(window.NoCactus);
        Click(window.DoneSettings);
        Assert.True(window.CustomLabel.IsVisible);
        Assert.False(window.MazePreset.IsChecked);
        Click(window.OpenSettings);
        Click(window.ResetOptions);
        Click(window.DoneSettings);
        Assert.True(window.StandardPreset.IsChecked);
        Assert.False(model.DisableCactus);
        Assert.Equal(14, model.AppleStart);
        Click(window.FinePreset);
        Assert.True(model.UseFloat32 && model.RetryPrecision && !model.UseJtoolPhysics);
        Assert.Equal("4M states", window.BudgetLabel.Text);
        Assert.False(model.AllowNudge || model.AlignLaunch);
        Assert.Equal(3, model.HeuristicWeight);

        Click(window.MazePreset);
        Call(window, "SetBusy", true);
        Call(window, "ShowProgress", new SearchPhase("Progress.Multi"), 75_000_000);
        Assert.True(window.BudgetTrack.IsVisible);
        Assert.Equal(0.5, window.BudgetFill.ScaleX);
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        Call(window, "SetBusy", false);
        window.UpdateLayout();
        Assert.True(window.MazePreset.IsChecked);
        Assert.True(window.SolutionText.IsVisible);
        Click(window.BackToSetup);
        Assert.True(window.RunButton.IsVisible);
        Click(window.ExpandResult);
        Assert.False(window.RoutePanel.IsVisible);
        Assert.True(window.CopyMacroButton.IsEnabled);
        Click(window.BackToSetup);
        // A hidden result pane must keep its size while progress is visible. A completed
        // run at the same window size should reveal the inputs without another resize.
        window.Width = 1256;
        window.Height = 828;
        window.UpdateLayout();
        Call(window, "SetBusy", true);
        Call(window, "ClearResult");
        window.UpdateLayout();
        Assert.False(window.SolutionPanel.IsVisible);
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        Call(window, "SetBusy", false);
        window.UpdateLayout();
        Assert.True(window.SolutionText.IsVisible && window.SolutionText.ActualHeight > 0);
        Assert.True(window.RunButton.IsVisible);
        Assert.NotEmpty(window.SolutionText.Text);
        Click(window.OpenSettings);
        Click(window.DoneSettings);
        Assert.True(window.SolutionText.IsVisible);
        Click(window.StandardPreset);
        Assert.False(window.CopyMacroButton.IsEnabled);
        void PressF5()
        {
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.F5)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            window.RaiseEvent(key);
            Assert.True(key.Handled);
        }

        async Task WaitForResult()
        {
            for (int i = 0; window.CancelSearch.IsVisible && i < 500; i++) await Task.Delay(10);
            Assert.False(window.CancelSearch.IsVisible);
            window.UpdateLayout();
            Assert.True(window.RunButton.IsVisible);
        }

        Click(window.OpenSettings);
        Click(window.TuningTab);
        Click(window.MultiPass);
        window.TotalLimit.Text = "2k";
        Assert.True(window.ParameterError.IsVisible);
        PressF5();
        Assert.True(window.SettingsPanel.IsVisible);
        Assert.False(window.CancelSearch.IsVisible);
        window.PassLimit.Text = "1";
        window.FirstWeight.Text = "4";
        window.RetryWeight.Text = "3";
        Click(window.AutomaticGrid);
        window.RetryYScale.Text = "85";
        window.RetryVScale.Text = "8";
        window.Slots.SelectedIndex = 1;
        Click(window.GeneralTab);
        if (window.VineMode.IsChecked != true) Click(window.VineMode);
        Click(window.FloatPhysics);
        Click(window.RunSettings);
        await WaitForResult();
        model = (Search)window.DataContext;
        Assert.Equal(2000, model.MultiStateBudget);
        Assert.True(model.Retried);
        Assert.Equal(1, model.FirstPassVisited);
        Assert.Equal(2, model.Tuning.Slots);
        Assert.Equal(4, model.HeuristicWeight);
        Assert.Equal(new StateGrid(85, 8), model.RetryGrid);
        Assert.True(window.CopyMacroButton.IsEnabled);
        Click(window.OpenSettings);
        Click(window.TuningTab);
        Assert.Equal("85", window.RetryYScale.Text);
        Click(window.ResetOptions);
        Assert.Equal(SearchTuning.Default, model.Tuning);
        Assert.True(model.UseFloat32 && model.UseJtoolPhysics && model.RetryMultiState);
        Click(window.SinglePass);
        window.TotalLimit.Focus();
        window.TotalLimit.Text = "3";
        PressF5();
        await WaitForResult();
        model = (Search)window.DataContext;
        Assert.True(model.BudgetReached);
        Assert.Equal("3", model.NodesVisited);
        Assert.Contains("First pass", window.SolutionText.Text);
        Assert.DoesNotContain("Fine retry", window.SolutionText.Text);
        window.LanguagePicker.SelectedIndex = 1;
        Assert.Contains("首轮搜索", window.SolutionText.Text);
        Assert.Contains("达到状态数上限", window.Status.Text);
        Assert.Equal(14, window.ApplePicker.SelectedIndex);
        window.LanguagePicker.SelectedIndex = 0;
        Assert.False(window.CopyMacroButton.IsEnabled);
        Click(window.OpenSettings);
        Assert.True(window.TuningScroll.IsVisible);
        Assert.Equal("3", window.TotalLimit.Text);
        if (window.TotalLimit.IsKeyboardFocused) Assert.Equal("3", window.TotalLimit.SelectedText);
        Click(window.CollectRoutes);
        window.RouteCount.Text = "5";
        Assert.Equal(5, model.CandidateCount);
        Assert.False(window.MultiPass.IsEnabled);
        Click(window.CollectRoutes);
        Assert.Equal(1, model.CandidateCount);
        Click(window.GeneralTab);
        Click(window.ResetOptions);
        Click(window.DoneSettings);
        Call(window, "ShowMap", TestAppleClock.Tunnel(), "apple.jmap");
        Assert.False(window.MazePreset.IsVisible || window.AdvicePanel.IsVisible);
        Click(window.FinePreset);
        Assert.True(model.AlignLaunch);
        Assert.False(model.AllowNudge || model.CanNudgeSetup);
        Click(window.StandardPreset);
        Call(window, "ShowMap", new Map(new() { new(224, 256, ObjectType.Block) }), "plain.jmap");
        Click(window.FinePreset);
        Click(window.OpenSettings);
        Assert.True(window.LaunchAssist.IsChecked);
        Assert.True(window.Nudge.IsChecked);
        Assert.Equal(3, window.NudgeCost.SelectedIndex);
        Assert.True(((ComboBoxItem)window.NudgeCost.Items[3]).IsEnabled);
        Click(window.TuningTab);
        Assert.Equal("4M", window.TotalLimit.Text);
        Assert.Equal("3", window.FirstWeight.Text);
        Assert.Equal("3", window.RetryWeight.Text);
        window.FirstWeight.Text = "1";
        Assert.False(window.FinePreset.IsChecked);
        window.FirstWeight.Text = "3";
        Assert.True(window.FinePreset.IsChecked);
        Click(window.GeneralTab);
        Click(window.LaunchAssist);
        Assert.False(window.Nudge.IsChecked);
        Assert.False(((ComboBoxItem)window.NudgeCost.Items[3]).IsEnabled);
        Click(window.ResetOptions);
        Click(window.DoneSettings);
        Assert.True(window.StandardPreset.IsChecked);

        // Optional local maps exercise the same preset and F5 path as an imported room.
        foreach (string file in new[] { "0.jmap", "0_1.jmap" })
        {
            var path = Path.Combine(Path.GetDirectoryName(MapPath)!, "high_precision", file);
            if (!File.Exists(path)) continue;
            var room = Parser.Parse(File.ReadAllText(path));
            Call(window, "ShowMap", room, "renamed.jmap");
            Click(window.FinePreset);
            PressF5();
            await WaitForResult();
            model = (Search)window.DataContext;
            var route = Assert.Single(model.Candidates);
            Assert.Equal(room.PlayerStart, (model.StartX, model.StartY));
            Assert.Equal(room.Warp, (model.GoalX, model.GoalY));
            Assert.True(window.FinePreset.IsChecked);
            Assert.Contains($"Aligned F{model.LaunchFrames}", window.SolutionText.Text);
            var nudges = route.Inputs.Select((key, i) => (key, i))
                .Where(t => (t.key & (Input.NudgeLeft | Input.NudgeRight)) != 0).ToArray();
            if (file == "0.jmap") Assert.Empty(nudges);
            else Assert.True(Assert.Single(nudges).i < model.LaunchFrames);
            Click(window.StandardPreset);
        }
    }

    private static async Task VerifyVineMode(MainWindow window)
    {
        Assert.Equal(Visibility.Collapsed, window.VineMode.Visibility);
        var room = new Map(new() { new(160, 240, ObjectType.VineLeft) });
        Call(window, "ShowMap", room, "vine.jmap");
        var model = (Search)window.DataContext;
        (model.StartX, model.StartY, model.GoalX, model.GoalY) = (197, 242, 212, 233);
        model.StartingVSpeed = 0;
        model.UseFloat32 = true;
        Assert.Equal(Visibility.Visible, window.VineMode.Visibility);
        Assert.False(window.VineMode.IsChecked);
        window.VineMode.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.True(model.CollisionMap.JtoolVines);
        model.FirstPassBudget = 1;
        window.MultiRetry.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        Assert.True(model.RetryMultiState);
        Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
        model = (Search)window.DataContext;
        Assert.True(model.CollisionMap.JtoolVines);
        Assert.Equal(Input.Right | Input.Jump, Assert.Single(model.Candidates[0].Inputs));
        Assert.Contains("Jtool GMS physics", window.Status.Text);
        Assert.Contains("multi-state retry", window.Status.Text);
        Assert.True(model.Retried);
        window.PrecisionRetry.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        Assert.False(window.MultiRetry.IsChecked);
        window.MultiRetry.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        Assert.False(window.PrecisionRetry.IsChecked);
        window.Alternatives.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        Assert.False(window.MultiRetry.IsChecked);
        Assert.False(window.MultiRetry.IsEnabled);
        Assert.Contains("alternative routes", Assert.IsType<string>(window.MultiRetry.ToolTip));
        window.VineMode.SetCurrentValue(CheckBox.IsCheckedProperty, false);
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Assert.False(model.CollisionMap.JtoolVines);
        Assert.False(window.CopyMacroButton.IsEnabled);
    }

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
        window.LanguagePicker.SelectedIndex = 1;
        Assert.Equal("苹果 15 · B", inspector.AppleReadout.Text);
        Assert.Contains("可用起始相位", window.SolutionText.Text);
        Assert.Contains("14–28", window.SolutionText.Text);
        Assert.Same(b, inspector.Plot.MapImage);
        window.LanguagePicker.SelectedIndex = 0;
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
        Call(window, "ShowSettings", true);
        Assert.True(window.LaunchAssist.IsVisible);
        Call(window, "ShowSettings", false);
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
        string full = Path.Combine(maps, "high_precision", "0_1.jmap");
        if (File.Exists(full))
        {
            var map = Parser.Parse(File.ReadAllText(full));
            Call(window, "ShowMap", map, "0_1.jmap");
            window.LaunchAssist.IsChecked = true;
            window.Nudge.IsChecked = true;
            window.NudgeCost.SelectedIndex = 1;
            try
            {
                Assert.True(await (Task<bool>)Call(window, "SolveAsync", CancellationToken.None, "")!);
                model = (Search)window.DataContext;
                var route = Assert.Single(model.Candidates);
                Assert.Equal(new Point(map.PlayerStart.Item1, map.PlayerStart.Item2), route.Points[0]);
                Assert.Equal(map.Warp, (model.GoalX, model.GoalY));
                Assert.Equal(385, model.LaunchX);
                Assert.Equal(343.489990234375, model.LaunchY);
                Assert.Equal(new Point(385, 343.489990234375), route.Points[model.LaunchFrames]);
                Assert.Contains("X 385", window.Status.Text);
                Assert.True(window.CopyMacroButton.IsEnabled && window.InspectButton.IsEnabled);
                Assert.InRange(route.Frames, 1, 262);
                for (int i = 0; i <= route.Frames; i++)
                    Assert.Equal(i == route.Frames, map.CollisionMap.onWarp((int)route.Points[i].X, route.Points[i].Y));
                window.MapView.IsChecked = true;
                Capture(window, "full-approach");
            }
            finally { window.Nudge.IsChecked = false; }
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
        Call(window, "ShowSettings", true);
        Capture(window, "precision-options-optimal");
        Call(window, "ShowSettings", false);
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
            // Load the window resources without applying or changing the user's language preference.
            Application app = Application.Current ?? new Application();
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
