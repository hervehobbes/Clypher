using System.Globalization;
using Clypher.Resources;

namespace Clypher.Helpers;

public static class FileSizeFormatter
{
    private const long Kilo = 1024;
    private const long Mega = 1024 * 1024;
    private const long Giga = 1024L * 1024 * 1024;

    public static string Format(long bytes) => Format(bytes, AppCulture.Formatting);

    public static string Format(long bytes, CultureInfo culture)
    {
        if (bytes < Kilo) return $"{bytes} {Strings.Common_Unit_Bytes}";
        if (bytes < Mega) return Unit(bytes, Kilo, Strings.Common_Unit_Kilobytes, culture);
        if (bytes < Giga) return Unit(bytes, Mega, Strings.Common_Unit_Megabytes, culture);
        return Unit(bytes, Giga, Strings.Common_Unit_Gigabytes, culture);
    }

    private static string Unit(long bytes, long unit, string label, CultureInfo culture)
        => $"{(bytes / (double)unit).ToString("0.0", culture)} {label}";
}
