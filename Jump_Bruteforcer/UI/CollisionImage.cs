using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer.UI;

internal static class CollisionImage
{
    // Style the merged masks first so overlapping objects share a continuous outline.
    public static BitmapSource ForDisplay(ImageSource source, CollisionMap? map = null)
    {
        const int w = Map.WIDTH, h = Map.HEIGHT;
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawImage(source, new Rect(0, 0, w, h));
        var original = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        original.Render(drawing);
        var pixels = new uint[w * h];
        original.CopyPixels(pixels, 4 * w, 0);
        var result = (uint[])pixels.Clone();
        for (int i = 0; i < pixels.Length; i++)
        {
            uint p = pixels[i];
            if (p == 0xff26821c) // Bare vine sprite
            {
                // The sprite extends five pixels beyond the unmirrored contact mask.
                var vines = map?.GetVineDistances(i % w, i / w);
                result[i] = vines == null || vines.Value.LeftFacingRight == VineDistance.INSIDE ||
                    vines.Value.RightFacingRight == VineDistance.INSIDE ? 0xff254c34 : 0;
                continue;
            }
            bool spike = p == 0xff801818;
            if (!spike && p != 0xff000000) continue;
            int x = i % w, y = i / w;
            bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1 ||
                pixels[i - 1] != p || pixels[i + 1] != p || pixels[i - w] != p || pixels[i + w] != p;
            result[i] = spike
                ? edge ? 0xffef695e : (x + y) % 7 < 2 ? 0xff7d3330 : 0xff652a29
                : edge ? 0xff8f999b : 0xff384043;
        }
        if (map?.HasVines == true)
        {
            DrawVineFaces(result, map, VineArrayIdx.VINELEFTFACINGRIGHT, 1);
            DrawVineFaces(result, map, VineArrayIdx.VINERIGHTFACINGRIGHT, -1);
        }
        var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, result, w * 4);
        image.Freeze();
        return image;
    }

    // A vine can be entirely inside a block or killer. Mark the outward face
    // on the inside, leaving the exact outer collision pixel and the free
    // space next to it untouched. Use the unmirrored mask for both engines.
    private static void DrawVineFaces(uint[] pixels, CollisionMap map, VineArrayIdx variant, int direction)
    {
        bool Inside(int x, int y) => map.VineDistanceAt(x, y, (int)variant) == VineDistance.INSIDE;
        bool Face(int x, int y) => Inside(x, y) && !Inside(x + direction, y);
        for (int y = 0; y < Map.HEIGHT; y++)
        for (int x = 0; x < Map.WIDTH; x++)
        {
            if (!Face(x, y) || Face(x, y - 1)) continue;
            int bottom = y;
            while (Face(x, bottom))
            {
                PaintPair(bottom, 1, 0xff78d986);
                bottom++;
            }
            // Center complete chevrons along the merged face of a stack of vines.
            const int spacing = 16;
            int first = y + (bottom - y) % spacing / 2 + spacing / 2;
            for (int center = first; center + 3 < bottom; center += spacing)
            for (int dy = -3; dy <= 3; dy++)
                PaintPair(center + dy, 5 + Math.Abs(dy), 0xffb5f695);

            void PaintPair(int row, int inset, uint color)
            {
                int start = x - inset * direction;
                if (!Inside(start - direction, row)) return;
                int i = row * Map.WIDTH + start;
                pixels[i] = pixels[i - direction] = color;
            }
        }
    }
}
