using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Clypher.Converters;

/// <summary>Collapse quand la valeur est null ou une chaîne vide, Visible sinon.</summary>
public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string)
            ? Visibility.Collapsed
            : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
