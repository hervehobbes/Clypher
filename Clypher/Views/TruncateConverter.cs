using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Data;

namespace Clypher.Views;

public partial class TruncateConverter : IValueConverter
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // Aplatir AVANT de couper : sinon les \n invisibles consomment le budget
        // de caractères de la troncature au détriment du contenu utile.
        var text = WhitespaceRegex().Replace(value as string ?? string.Empty, " ").Trim();
        return text.Length > 80 ? text[..80] + "..." : text;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
