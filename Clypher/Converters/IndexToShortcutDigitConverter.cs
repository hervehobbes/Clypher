using System.Globalization;
using System.Windows.Data;

namespace Clypher.Converters;

/// <summary>Index 0-based d'une entrée de la liste → chiffre du raccourci Ctrl+N qui la
/// vise : 0..8 → « 1 »..« 9 », 9 → « 0 » (Ctrl+0 vise la 10e entrée). Tout le reste
/// (au-delà de 10 entrées, index négatif, valeur non entière) → chaîne vide : la ligne
/// n'a pas de raccourci, rien ne doit s'afficher.</summary>
public sealed class IndexToShortcutDigitConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int index && index is >= 0 and <= 9
            ? ((index + 1) % 10).ToString(culture)
            : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
