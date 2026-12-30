using static Jump_Bruteforcer.UI.UiText;
using System.Windows;
using System.Windows.Media;
using static Jump_Bruteforcer.UI.FrameDrawing;

namespace Jump_Bruteforcer.UI;

public sealed class FrameTape : ScrubSurface
{
    private const double Labels = 88, Overview = 26;
    private static readonly Brush Stripe = FrameDrawing.Color(0x202628), Selected = FrameDrawing.Color(0x493821);
    internal FrameTrack Track { get; set; } = null!;
    internal RouteComparison? Comparison { get; set; }
    internal Input[] Lanes => Comparison is { } c && c.Reference.Lanes.Length > Track.Lanes.Length
        ? c.Reference.Lanes : Track.Lanes;
    internal bool ShowAll { get; set; }
    private int first, count;
    private bool draggingOverview;

    internal static string Symbol(Input key) => key switch
    {
        Input.Left => "←", Input.Right => "→", Input.Jump => "J", Input.Release => "R",
        Input.NudgeLeft => "A", Input.NudgeRight => "D", _ => ""
    };

    internal static Brush LaneBrush(Input key) =>
        key == Input.Jump ? Mint : key == Input.Release ? Coral : Blue;

    protected override int? Locate(Point point, bool start)
    {
        if (Track == null || count == 0 || ActualWidth <= Labels) return null;
        if (start)
        {
            if (point.X < Labels) return null;
            draggingOverview = point.Y >= ActualHeight - Overview;
        }
        double ratio = Math.Clamp((point.X - Labels) / (ActualWidth - Labels), 0, 1);
        return draggingOverview ? (int)Math.Round(Track.Count * ratio) : first + Math.Min(count - 1, (int)(count * ratio));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Track == null || ActualWidth < Labels + 28 || ActualHeight <= Overview) return;
        int n = Track.Count, frame = Track.Frame;
        double w = ActualWidth - Labels, h = ActualHeight - Overview, row = h / (Lanes.Length + 1);
        if (!IsMouseCaptured || draggingOverview)
        {
            count = ShowAll ? n + 1 : Math.Min(n + 1, 2 * (int)(w / 60) + 1);
            first = Math.Clamp(frame - count / 2, 0, n + 1 - count);
        }
        double cell = w / count;
        double dpi = Dpi;
        dc.Box(Background, 0, 0, ActualWidth, ActualHeight);
        dc.Box(Surface, 0, 0, Labels, ActualHeight);
        dc.Text(T("Tape.Frame"), 12, row / 2, Muted, dpi);
        for (int j = 0; j < Lanes.Length; j++)
        {
            var lane = Lanes[j];
            string caption = j < 4 ? SearchOutput.GetInputName(lane, Current) : T("Tape.Nudge");
            dc.Text(Symbol(lane) + " " + caption, 12, (1.5 + j) * row, LaneBrush(lane), dpi, size: 13);
        }

        int tick = cell >= 24 ? 1 : 5;
        while (tick * cell < 24) tick *= 2;
        for (int i = first; i < first + count; i++)
        {
            double x = Labels + (i - first) * cell;
            if (i == frame) dc.Box(Selected, x, 0, cell, h);
            else if ((i / 5) % 2 == 1 && cell >= 3) dc.Box(Stripe, x, 0, cell, h);
            if (cell > 5 || i % tick == 0) dc.Box(FrameDrawing.Grid, x, 0, 1, h);
            if (i == frame) dc.Box(Amber, x, 0, cell, row);
            Input keys = Track.Keys(i);
            int? referenceFrame = Comparison?.ReferenceFrame(i);
            Input other = referenceFrame is int b ? Comparison!.Reference.Keys(b) : Input.Neutral;
            double gap = cell >= 10 ? 1 : 0;
            double width = Math.Max(1, cell - gap);
            for (int j = 0; j < Lanes.Length; j++)
            {
                var lane = Lanes[j];
                double y = (j + 1) * row;
                if ((other & lane) != 0)
                    dc.Box(Blue, x + gap, y + row - 5, width, 4);
                if ((keys & lane) == 0) continue;
                double height = Math.Max(1, row - (Comparison == null ? 4 : 9));
                dc.Box(LaneBrush(lane), x + gap, y + 2, width, height);
                if (cell >= 18 && height >= 12) dc.Text(Symbol(lane), x + cell / 2, y + 2 + height / 2, Background, dpi, TextAlignment.Center, Math.Min(14, height - 1));
            }
        }
        for (int i = first; i < first + count; i++)
        {
            if (i % tick != 0 || (cell < 24 && Math.Abs(i - frame) * cell < 15)) continue;
            double x = Math.Clamp(Labels + (i - first + .5) * cell, Labels + 14, ActualWidth - 14);
            dc.Text(i.ToString(), x, row / 2, i == frame ? Background : i % 5 == 0 ? Ink : Muted, dpi, TextAlignment.Center, 11);
        }
        for (int j = 1; j <= Lanes.Length; j++) dc.Box(Background, 0, j * row - 1, ActualWidth, 1);
        dc.DrawRectangle(null, Pen(Amber, 1.5), new Rect(Labels + (frame - first) * cell, 0, cell, h));
        dc.Text($"{first:D3}–{first + count - 1:D3}", Labels / 2, h + Overview / 2, Muted, dpi, TextAlignment.Center, 11);
        double X(int i) => Labels + 2 + i * (w - 4) / Math.Max(n, 1);
        dc.Box(Band, X(first), h + 2, Math.Max(1, X(first + count - 1) - X(first)), Overview - 4);
        dc.Box(Surface, Labels, h + 13, w, 1);
        foreach (int i in Track.Events)
        {
            var key = Track.Keys(i);
            if ((key & Input.Jump) != 0) dc.Box(Mint, X(i) - 1, h + 3, 2, 10);
            if ((key & Input.Release) != 0) dc.Box(Coral, X(i) - 1, h + 14, 2, 10);
            if ((key & (Input.Release | Input.Jump)) == 0) dc.Box(Blue, X(i) - 1, h + 7, 2, 12);
        }
        dc.Box(Amber, X(frame) - 2, h + 1, 4, Overview - 2);
    }
}
