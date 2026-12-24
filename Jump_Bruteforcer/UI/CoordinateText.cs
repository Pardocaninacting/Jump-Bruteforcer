using System.Globalization;
using Jump_Bruteforcer.Precision;

namespace Jump_Bruteforcer.UI;

internal static class CoordinateText
{
    internal static string Exact(double value)
    {
        float single = (float)value;
        return value == single
            ? AlignmentSolver.FormatY(single)
            : value.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static string Signed(double value) => value > 0 ? "+" + Exact(value) : Exact(value);
}
