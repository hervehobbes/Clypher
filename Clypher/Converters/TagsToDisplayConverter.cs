using System.Globalization;
using System.Windows.Data;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Converters;

public sealed class TagsToDisplayConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is List<Tag> tags && tags.Count > 0
            ? string.Join(", ", tags.Select(t => t.Name))
            : Strings.QuickSearch_Label_NoTag;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
