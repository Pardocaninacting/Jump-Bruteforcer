using Jump_Bruteforcer.UI;
using System.Windows;

namespace TestBrute;

public class TestMapViewport
{
    [Theory]
    [InlineData(381.49, 381, 381)]
    [InlineData(381.5, 382, 381)]
    [InlineData(381.75, 382, 381)]
    [InlineData(382.5, 382, 382)]
    [InlineData(608.75, 609, 608)]
    public void ProbeMatchesPhysicsWhileGoalUsesPixel(double y, int start, int goal)
    {
        var view = new MapViewport();
        view.Resize(new Size(841, 649));
        var pixel = new Point(120.5, y);
        for (int i = 0; i < 5; i++)
        {
            var cursor = view.Transform.Transform(pixel);
            var pick = view.Pick(cursor)!.Value;
            Assert.Equal(start, pick.StartRow);
            Assert.Equal(goal, pick.GoalRow);
            Assert.Equal(y, pick.StartY, 8);
            Assert.Equal(start < 609, pick.ValidStart);
            view.Zoom(cursor, true);
        }
        Assert.Null(view.Pick(view.Transform.Transform(new Point(801, 100))));
    }

    [Fact]
    public void ZoomKeepsPixelUnderPointerAndDoesNotDrift()
    {
        var view = new MapViewport();
        view.Resize(new Size(640, 480));
        var anchor = new Point(231.25, 142.75);
        var pixel = view.ToMap(anchor);
        for (int i = 0; i < 8; i++) view.Zoom(anchor, true);
        Assert.Equal(16, view.Scale);
        Assert.Equal(pixel.X, view.ToMap(anchor).X, 9);
        Assert.Equal(pixel.Y, view.ToMap(anchor).Y, 9);
        Assert.False(view.CanZoomIn);
        for (int i = 0; i < 8; i++) view.Zoom(anchor, false);
        Assert.True(view.IsFit);
        Assert.Equal(pixel.X, view.ToMap(anchor).X, 9);
        Assert.Equal(pixel.Y, view.ToMap(anchor).Y, 9);
    }

    [Fact]
    public void PanStopsAtEdgesAndResizePreservesCenter()
    {
        var view = new MapViewport();
        view.Resize(new Size(900, 700));
        Assert.True(view.IsFit);
        Assert.Equal(1, view.Scale);
        view.Zoom(view.Center, true);
        view.Pan(new Vector(100, 80));
        var focus = view.ToMap(view.Center);
        view.Resize(new Size(640, 480));
        Assert.Equal(focus, view.ToMap(view.Center));
        view.Pan(new Vector(5000, 5000));
        Assert.Equal(new Point(0, 0), view.ToMap(new Point()));
        view.Pan(new Vector(-5000, -5000));
        Assert.Equal(new Point(800, 608), view.ToMap(new Point(638, 478)));
        view.Fit();
        Assert.Equal(400.5, view.ToMap(view.Center).X, 9);
        Assert.Equal(304.5, view.ToMap(view.Center).Y, 9);
    }
}
