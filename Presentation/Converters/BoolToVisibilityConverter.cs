using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Recordiner.Presentation.Converters;

/// <summary>
/// Converts a bool, string, or any object to a <see cref="Visibility"/>.
/// - bool: true -> Visible
/// - string: non-empty -> Visible
/// - any other non-null object -> Visible
/// Set <see cref="Invert"/> to flip the rule.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
    {
        var truthy = value switch
        {
            null => false,
            bool b => b,
            string s => !string.IsNullOrWhiteSpace(s),
            _ => true
        };
        if (Invert) truthy = !truthy;
        return truthy ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
