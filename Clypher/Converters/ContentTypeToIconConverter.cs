using System.Globalization;
using System.Windows.Data;
using Clypher.Models;

namespace Clypher.Converters;

public sealed class ContentTypeToIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            ContentType.Text => "📄",
            ContentType.Image => "🖼",
            ContentType.Files => "📁",
            _ => "❓"
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
