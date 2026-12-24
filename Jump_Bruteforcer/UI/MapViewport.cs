using System.Windows;
using System.Windows.Media;

namespace Jump_Bruteforcer.UI;

internal readonly record struct MapPick(int X, double StartY)
{
    public int StartRow => (int)Math.Round(StartY);
    public int GoalRow => (int)StartY;
    public bool ValidStart => (uint)StartRow < Map.HEIGHT;
}

// One transform for the collision bitmap, heat map, path and markers.
internal sealed class MapViewport
{
    private Size size;
    private double fit = 1;
    public double Scale { get; private set; } = 1;
    public Point Center => new(size.Width / 2, size.Height / 2);
    public bool IsFit => Scale == fit;
    public bool CanZoomIn => Scale < 16;
    public Matrix Transform { get; private set; } = Matrix.Identity;

    public void Resize(Size next)
    {
        bool reset = IsFit || size.Width == 0;
        Point focus = ToMap(Center);
        size = next;
        fit = Math.Min(1, Math.Min(Math.Max(1, size.Width - 32) / Map.WIDTH,
            Math.Max(1, size.Height - 32) / Map.HEIGHT));
        if (reset) Fit();
        else Place(focus, Center, Scale);
    }

    public void Fit() => Place(new Point(Map.WIDTH / 2d, Map.HEIGHT / 2d), Center, fit);

    public void Zoom(Point anchor, bool zoomIn)
    {
        double next = zoomIn ? (Scale < 1 ? 1 : Scale * 2) : (Scale <= 1 ? fit : Scale / 2);
        Place(ToMap(anchor), anchor, Math.Clamp(next, fit, 16));
    }

    public void Pan(Vector offset) => Place(ToMap(Center), Center + offset, Scale);

    public Point ToMap(Point screen) => new((screen.X - Transform.OffsetX) / Scale, (screen.Y - Transform.OffsetY) / Scale);

    public MapPick? Pick(Point screen)
    {
        Point p = ToMap(screen);
        return p.X >= 0 && p.X < Map.WIDTH && p.Y >= 0 && p.Y < Map.HEIGHT
            ? new MapPick((int)p.X, p.Y) : null;
    }

    private void Place(Point focus, Point anchor, double scale)
    {
        Scale = scale;
        static double Limit(double start, double space) => space >= 0 ? space / 2 : Math.Clamp(start, space, 0);
        Transform = new Matrix(scale, 0, 0, scale,
            Limit(anchor.X - focus.X * scale, size.Width - Map.WIDTH * scale),
            Limit(anchor.Y - focus.Y * scale, size.Height - Map.HEIGHT * scale));
    }
}
