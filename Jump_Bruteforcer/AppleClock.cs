using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer;

// Select once per search pass. Value-type specializations let the JIT fold
// the clock checks out of the same physics code on maps without apples.
internal interface IMapTiming
{
    static abstract bool HasApples { get; }
}

internal readonly struct StaticMap : IMapTiming
{
    public static bool HasApples => false;
}

internal readonly struct AppleMap : IMapTiming
{
    public static bool HasApples => true;
}

/// <summary>All apples use the room counter before the next player step.</summary>
internal static class AppleClock
{
    public const int Hold = 15, Period = Hold * 2;
    public const byte FixedA = Period, FixedB = Period + 1;

    public static bool IsB(int tick) => tick == FixedB || (tick >= Hold && tick < Period);
    public static byte Next(byte tick) => tick >= Period ? tick : (byte)(tick == Period - 1 ? 0 : tick + 1);
    public static byte At(int start, int elapsed) =>
        (byte)(start >= Period ? start : (start + elapsed % Period) % Period);

    public static string Label(int tick) => tick switch
    {
        FixedA => "Fixed A",
        FixedB => "Fixed B",
        _ => $"{tick} · {(IsB(tick) ? 'B' : 'A')}"
    };

    public static string Ranges(uint valid)
    {
        var ranges = new List<string>();
        for (int i = 0; i < Period; i++)
        {
            if ((valid & (1u << i)) == 0) continue;
            int first = i;
            while ((valid & (1u << (i + 1))) != 0 && i + 1 < Period) i++;
            ranges.Add(first == i ? i.ToString() : $"{first}–{i}");
        }
        return string.Join(", ", ranges);
    }

    // Inclusive horizontal contact spans of the 11×21 player against each
    // 21×24 Jtool mask (origin 10,12). Row zero is 20 px above the apple.
    // The solver and the displayed masks are generated from the same spans.
    public static BitmapSource Mask(bool b)
    {
        const int width = 31, height = 44;
        var pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            var (left, right) = b ? y switch
            {
                0 or 43 => (0, -1), 1 => (17, 30), 2 => (7, 30),
                <= 7 => (8 - y, 30), 8 => (1, 30), <= 35 => (0, 30),
                <= 37 => (1, 29), <= 41 => (y - 36, 66 - y), _ => (7, 23)
            } : y switch
            {
                0 => (16, 28), <= 2 => (15, 28), <= 6 => (9 - y, 28),
                7 => (2, 29), <= 36 => (1, 30), 37 => (1, 29),
                <= 39 => (2, 28), 40 => (4, 27), 41 => (5, 27),
                42 => (6, 25), _ => (8, 23)
            };
            Array.Fill(pixels, 0xff801818u, y * width + left, right - left + 1);
        }
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }
}
