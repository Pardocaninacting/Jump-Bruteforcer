using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;
using System.Windows;

namespace TestBrute;

public class TestSearchControl
{
    [Fact]
    public async Task CachedSpritesCanBeUsedAcrossDispatchers()
    {
        if (Application.Current == null) new Application();
        var text = File.ReadAllText(@"..\..\..\jmaps\ex_hades.jmap");
        var map = Parser.Parse(text);
        var copy = await Task.Factory.StartNew(() => Parser.Parse(text), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.True(copy.Bmp.IsFrozen);
        Assert.Equal(map.CollisionMap.Collision[120, 382], copy.CollisionMap.Collision[120, 382]);
    }

    [Fact]
    public async Task CanceledJobDoesNotReplaceExistingRoute()
    {
        var source = new Search((1, 1), (2, 2), new CollisionMap(null, null)) { Macro = "previous" };
        var monitor = new SearchMonitor(new CancellationToken(true));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SearchJob.RunAsync(source, monitor));
        Assert.Equal("previous", source.Macro);
    }

    [Fact]
    public void CancellationInterruptsLayerExpansion()
    {
        using var request = new CancellationTokenSource();
        var monitor = new SearchMonitor(request.Token);
        var layered = new LayeredSearch(new CollisionMap(null, null), (100, 100), (200, 200), 0, false, false)
            { Monitor = monitor };
        request.Cancel();
        Assert.Throws<OperationCanceledException>(() => layered.RunWithBound(20));
    }

    [Fact]
    public void HeatMapsPreserveTransparencyAndPixelOrder()
    {
        var open = new int[Map.WIDTH, Map.HEIGHT];
        var closed = new int[Map.WIDTH, Map.HEIGHT];
        closed[2, 3] = 3;
        open[3, 2] = 2;
        VisualizeSearch.StateMap(closed, open);
        var pixels = new uint[Map.WIDTH * Map.HEIGHT];
        VisualizeSearch.stateMap.CopyPixels(pixels, Map.WIDTH * 4, 0);
        Assert.Equal(0xffffffffu, pixels[3 * Map.WIDTH + 2]);
        Assert.Equal(0xff000000u, pixels[2 * Map.WIDTH + 3]);
        Assert.Equal(0u, pixels[0]);
        var distance = new uint[Map.WIDTH, Map.HEIGHT];
        distance[2, 3] = uint.MaxValue;
        VisualizeSearch.HeuristicMap(distance);
        VisualizeSearch.heuristicMap.CopyPixels(pixels, Map.WIDTH * 4, 0);
        Assert.Equal(0x00ffffffu, pixels[3 * Map.WIDTH + 2]);
        Assert.Equal(0xff000000u, pixels[0]);
    }
}
