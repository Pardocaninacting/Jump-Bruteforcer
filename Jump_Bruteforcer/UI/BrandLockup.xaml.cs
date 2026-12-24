using System.Windows;

namespace Jump_Bruteforcer.UI;

public partial class BrandLockup
{
    public static readonly DependencyProperty LogoSizeProperty = DependencyProperty.Register(
        nameof(LogoSize), typeof(double), typeof(BrandLockup), new PropertyMetadata(38d));

    public double LogoSize
    {
        get => (double)GetValue(LogoSizeProperty);
        set => SetValue(LogoSizeProperty, value);
    }

    public BrandLockup() => InitializeComponent();
}
