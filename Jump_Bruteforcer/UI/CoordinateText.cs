using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Jump_Bruteforcer.Precision;

namespace Jump_Bruteforcer.UI;

internal static class CoordinateText
{
    // Use the actual integer position. A wall can change XA even without A/D.
    internal static int XAlign(int x) => (x % 3 + 3) % 3;

    internal static string Exact(double value)
    {
        float single = (float)value;
        return value == single && (value == 0 || Math.Abs(value) >= 1)
            ? AlignmentSolver.FormatY(single)
            : value.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static string Signed(double value) => value > 0 ? "+" + Exact(value) : Exact(value);
}

// Bind to the editor text so the preview follows each keystroke without
// committing a partial coordinate to the search.
internal sealed class XAlignConverter : IValueConverter
{
    public object Convert(object value, Type type, object parameter, CultureInfo culture) =>
        int.TryParse(value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
            && (uint)x < Map.WIDTH ? CoordinateText.XAlign(x).ToString(CultureInfo.InvariantCulture) : "—";

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

internal sealed class StartYConverter : IValueConverter
{
    public object Convert(object value, Type type, object parameter, CultureInfo culture) =>
        CoordinateText.Exact((double)value);

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) =>
        double.TryParse(value as string, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            && double.IsFinite(y) ? y : DependencyProperty.UnsetValue;
}
