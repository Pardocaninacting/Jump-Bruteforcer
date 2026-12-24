using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestMapSnap
{
    private static CollisionMap Map(IEnumerable<(int X, int Y, CollisionType Type)> cells) =>
        new(cells.ToDictionary(c => (c.X, c.Y), c => c.Type), null);

    private static CollisionMap Floor(int x = 350, int row = 408) =>
        Map(Enumerable.Range(row, MapHeight() - row).Select(y => (x, y, CollisionType.Solid)));

    private static int MapHeight() => Jump_Bruteforcer.Map.HEIGHT;

    [Fact]
    public void SolidFloorSnapsToExactStableY()
    {
        var result = MapSnap.Start(Floor(), new MapPick(350, 408), true);

        Assert.True(result.Snapped);
        Assert.False(result.Unavailable);
        Assert.Equal((double)407.4f, result.Pick.StartY);
        Assert.Equal("407.399993896484375", CoordinateText.Exact(result.Pick.StartY));
    }

    [Fact]
    public void FreeCoordinateKeepsItsExactOffset()
    {
        double y = 343.489990234375f;
        var result = MapSnap.Start(Floor(350, 344), new MapPick(350, y), true);

        Assert.False(result.Snapped);
        Assert.Equal(y, result.Pick.StartY);
    }

    [Fact]
    public void DisabledSnapKeepsTheOriginalPick()
    {
        var result = MapSnap.Start(Floor(), new MapPick(350, 408), false);

        Assert.False(result.Snapped);
        Assert.False(result.Unavailable);
        Assert.Equal(408, result.Pick.StartY);
    }

    [Fact]
    public void KillerSnapsToTheNearestFreePixel()
    {
        var map = Map(new[] { (350, 382, CollisionType.Killer) });
        var result = MapSnap.Start(map, new MapPick(350, 381.75), true);

        Assert.True(result.Snapped);
        Assert.Equal(381, result.Pick.StartY);
        Assert.Equal(381, result.Pick.GoalRow);
    }

    [Fact]
    public void EqualDistancesPreferTheSameXAndThenUpward()
    {
        var cells = new List<(int, int, CollisionType)>
        {
            (350, 399, CollisionType.Killer), (350, 400, CollisionType.Killer), (350, 401, CollisionType.Killer),
            (349, 399, CollisionType.Killer), (349, 400, CollisionType.Killer),
            (351, 399, CollisionType.Killer), (351, 400, CollisionType.Killer),
            (349, 401, CollisionType.Killer), (351, 401, CollisionType.Killer),
            (349, 402, CollisionType.Killer), (351, 402, CollisionType.Killer)
        };
        var result = MapSnap.Start(Map(cells), new MapPick(350, 400), true);

        Assert.True(result.Snapped);
        Assert.Equal(350, result.Pick.X);
        Assert.Equal(398, result.Pick.StartY);
    }

    [Fact]
    public void BottomEdgeCanSnapBackIntoTheMap()
    {
        var result = MapSnap.Start(Map(Array.Empty<(int, int, CollisionType)>()), new MapPick(350, 608.75), true);

        Assert.True(result.Snapped);
        Assert.Equal(608, result.Pick.StartY);
        Assert.True(result.Pick.ValidStart);
    }

    [Fact]
    public void NoNearbyFreePointKeepsTheOriginalPick()
    {
        var cells = from x in Enumerable.Range(318, 65)
                    from y in Enumerable.Range(368, 65)
                    select (x, y, CollisionType.Solid);
        var result = MapSnap.Start(Map(cells), new MapPick(350, 400), true);

        Assert.False(result.Snapped, $"X {result.Pick.X} Y {result.Pick.StartY} row {result.Pick.StartRow}");
        Assert.True(result.Unavailable);
        Assert.Equal(400, result.Pick.StartY);
    }

    [Fact]
    public void RoutePointsKeepTheSimulatedY()
    {
        var map = Map(Array.Empty<(int, int, CollisionType)>());
        var root = new PlayerNode(120, 381.75, 0);
        var next = root.NewState(Input.Neutral, map)!.State.Y;
        var points = SearchOutput.GetPathPoints(root, new List<Input> { Input.Neutral }, map);

        Assert.Equal(381.75, points[0].Y);
        Assert.Equal(next, points[^1].Y);
        Assert.NotEqual(Math.Round(next), points[^1].Y);
    }
}
