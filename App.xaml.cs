using System;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Jump_Bruteforcer
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            UI.UiText.Instance.Start(System.IO.Path.Combine(folder, "Jump Bruteforcer", "language.txt"),
                System.Globalization.CultureInfo.CurrentUICulture);
            base.OnStartup(e);
        }

        // The ICO's first frame is only 16 px. Use the largest source for high-DPI headers.
        private static BitmapFrame? logo;
        public static BitmapFrame Logo => logo ??= BitmapDecoder.Create(
            new Uri("pack://application:,,,/Jump Bruteforcer;component/images/solver.ico"),
            BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad)
            .Frames.MaxBy(frame => frame.PixelWidth)!;
    }
}
