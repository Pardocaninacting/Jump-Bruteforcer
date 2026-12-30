using static Jump_Bruteforcer.UI.UiText;
using Jump_Bruteforcer.Precision;
using System.Windows;
using System.Windows.Media;
using static Jump_Bruteforcer.UI.FrameDrawing;

namespace Jump_Bruteforcer.UI;

public sealed class FramePlot : ScrubSurface
{
    private FrameTrack track = null!;
    private Rect bounds;
    private RouteComparison? comparison;
    private Point[] points = Array.Empty<Point>();
    internal bool IsDetail { get; set; }
    internal bool FullMap { get; set; }
    internal bool GridLines { get; set; }
    internal ImageSource? MapImage { get; set; }
    internal ImageSource? Heat { get; set; }

    internal void SetTrack(FrameTrack value, RouteComparison? overlay = null)
    {
        track = value;
        comparison = overlay;
        points = new Point[track.Points.Count];
        bounds = Rect.Empty;
        foreach (var p in track.Points) bounds.Union(p);
        if (overlay != null)
            foreach (var p in overlay.Reference.Points) bounds.Union(p);
    }

    protected override int? Locate(Point point, bool first)
    {
        if (points.Length == 0) return null;
        if (track.Alignment != null)
        {
            if (points.Length == 1) return 0;
            double ratio = (point.X - points[0].X) / (points[^1].X - points[0].X);
            return (int)Math.Round(Math.Clamp(ratio, 0, 1) * track.Count);
        }
        return track.NearestFrame(points, point);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.Box(Background, 0, 0, w, h);
        if (track == null || w < 1 || h < 1) return;
        if (track.Alignment == null) DrawMap(dc, w, h);
        else if (IsDetail) DrawPrecision(dc, w, h);
        else if (w > 140 && h > 140) DrawChart(dc, w, h);
    }

    private static void Marker(DrawingContext dc, Point p, bool goal)
    {
        if (!goal) dc.DrawEllipse(Background, Pen(Mint, 2), p, 5, 5);
        else
        {
            dc.PushTransform(new RotateTransform(45, p.X, p.Y));
            dc.DrawRectangle(Background, Pen(Goal, 2), new Rect(p.X - 5, p.Y - 5, 10, 10));
            dc.Pop();
        }
    }

    private void DrawPath(DrawingContext dc, double w, double h)
    {
        var edge = Pen(Background, 4);
        var done = Pen(Mint, IsDetail ? 2.5 : 2);
        var remaining = Pen(Muted, 1.6, true);
        var range = new Rect(-8, -8, w + 16, h + 16);
        // Draw continuous figures so that the dashes don't restart at every pixel.
        void Path(int first, int end, Pen pen)
        {
            if (end <= first) return;
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(points[first], false, false);
                for (int i = first + 1; i <= end; i++) path.LineTo(points[i], true, true);
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }
        Path(0, track.Count, edge);
        Path(track.Frame, track.Count, remaining);
        Path(0, track.Frame, done);
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (!range.Contains(p)) continue;
            if ((track.Keys(i) & Input.Jump) != 0) dc.Box(Ink, p.X - 2, p.Y - 2, 4, 4);
            else if (IsDetail || track.Alignment != null || i % 5 == 0)
                dc.Box(i <= track.Frame ? Mint : Muted, p.X - 1.4, p.Y - 1.4, 2.8, 2.8);
        }
        Marker(dc, points[0], false);
        Marker(dc, points[^1], true);
    }

    private void DrawMap(DrawingContext dc, double w, double h)
    {
        var area = FullMap ? new Rect(0, 0, Map.WIDTH, Map.HEIGHT) : Rect.Inflate(bounds, 34, 34);
        var center = IsDetail ? track.Points[track.Frame] : new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        double scale = IsDetail ? 4 : Math.Min(Math.Min(w / area.Width, h / area.Height), 4);
        double Origin(double viewport, double mid, int pixels)
        {
            double start = viewport / 2 - (mid + .5) * scale;
            if (IsDetail) return start;
            double space = viewport - pixels * scale;
            return space > 0 ? space / 2 : Math.Clamp(start, space, 0);
        }
        double left = Origin(w, center.X, Map.WIDTH), top = Origin(h, center.Y, Map.HEIGHT);
        double X(double x) => left + x * scale;
        double Y(double y) => top + y * scale;
        var map = new Rect(left, top, Map.WIDTH * scale, Map.HEIGHT * scale);
        dc.PushClip(new RectangleGeometry(map));
        if (GridLines)
        {
            var pen = Pen(FrameDrawing.Grid);
            int step = IsDetail ? 4 : 32;
            for (int x = 0; x <= Map.WIDTH; x += step) dc.Line(pen, X(x), 0, X(x), h);
            for (int y = 0; y <= Map.HEIGHT; y += step) dc.Line(pen, 0, Y(y), w, Y(y));
        }
        dc.DrawImage(MapImage, map);
        if (Heat != null)
        {
            dc.PushOpacity(.72);
            dc.DrawImage(Heat, map);
            dc.Pop();
        }
        for (int i = 0; i < points.Length; i++)
        {
            Point p = track.Points[i];
            points[i] = new Point(X(p.X + .5), Y(p.Y + .5));
        }
        Point Project(Point p) => new(X(p.X + .5), Y(p.Y + .5));
        if (comparison != null)
        {
            var route = comparison.Reference.Points;
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(Project(route[0]), false, false);
                for (int i = 1; i < route.Count; i++) path.LineTo(Project(route[i]), true, true);
            }
            geometry.Freeze();
            dc.DrawGeometry(null, Pen(Blue, IsDetail ? 3 : 2), geometry);
        }
        DrawPath(dc, w, h);
        if (comparison?.ReferenceFrame(track.Frame) is int other)
        {
            var cursor = Project(comparison.Reference.Points[other]);
            dc.DrawEllipse(null, Pen(Background, 4), cursor, 6, 6);
            dc.DrawEllipse(null, Pen(Blue, 2), cursor, 6, 6);
        }
        dc.Pop();
        if (IsDetail)
        {
            dc.Box(Background, 5, 5, 29, 18);
            dc.Text("4×", 11, 14, Ink, Dpi);
            dc.Box(Background, w - 63, h - 30, 58, 25);
            dc.Box(Ink, w - 54, h - 10, 40, 2);
            dc.Text("10 px", w - 34, h - 19, Ink, Dpi, TextAlignment.Center, 11);
        }
        else if (GridLines)
        {
            for (int x = 0; x < Map.WIDTH; x += 64)
                if (X(x) > 30 && X(x) < w - 15) dc.Text(x.ToString(), X(x), 10, Muted, Dpi, TextAlignment.Center, 11);
            for (int y = 0; y < Map.HEIGHT; y += 64)
                if (Y(y) > 19 && Y(y) < h - 8) dc.Text(y.ToString(), 5, Y(y), Muted, Dpi, size: 11);
        }
        var selected = points[track.Frame];
        double u = selected.X, v = selected.Y;
        dc.PushOpacity(.42);
        var guide = Pen(Amber, 1, true);
        dc.Line(guide, u, 0, u, h);
        dc.Line(guide, 0, v, w, v);
        dc.Pop();
        var corner = Pen(Amber, 2);
        int radius = IsDetail ? 12 : 8;
        for (int a = -1; a <= 1; a += 2)
        for (int b = -1; b <= 1; b += 2)
        {
            double x = u + a * radius, y = v + b * radius;
            dc.Line(corner, x, y, x - a * 5, y);
            dc.Line(corner, x, y, x, y - b * 5);
        }
        dc.Box(Background, u - 3, v - 3, 6, 6);
        dc.Box(Amber, u - 2, v - 2, 4, 4);
    }

    private void DrawChart(DrawingContext dc, double w, double h)
    {
        const double left = 48, top = 31;
        double right = w - 32, bottom = h - 102;
        double min = Math.Floor(bounds.Top) - 2, max = Math.Ceiling(bounds.Bottom) + 2;
        double X(int i) => left + (right - left) * i / Math.Max(track.Count, 1);
        double Y(double y) => top + (bottom - top) * ((y - min) / (max - min));
        var grid = Pen(FrameDrawing.Grid);
        double dpi = Dpi;
        int step = Math.Max(1, (int)Math.Ceiling(track.Count * 52 / (right - left)));
        if (step > 2) step = (step + 4) / 5 * 5;
        for (int i = 0; i <= track.Count; i += step)
        {
            if (GridLines) dc.Line(grid, X(i), top, X(i), bottom);
            dc.Text(i.ToString(), X(i), bottom + 13, Muted, dpi, TextAlignment.Center);
        }
        int interval = Math.Max(1, (int)Math.Ceiling((max - min) * 30 / (bottom - top)));
        if (interval > 2) interval = (interval + 4) / 5 * 5;
        for (double y = Math.Ceiling(min / interval) * interval; y <= max; y += interval)
        {
            if (GridLines) dc.Line(grid, left, Y(y), right, Y(y));
            dc.Text(y.ToString(), left - 8, Y(y), Muted, dpi, TextAlignment.Right);
        }
        dc.Text("Y / px", 8, 14, Muted, dpi);
        var press = Pen(Mint, 1, true);
        var release = Pen(Coral, 1, true);
        foreach (var jump in track.Alignment!.Jumps)
        {
            double a = X(jump.Press), b = X(jump.Release);
            dc.PushOpacity(.45);
            dc.Line(press, a, top, a, bottom);
            dc.Line(release, b, top, b, bottom);
            dc.Pop();
            dc.Text("J", a, 10, Mint, dpi, TextAlignment.Center);
            dc.Text("R", b, 22, Coral, dpi, TextAlignment.Center);
        }
        for (int i = 0; i < points.Length; i++) points[i] = new Point(X(i), Y(track.Points[i].Y));
        DrawPath(dc, w, h);
        var p = points[track.Frame];
        dc.Line(Pen(Amber), p.X, top, p.X, bottom);
        dc.Box(Amber, p.X - 3, p.Y - 3, 6, 6);

        var (low, high) = track.RestBand;
        double BandX(double y) => high == low ? (left + right) / 2 : left + (right - left) * (y - low) / ((double)high - low);
        int count = BitConverter.SingleToInt32Bits(high) - BitConverter.SingleToInt32Bits(low) + 1;
        double axis = h - 38;
        dc.Line(grid, 0, bottom + 27, w, bottom + 27);
        dc.Text(T("Plot.Stable"), left, bottom + 42, Ink, dpi);
        dc.Text(T("Plot.Values", count), right, bottom + 42, Muted, dpi, TextAlignment.Right);
        dc.Box(Band, left, axis - 4, right - left, 8);
        for (int i = 0; i <= 40; i++) dc.Box(Muted, left + i * (right - left) / 40, axis - 4, 1, i % 5 == 0 ? 10 : 4);
        dc.Text(AlignmentSolver.FormatY(low), left, h - 13, Muted, dpi);
        dc.Text(AlignmentSolver.FormatY(high), right, h - 13, Muted, dpi, TextAlignment.Right);
        Marker(dc, new Point(BandX(track.Points[0].Y), axis), false);
        Marker(dc, new Point(BandX(track.Points[^1].Y), axis), true);
        double value = track.Points[track.Frame].Y;
        if (value >= low && value <= high) dc.Box(Amber, BandX(value) - 1, axis - 12, 2, 24);
    }

    private void DrawPrecision(DrawingContext dc, double w, double h)
    {
        var frames = track.Alignment!.Frames;
        float value = frames[track.Frame].Y;
        int bits = BitConverter.SingleToInt32Bits(value);
        int delta = BitConverter.SingleToInt32Bits(frames[^1].Y) - bits;
        var (low, high) = track.RestBand;
        double mid = w / 2, y = h * .48;
        const int step = 12;
        dc.Text("ΔY", 10, 14, Muted, Dpi);
        dc.Text(T("Plot.ULP", delta), w - 10, 14, delta == 0 ? Mint : Amber, Dpi, TextAlignment.Right);
        for (int i = -(int)mid / step; i <= (int)mid / step; i++)
        {
            float other = BitConverter.Int32BitsToSingle(bits + i);
            double x = mid + i * step;
            if (other >= low && other <= high) dc.Box(Band, x - step / 2, y - 12, step, 24);
            dc.Box(Muted, x, y - 9, 1, i % 5 == 0 ? 19 : 9);
            if (i % 5 == 0) dc.Text(i.ToString("+0;-0;0"), x, y + 22, Muted, Dpi, TextAlignment.Center, 11);
        }
        dc.Box(Muted, 0, y, w, 1);
        dc.Box(Amber, mid - 1, y - 16, 2, 30);
        if (Math.Abs((long)delta) * step < mid) Marker(dc, new Point(mid + delta * step, y), true);
        if (h >= 100)
            dc.Text(T("Plot.Next", MathF.BitIncrement(value) - value), mid, h - 14, Muted, Dpi, TextAlignment.Center);
    }
}
