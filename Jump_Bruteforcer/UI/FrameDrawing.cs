using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Jump_Bruteforcer.UI;

internal static class FrameDrawing
{
    internal static SolidColorBrush Color(uint rgb)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }

    public static readonly Brush Background = Color(0x101719), Surface = Color(0x282b2c), Grid = Color(0x263335),
        Ink = Color(0xf7f5de), Muted = Color(0xadb6b6), Amber = Color(0xffba54), Mint = Color(0x73f7c3),
        Blue = Color(0x85ceff), Coral = Color(0xff9268), Goal = Color(0xffe1a0), Band = Color(0x334c45);
    private static readonly Typeface Typeface =
        new(UiFonts.Numeric, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public static Pen Pen(Brush brush, double width = 1, bool dashed = false)
    {
        var pen = new Pen(brush, width) { LineJoin = PenLineJoin.Round };
        if (dashed) pen.DashStyle = DashStyles.Dash;
        pen.Freeze();
        return pen;
    }

    public static void Box(this DrawingContext dc, Brush brush, double x, double y, double w, double h) =>
        dc.DrawRectangle(brush, null, new Rect(x, y, w, h));

    public static void Line(this DrawingContext dc, Pen pen, double x, double y, double x2, double y2) =>
        dc.DrawLine(pen, new Point(x, y), new Point(x2, y2));

    public static void Text(this DrawingContext dc, string text, double x, double y, Brush color,
        double dpi, TextAlignment alignment = TextAlignment.Left, double size = 12)
    {
        var label = new FormattedText(text, UiText.Instance.Language.GetSpecificCulture(), FlowDirection.LeftToRight,
            Typeface, size, color, dpi) { TextAlignment = alignment };
        dc.DrawText(label, new Point(x, y - label.Height * .5));
    }
}

public abstract class ScrubSurface : FrameworkElement
{
    internal Action<int>? Seek { get; set; }
    protected double Dpi => VisualTreeHelper.GetDpi(this).PixelsPerDip;
    protected abstract int? Locate(Point point, bool first);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Seek == null || Locate(e.GetPosition(this), true) is not int f) return;
        CaptureMouse();
        Seek(f);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured && Locate(e.GetPosition(this), false) is int f) Seek?.Invoke(f);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        InvalidateVisual();
    }
}

public sealed class FrameDigits : FrameworkElement
{
    private static readonly int[] Masks = { 63, 6, 91, 79, 102, 109, 125, 7, 127, 111, 113 };
    private static readonly Brush Dark = FrameDrawing.Color(0x362915);
    private static readonly Geometry[] Segments = new[]
    {
        "M4,1 H29 L25,5 H8 Z", "M29,3 V24 L27,27 25,24 V7 Z", "M29,31 V53 L25,49 V33 L27,29 Z",
        "M4,55 L8,51 H25 L29,55 Z", "M3,53 V31 L5,29 7,32 V49 Z", "M3,3 L7,7 V24 L5,27 3,24 Z",
        "M6,28 L9,26 H24 L26,28 24,30 H9 Z"
    }.Select(s => { var g = Geometry.Parse(s); g.Freeze(); return g; }).ToArray();

    private string value = "";
    internal int Frame
    {
        set
        {
            this.value = "F" + value.ToString("D3");
            System.Windows.Automation.AutomationProperties.SetName(this, this.value);
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth / (value.Length * 41 + 6), ActualHeight / 56);
        for (int i = 0; i < value.Length; i++)
        {
            int mask = Masks[i == 0 ? 10 : value[i] - '0'];
            dc.PushTransform(new MatrixTransform(scale, 0, -.1 * scale, scale, (6 + 41 * i) * scale, (ActualHeight - 56 * scale) / 2));
            for (int j = 0; j < 7; j++)
                dc.DrawGeometry((mask & (1 << j)) == 0 ? Dark : FrameDrawing.Amber, null, Segments[j]);
            dc.Pop();
        }
    }
}
