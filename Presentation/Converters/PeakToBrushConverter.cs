using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Recordiner.Presentation.Converters;

/// <summary>
/// Maps a 0..1 audio peak level to a green / yellow / red brush
/// so the user can spot which sources are producing sound.
/// </summary>
public sealed class PeakToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Green = Freeze(Color.FromRgb(0x2E, 0xCC, 0x71));
    private static readonly SolidColorBrush Yellow = Freeze(Color.FromRgb(0xF1, 0xC4, 0x0F));
    private static readonly SolidColorBrush Red = Freeze(Color.FromRgb(0xE7, 0x4C, 0x3C));
    private static readonly SolidColorBrush Idle = Freeze(Color.FromRgb(0x44, 0x44, 0x4A));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var peak = value is float f ? f : 0f;
        if (peak < 0.001f) return Idle;
        if (peak < 0.55f) return Green;
        if (peak < 0.85f) return Yellow;
        return Red;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
