using static Jump_Bruteforcer.UI.UiText;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer.Precision;

public partial class AlignmentWindow : Window
{
    private void Guide_Click(object sender, RoutedEventArgs e) => GuidePanel.ShowDialog(this, "alignment");

    private void Alignment_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F1) return;
        e.Handled = true;
        if (!e.IsRepeat) Guide_Click(sender, e);
    }

    private readonly CollisionMap map;
    private CancellationTokenSource? running;
    private string macro = "";
    private Func<string>? timings, statusText;

    private void SetStatus(Func<string> message)
    {
        statusText = message;
        Status.Text = message();
    }

    private void RefreshLanguage()
    {
        if (!ParseY(StartBox.Text, TargetBox.Text, out _, out _)) Actual.Text = T("Align.Decimal");
        if (statusText != null) Status.Text = statusText();
        Timing.Items.Refresh();
    }
    private FrameTrack? track;

    internal AlignmentWindow(CollisionMap map, int x, double start)
    {
        this.map = map;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        XBox.Text = x.ToString(CultureInfo.InvariantCulture);
        StartBox.Text = CoordinateText.Exact(start);
        Loaded += (_, _) => TargetBox.Focus();
        UiText.Instance.Changed += RefreshLanguage;
        Closed += (_, _) =>
        {
            UiText.Instance.Changed -= RefreshLanguage;
            running?.Cancel();
        };
    }

    internal static bool ParseY(string startText, string targetText, out float start, out float target)
    {
        start = target = float.NaN;
        if (!double.TryParse(startText, NumberStyles.Float, CultureInfo.InvariantCulture, out double a) ||
            !double.TryParse(targetText, NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
            return false;
        start = (float)a;
        if (b >= 0 && b < 1) b += Math.Floor(a);
        target = (float)b;
        return float.IsFinite(start) && float.IsFinite(target);
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (CopyMacro == null) return;
        bool valid = ParseY(StartBox.Text, TargetBox.Text, out float start, out float target);
        Actual.Text = valid
            ? $"Float32     {AlignmentSolver.FormatY(start)}  →  {AlignmentSolver.FormatY(target)}"
            : T("Align.Decimal");
        SolveButton.IsEnabled = valid && int.TryParse(XBox.Text, out _);
        SetStatus(() => T("Align.Prompt"));
        Timing.ItemsSource = null;
        track = null;
        InspectButton.IsEnabled = false;
        Notation.Clear();
        CopySteps.IsEnabled = CopyMacro.IsEnabled = false;
        timings = null;
        macro = "";
    }

    private async void Solve_Click(object sender, RoutedEventArgs e)
    {
        if (running != null || !int.TryParse(XBox.Text, out int x) ||
            !ParseY(StartBox.Text, TargetBox.Text, out float start, out float target)) return;
        bool restOnly = RestOnly.IsChecked == true;
        Changed(sender, e);
        Fields.IsEnabled = RestOnly.IsEnabled = SolveButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        using var request = new CancellationTokenSource();
        running = request;
        var progress = new Progress<AlignmentProgress>(p =>
        {
            if (running == request && !request.IsCancellationRequested)
                SetStatus(() => T("Align.Progress", p.Presses, p.Explored));
        });
        try
        {
            var result = await Task.Run(() =>
                AlignmentSolver.Solve(map, x, start, target, restOnly, request.Token, progress));
            request.Token.ThrowIfCancellationRequested();
            if (result == null)
            {
                SetStatus(() => T("Align.Failure"));
                return;
            }
            string Unit() => result.Jumps.Count == 1 ? T("Align.JumpOne") : T("Align.JumpMany");
            SetStatus(() => result.Jumps.Count == 0 ? T("Align.Already") :
                T("Align.Success", result.Jumps.Count, Unit(), result.Inputs.Count));
            Timing.ItemsSource = result.Jumps;
            Notation.Text = result.Notation(restOnly);
            track = new FrameTrack(result, x, new AlignmentColumn(map, x, start, target), Notation.Text);
            InspectButton.IsEnabled = true;
            macro = SearchOutput.GetMacro(result.Inputs);
            timings = () =>
            {
                var text = new StringBuilder()
                    .AppendLine($"X={x}   Y={AlignmentSolver.FormatY(start)} → {AlignmentSolver.FormatY(target)}")
                    .AppendLine(Notation.Text).AppendLine(T("Align.Table"));
                foreach (var j in result.Jumps)
                    text.AppendLine($"{j.Number}\t{j.DisplayKind}\t{j.Press}\t{j.Release}\t{j.End}\t{j.ExactEndY}");
                return text.ToString();
            };
            CopySteps.IsEnabled = true;
            CopyMacro.IsEnabled = macro.Length > 0;
        }
        catch (OperationCanceledException) { SetStatus(() => T("Align.Cancel")); }
        catch (Exception ex) { SetStatus(() => ErrorText(ex)); }
        finally
        {
            running = null;
            Fields.IsEnabled = RestOnly.IsEnabled = SolveButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
        }
    }

    private void Inspect_Click(object sender, RoutedEventArgs e)
    {
        if (track == null || running != null) return;
        new FrameInspector(new[] { track }, 0, Title) { Owner = this }.ShowDialog();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => running?.Cancel();

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(sender == CopyMacro ? macro : timings!()); }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, T("Align.Clipboard"));
        }
    }
}
