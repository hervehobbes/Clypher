using System.Globalization;
using System.Windows.Data;
using Clypher.Models;

namespace Clypher.Converters;

public sealed class GroupIdToNameConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is not [int groupId, IEnumerable<ClipGroup> groups]) return null;

        return groups.FirstOrDefault(g => g.Id == groupId)?.Name;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
