using System.Globalization;
using Clypher.Helpers;
using Clypher.Resources;

namespace Clypher.Tests.Helpers;

public class FileSizeFormatterTests
{
    // Surcharge à culture explicite : le séparateur décimal attendu (virgule
    // française) ne doit pas dépendre de la culture de la machine qui teste.
    private static readonly CultureInfo CultureFr = CultureInfo.GetCultureInfo("fr-FR");

    [Fact]
    public void Format_ZeroByte_ReturnsPlainZero()
        => Assert.Equal($"0 {Strings.Common_Unit_Bytes}", FileSizeFormatter.Format(0, CultureFr));

    [Fact]
    public void Format_BelowOneKilobyte_ReturnsPlainOctets()
        => Assert.Equal($"512 {Strings.Common_Unit_Bytes}", FileSizeFormatter.Format(512, CultureFr));

    [Fact]
    public void Format_FewKilobytes_UsesKoUnit()
        => Assert.Equal($"1,5 {Strings.Common_Unit_Kilobytes}", FileSizeFormatter.Format(1536, CultureFr));

    [Fact]
    public void Format_FewMegabytes_KeepsOneDecimal()
        => Assert.Equal($"3,0 {Strings.Common_Unit_Megabytes}", FileSizeFormatter.Format(3 * 1024 * 1024, CultureFr));

    [Fact]
    public void Format_Gigabytes_UsesGoUnit()
        => Assert.Equal($"5,0 {Strings.Common_Unit_Gigabytes}", FileSizeFormatter.Format(5L * 1024 * 1024 * 1024, CultureFr));

    [Fact]
    public void Format_FractionRoundsUpToOneDecimal()
        => Assert.Equal($"42,1 {Strings.Common_Unit_Megabytes}", FileSizeFormatter.Format(44_194_304, CultureFr)); // 42,0996 Mo

    [Fact]
    public void Format_FractionRoundsDownToOneDecimal()
        => Assert.Equal($"1,9 {Strings.Common_Unit_Megabytes}", FileSizeFormatter.Format(2 * 1024 * 1024 - 100 * 1024, CultureFr)); // 1,9026 Mo

    [Fact]
    public void Format_UsesFrenchDecimalSeparator()
        => Assert.Contains(',', FileSizeFormatter.Format(1536, CultureFr));

    [Fact]
    public void Format_WithoutCultureArgument_UsesAppCultureFormatting()
    {
        var original = AppCulture.Formatting;
        try
        {
            AppCulture.Formatting = CultureInfo.GetCultureInfo("en-US");
            Assert.Contains('.', FileSizeFormatter.Format(1536));
        }
        finally
        {
            AppCulture.Formatting = original;
        }
    }
}
