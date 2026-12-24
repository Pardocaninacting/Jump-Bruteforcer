using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Jump_Bruteforcer.Precision;

namespace Jump_Bruteforcer.UI;

internal static class CoordinateText
{
    internal static string Exact(double value)
    {
        float single = (float)value;
        return value == single && (value == 0 || Math.Abs(value) >= 1)
            ? AlignmentSolver.FormatY(single)
            : value.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static string Signed(double value) => value > 0 ? "+" + Exact(value) : Exact(value);
}

internal sealed class StartYConverter : IValueConverter
{
    public object Convert(object value, Type type, object parameter, CultureInfo culture) =>
        CoordinateText.Exact((double)value);

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) =>
        double.TryParse(value as string, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            && double.IsFinite(y) ? y : DependencyProperty.UnsetValue;
}
