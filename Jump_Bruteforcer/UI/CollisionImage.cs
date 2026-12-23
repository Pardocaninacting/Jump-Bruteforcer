using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer.UI;

internal static class CollisionImage
{
    // Recolour only the two opaque collision masks. Keep water, vines, platforms
    // and other mechanics in their original colours. Never change the hitboxes.
    public static BitmapSource ForDisplay(ImageSource source)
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
            bool spike = p == 0xff801818;
            if (!spike && p != 0xff000000) continue;
            int x = i % w, y = i / w;
            bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1 ||
                pixels[i - 1] != p || pixels[i + 1] != p || pixels[i - w] != p || pixels[i + w] != p;
            result[i] = spike
                ? edge ? 0xffef695e : (x + y) % 7 < 2 ? 0xff7d3330 : 0xff652a29
                : edge ? 0xff8f999b : 0xff384043;
        }
        var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, result, w * 4);
        image.Freeze();
        return image;
    }
}
