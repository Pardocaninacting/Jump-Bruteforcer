using static Jump_Bruteforcer.UI.UiText;
using Jump_Bruteforcer.Precision;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jump_Bruteforcer.UI;

public partial class FrameInspector : Window
{
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch elapsed = new();
    private readonly FrameTrack[] tracks;
    private readonly ImageSource? mapA, mapB;
    private double pending;
    private bool fullMap;
    private FrameTrack track = null!;
    private RouteComparison? comparison;
    private (int Frame, FrameFilter Filter)[]? savedViews;
    private int[] offsets = Array.Empty<int>();
    internal int SelectedTrack => Array.IndexOf(tracks, track);
    private static readonly int[] Rates = { 5, 10, 25, 50 };
    private static readonly Geometry PlayShape = Geometry.Parse("M32,16 L0,32 L0,0 Z");
    private static readonly Geometry PauseShape = Geometry.Parse("M2,0 H12 V32 H2 Z M20,0 H30 V32 H20 Z");

    internal FrameInspector(FrameTrack[] routes, int index, string file, ImageSource? map = null, ImageSource? second = null)
    {
        InitializeComponent();
        tracks = routes;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        FileLabel.Text = file;
        mapA = map;
        mapB = second;
        Plot.MapImage = Loupe.MapImage = map;
        Loupe.IsDetail = true;
        Plot.Seek = Tape.Seek = Seek;
        clock.Tick += Tick;
        PreviewMouseDown += (_, _) =>
        {
            if (FrameEditor.IsVisible && !FrameEditor.IsMouseOver) CloseEditor();
        };
        Deactivated += (_, _) => Stop();
        UiText.Instance.Changed += RefreshLanguage;
        Closed += (_, _) =>
        {
            UiText.Instance.Changed -= RefreshLanguage;
            Stop();
            RestoreViews();
        };
        Compare.Visibility = Picker.Visibility = routes.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        Picker.ItemsSource = routes;
        Picker.SelectedIndex = index;
    }

    private void RouteChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Picker.SelectedItem is not FrameTrack current) return;
        Stop();
        track = current;
        bool precise = track.Alignment != null;
        Fit.Visibility = Layers.Visibility = precise ? Visibility.Collapsed : Visibility.Visible;
        Notation.Visibility = precise ? Visibility.Visible : Visibility.Collapsed;
        RefreshTrackText();
        Plot.SetTrack(track);
        Loupe.SetTrack(track);
        Tape.Track = track;
        if (savedViews != null) PopulateReferences();
        AdjustLayout();
        Total.Text = "/ " + track.Count.ToString("D3");
        Filter.SelectedIndex = (int)track.Filter;
        Play.IsEnabled = track.Count != 0;
        Refresh();
    }

    private void RefreshLanguage()
    {
        RefreshTrackText();
        Compare.Content = savedViews == null ? T("Frame.Compare") : T("Frame.StopCompare");
        Fit.Content = fullMap ? T("Frame.Fit") : T("Frame.Full");
        ActionLabel.Text = clock.IsEnabled ? T("Frame.Pause") : T("Frame.Play");
        if (savedViews != null) SetOffsets();
        else Refresh();
        Plot.InvalidateVisual();
        Loupe.InvalidateVisual();
        Tape.InvalidateVisual();
    }

    private void RefreshTrackText()
    {
        bool precise = track.Alignment != null;
        if (precise && Owner is Window owner) FileLabel.Text = owner.Title;
        Notation.Text = string.IsNullOrEmpty(track.Label) ? T("Frame.Rest") : track.Label;
        Notation.ToolTip = Notation.Text;
        Format.Text = track.Physics == PhysicsMode.Float32 ? T("Frame.Float") : T("Frame.Double");
        GoalLabel.Text = precise ? T("Frame.Target") + AlignmentSolver.FormatY(track.Points[^1].Y) : T("Frame.End");
        GoalLabel.Visibility = precise || track.Timing == null ? Visibility.Visible : Visibility.Collapsed;
        Arrival.Visibility = Settled.Visibility = Visibility.Collapsed;
        if (track.Timing is { } timing)
        {
            Arrival.Visibility = Visibility.Visible;
            Arrival.Content = $"{ArrivalLabel(timing)}  F{timing.Arrival:D3}";
            Arrival.ToolTip = T(timing.Warp ? "Frame.WarpTip" : timing.Settled == null ? "Frame.UnsettledTip" :
                timing.Settled == timing.Arrival ? "Frame.SettledTip" : "Frame.ArrivalTip");
            if (timing.Settled is int rest && rest != timing.Arrival)
            {
                Settled.Visibility = Visibility.Visible;
                Settled.Content = $"{T("Frame.Settled")}  F{rest:D3}";
            }
        }
        if (track.Alignment is { } alignment)
            Summary.Text = alignment.Jumps.Count == 1 ? T("Frame.One") : T("Frame.Jumps", alignment.Jumps.Count);
        else
            Summary.Text = tracks.Length > 1 ? T("Frame.Routes", tracks.Length) : track.Label;
        Keys.Children.Clear();
        foreach (var key in track.Lanes)
        {
            Keys.Children.Add(new TextBlock
            {
                Text = FrameTape.Symbol(key), ToolTip = SearchOutput.GetInputName(key, Current),
                TextAlignment = TextAlignment.Center, FontSize = 17, FontWeight = FontWeights.Bold,
                Padding = new Thickness(0, 6, 0, 0), Margin = new Thickness(3, 0, 3, 0)
            });
        }
    }

    private static string ArrivalLabel(GoalTiming timing) => T(timing.Warp ? "Frame.Warp" :
        timing.Settled == null ? "Frame.Unsettled" :
        timing.Settled == timing.Arrival ? "Frame.ArrivedSettled" : "Frame.Arrival");

    private void SeekGoalMoment(object sender, RoutedEventArgs e)
    {
        if (track.Timing is not { } timing) return;
        Seek(sender == Settled && timing.Settled is int rest ? rest : timing.Arrival);
    }

    private void ToggleCompare(object sender, RoutedEventArgs e)
    {
        Stop();
        if (savedViews == null)
        {
            savedViews = tracks.Select(t => (t.Frame, t.Filter)).ToArray();
            CompareBar.Visibility = Visibility.Visible;
            Compare.Content = T("Frame.StopCompare");
            PopulateReferences();
        }
        else
        {
            RestoreViews();
            CompareBar.Visibility = Visibility.Collapsed;
            Compare.Content = T("Frame.Compare");
            comparison = null;
            Filter.SelectedIndex = (int)track.Filter;
            UpdateComparison();
        }
    }

    private void RestoreViews()
    {
        if (savedViews == null) return;
        for (int i = 0; i < tracks.Length; i++)
        {
            tracks[i].Seek(savedViews[i].Frame);
            tracks[i].SetFilter(savedViews[i].Filter);
        }
        savedViews = null;
    }

    private void PopulateReferences()
    {
        var previous = ReferencePicker.SelectedItem as FrameTrack;
        var available = tracks.Where(t => t != track).ToArray();
        ReferencePicker.SelectionChanged -= ReferenceChanged;
        ReferencePicker.ItemsSource = available;
        ReferencePicker.SelectedItem = previous != null && previous != track ? previous : available[0];
        ReferencePicker.SelectionChanged += ReferenceChanged;
        SetOffsets();
    }

    private void ReferenceChanged(object sender, SelectionChangedEventArgs e) => SetOffsets();

    private void SetOffsets()
    {
        if (ReferencePicker.SelectedItem is not FrameTrack reference) return;
        Stop();
        int selected = SyncPicker.SelectedIndex;
        offsets = RouteComparison.Offsets(track, reference);
        SyncPicker.SelectionChanged -= SyncChanged;
        SyncPicker.ItemsSource = Enumerable.Range(0, offsets.Length)
            .Select(i => i == 0 ? T("Frame.SyncTime") : T("Frame.SyncJump", i)).ToArray();
        SyncPicker.SelectedIndex = selected > 0 && selected < offsets.Length ? selected : 0;
        SyncPicker.SelectionChanged += SyncChanged;
        UpdateComparison();
    }

    private void SyncChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SyncPicker.SelectedIndex >= 0) UpdateComparison();
    }

    private void UpdateComparison()
    {
        Stop();
        if (savedViews != null && ReferencePicker.SelectedItem is FrameTrack reference)
        {
            comparison = new RouteComparison(track, reference, offsets[SyncPicker.SelectedIndex]);
            KeyDiff.IsEnabled = comparison.FirstInput.HasValue;
            PointDiff.IsEnabled = comparison.FirstPosition.HasValue;
            KeyDiff.Content = comparison.FirstInput is int k ? T("Frame.KeysAt", k) : T("Frame.KeysNone");
            PointDiff.Content = comparison.FirstPosition is int p ? T("Frame.XYAt", p) : T("Frame.XYNone");
        }
        Plot.SetTrack(track, comparison);
        Loupe.SetTrack(track, comparison);
        Tape.Comparison = comparison;
        AdjustLayout();
        Refresh();
    }

    private void Difference_Click(object sender, RoutedEventArgs e)
    {
        if ((sender == KeyDiff ? comparison?.FirstInput : comparison?.FirstPosition) is int frame)
            Seek(frame);
    }

    private void FilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (track == null || Filter.SelectedIndex < 0) return;
        Stop();
        track.SetFilter((FrameFilter)Filter.SelectedIndex);
        Refresh();
    }

    private void Refresh()
    {
        int f = track.Frame;
        if (track.AppleTick is byte tick)
        {
            AppleReadout.Visibility = Visibility.Visible;
            AppleReadout.Text = T("Frame.Apple", UiText.Tick(tick, Current));
            Plot.MapImage = Loupe.MapImage = AppleClock.IsB(tick) ? mapB ?? mapA : mapA;
        }
        if (comparison != null)
        {
            if (comparison.ReferenceFrame(f) is int other)
            {
                var reference = comparison.Reference;
                var pos = reference.Points[other];
                string symbols = string.Concat(reference.Lanes.Where(l => (reference.Keys(other) & l) != 0).Select(FrameTape.Symbol));
                ReferenceInfo.Text = $"F{other:D3}   X {pos.X}  XA {reference.XAlign(other)}  Y {CoordinateText.Exact(pos.Y)}   {(symbols.Length == 0 ? "—" : symbols)}";
            }
            else ReferenceInfo.Text = f + comparison.Offset < 0 ? T("Frame.Before") : T("Frame.After");
        }
        var keys = track.Keys(f);
        var point = track.Points[f];
        var previous = track.Points[Math.Max(0, f - 1)];
        int prev = track.Next(-1), next = track.Next(1);
        Previous.IsEnabled = prev != 0;
        Next.IsEnabled = next != 0;
        Back.IsEnabled = f > 0;
        Forward.IsEnabled = f < track.Count;
        Matches.Text = $"{track.EventsReached}/{track.Events.Length}";
        Digits.Frame = f;
        EventText.Text = f == 0 ? T("Frame.Initial") : SearchOutput.GetInputName(keys, Current);
        XValue.Text = "X " + point.X;
        int xa = track.XAlign(f);
        XAValue.Text = $"XA {xa}";
        XAValue.ToolTip = T("Frame.XATip");
        if (f > 0 && track.XAlign(f - 1) != xa)
        {
            string change = $"XA {track.XAlign(f - 1)} → {xa}";
            XAValue.ToolTip = change;
            EventText.Text = $"{change} · {EventText.Text}";
        }
        if (track.Alignment is { } result)
        {
            var state = result.Frames[f];
            YValue.Text = "Y " + AlignmentSolver.FormatY(state.Y);
            YValue.ToolTip = YValue.Text;
            var jump = result.Jumps.FirstOrDefault(j => j.End >= f);
            Horizontal.Text = f == 0 || jump == null ? T("Frame.Rest") : $"#{jump.Number} · {jump.DisplayKind}";
            Vertical.Text = $"VY {state.Speed:+0.######;-0.######;0} px/f";
            Vertical.ToolTip = state.Speed.ToString("R");
            if (point.Y == track.Points[^1].Y)
                EventText.Text = state.AtRest ? T("Frame.AtTarget") : T("Frame.Moving");
            else if (state.AtRest) EventText.Text = T("Frame.Rest");
        }
        else
        {
            YValue.Text = "Y " + CoordinateText.Exact(point.Y);
            YValue.ToolTip = YValue.Text;
            Horizontal.Text = $"ΔX {point.X - previous.X:+0;-0;0} px";
            Vertical.Text = $"ΔY {CoordinateText.Signed(point.Y - previous.Y)} px";
            Vertical.ToolTip = Vertical.Text;
            if (track.Timing is { } timing)
            {
                if (f == timing.Arrival) EventText.Text = ArrivalLabel(timing) + " · " + EventText.Text;
                else if (f == timing.Settled) EventText.Text = T("Frame.Settled") + " · " + EventText.Text;
            }
        }
        for (int i = 0; i < track.Lanes.Length; i++)
        {
            var key = (TextBlock)Keys.Children[i];
            bool down = (keys & track.Lanes[i]) != 0;
            key.Background = down ? FrameTape.LaneBrush(track.Lanes[i]) : (Brush)FindResource("ButtonFace");
            key.Foreground = (Brush)FindResource(down ? "Inset" : "Muted");
        }
        UpdateDisplay();
    }

    private void DisplayChanged(object sender, RoutedEventArgs e) => UpdateDisplay();

    private void LayoutChanged(object sender, SizeChangedEventArgs e) => AdjustLayout();

    private void AdjustLayout()
    {
        if (track == null) return;
        bool compact = Layout.ActualHeight < (comparison == null ? 670 : 720);
        ReadoutRow.Height = new GridLength(compact ? 58 : 76);
        KeysRow.Height = new GridLength(compact ? 42 : 48);
        Tape.Height = 26 + (compact ? 18 : 23) * (Tape.Lanes.Length + 1);
    }

    private void UpdateDisplay()
    {
        Plot.FullMap = fullMap;
        Plot.GridLines = Loupe.GridLines = GridLines.IsChecked == true;
        Plot.Heat = Loupe.Heat = Visits.IsChecked == true ? VisualizeSearch.stateMap :
            Heuristic.IsChecked == true ? VisualizeSearch.heuristicMap : null;
        Tape.ShowAll = All.IsChecked == true;
        Plot.InvalidateVisual();
        Loupe.InvalidateVisual();
        Tape.InvalidateVisual();
    }

    private void ToggleFit(object sender, RoutedEventArgs e)
    {
        fullMap = !fullMap;
        Fit.Content = fullMap ? T("Frame.Fit") : T("Frame.Full");
        UpdateDisplay();
    }

    internal void Seek(int frame)
    {
        Stop();
        track.Seek(frame);
        Refresh();
    }

    private void StepEvent(int direction)
    {
        int destination = track.Next(direction);
        if (destination != 0) Seek(destination);
    }

    private void Previous_Click(object sender, RoutedEventArgs e) => StepEvent(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => StepEvent(1);
    private void Back_Click(object sender, RoutedEventArgs e) => Seek(track.Frame - 1);
    private void Forward_Click(object sender, RoutedEventArgs e) => Seek(track.Frame + 1);

    private void Stop()
    {
        clock.Stop();
        elapsed.Reset();
        ActionLabel.Text = T("Frame.Play");
        PlayIcon.Data = PlayShape;
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (clock.IsEnabled || track.Count == 0) { Stop(); return; }
        if (track.Frame == track.Count) Seek(0);
        ActionLabel.Text = T("Frame.Pause");
        PlayIcon.Data = PauseShape;
        pending = 0;
        elapsed.Restart();
        clock.Start();
    }

    private void Tick(object? sender, EventArgs e)
    {
        pending += elapsed.Elapsed.TotalSeconds * Rates[Speed.SelectedIndex];
        elapsed.Restart();
        if (pending < 1) return;
        track.Seek(track.Frame + (int)pending);
        pending %= 1;
        if (track.Frame == track.Count) Stop();
        Refresh();
    }

    private void FrameGuide_Click(object sender, RoutedEventArgs e)
    {
        HelpOverlay.Visibility = Visibility.Collapsed;
        GuidePanel.ShowDialog(this, "frames");
    }

    private void ToggleHelp(object sender, RoutedEventArgs e)
    {
        Stop();
        HelpOverlay.Visibility = HelpOverlay.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        e.Handled = true;
    }

    private void BeginGoTo(object sender, RoutedEventArgs e)
    {
        Stop();
        FrameNumber.Text = $"F{track.Frame:D3}";
        FrameNumber.ClearValue(Control.BorderBrushProperty);
        Readout.Visibility = Visibility.Collapsed;
        FrameEditor.Visibility = Visibility.Visible;
        FrameNumber.Focus();
        FrameNumber.SelectAll();
        e.Handled = true;
    }

    private void CloseEditor()
    {
        FrameEditor.Visibility = Visibility.Collapsed;
        Readout.Visibility = Visibility.Visible;
    }

    private void EditorFocusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!FrameEditor.IsKeyboardFocusWithin) CloseEditor();
    }

    private void GoToFrame(object sender, RoutedEventArgs e)
    {
        if (!track.TryResolveFrame(FrameNumber.Text, out int destination))
        {
            FrameNumber.BorderBrush = (Brush)FindResource("ErrorColor");
            FrameNumber.Focus();
            FrameNumber.SelectAll();
            return;
        }
        CloseEditor();
        Seek(destination);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (FrameEditor.IsVisible)
        {
            if (e.Key == Key.Escape) CloseEditor();
            else if (e.Key == Key.Enter) GoToFrame(sender, e);
            else return;
            e.Handled = true;
            return;
        }
        if (Filter.IsDropDownOpen || Speed.IsDropDownOpen || Picker.IsDropDownOpen ||
            ReferencePicker.IsDropDownOpen || SyncPicker.IsDropDownOpen) return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.G && !HelpOverlay.IsVisible)
        {
            BeginGoTo(sender, e);
            return;
        }
        if ((Keyboard.Modifiers & ~ModifierKeys.Shift) != 0) return;
        bool help = e.Key == Key.F1 || (e.Key == Key.OemQuestion && Keyboard.Modifiers == ModifierKeys.Shift);
        if (help || HelpOverlay.Visibility == Visibility.Visible)
        {
            if (!e.IsRepeat && (help || e.Key == Key.Escape)) ToggleHelp(sender, e);
            e.Handled = true;
            return;
        }
        switch (e.Key)
        {
            case Key.Left:
            case Key.Right:
                int step = e.Key == Key.Right ? 1 : -1;
                if (Keyboard.Modifiers == ModifierKeys.Shift) StepEvent(step);
                else Seek(track.Frame + step);
                break;
            case Key.Space:
                if (!e.IsRepeat) Play_Click(sender, e);
                break;
            case Key.Home: Seek(0); break;
            case Key.End: Seek(track.Count); break;
            case Key.PageUp:
            case Key.PageDown:
                Picker.SelectedIndex = Math.Clamp(SelectedTrack + (e.Key == Key.PageUp ? -1 : 1), 0, tracks.Length - 1);
                break;
            default: return;
        }
        e.Handled = true;
    }
}
