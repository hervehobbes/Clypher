using System.Globalization;
using System.Windows.Data;

namespace Clypher.Converters;

/// <summary>Liaison enum → RadioButton : vrai si la valeur égale le ConverterParameter.</summary>
public sealed class EnumToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is not null && parameter is not null && value.Equals(parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true && parameter is not null ? parameter : Binding.DoNothing;
}
