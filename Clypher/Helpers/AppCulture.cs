using System.Globalization;

namespace Clypher.Helpers;

public static class AppCulture
{
    public static CultureInfo Formatting { get; set; } = CultureInfo.CurrentCulture;
}
