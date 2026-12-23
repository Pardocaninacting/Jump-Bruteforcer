using System;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer
{
    public partial class App : Application
    {
        // The ICO's first frame is only 16 px. Use the largest source for high-DPI headers.
        private static BitmapFrame? logo;
        public static BitmapFrame Logo => logo ??= BitmapDecoder.Create(
            new Uri("pack://application:,,,/Jump Bruteforcer;component/images/solver.ico"),
            BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad)
            .Frames.MaxBy(frame => frame.PixelWidth)!;
    }
}
