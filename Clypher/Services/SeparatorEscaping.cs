using System.Text;

namespace Clypher.Services;

/// <summary>
/// Décode la forme stockée du séparateur de collage multiple
/// (<see cref="Models.AppSettings.MultiPasteSeparator"/>).
/// </summary>
internal static class SeparatorEscaping
{
    /// <summary>Séparateur par défaut : saut de ligne.</summary>
    private const string DefaultSeparator = "\n";

    /// <summary>
    /// Convertit la forme stockée en séparateur réel : "\n" → LF, "\r" → CR,
    /// "\t" → tabulation, "\\" → un antislash littéral. Toute autre séquence "\x"
    /// (ou un antislash final isolé) est conservée telle quelle, antislash compris.
    /// Parcours gauche → droite en un seul passage : pas de Replace en chaîne, qui
    /// réinterpréterait le résultat des remplacements précédents ("\\" + "n" ne doit
    /// jamais devenir un LF). null ou chaîne vide → saut de ligne (on ne colle jamais
    /// sans séparateur par accident).
    /// </summary>
    public static string Decode(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return DefaultSeparator;

        var builder = new StringBuilder(stored.Length);
        for (var i = 0; i < stored.Length; i++)
        {
            var c = stored[i];
            if (c != '\\' || i == stored.Length - 1)
            {
                builder.Append(c);
                continue;
            }

#pragma warning disable S127 // i++ consomme le caractère échappé
            switch (stored[i + 1])
            {
                case 'n':
                    builder.Append('\n');
                    i++;
                    break;
                case 'r':
                    builder.Append('\r');
                    i++;
                    break;
                case 't':
                    builder.Append('\t');
                    i++;
                    break;
                case '\\':
                    builder.Append('\\');
                    i++;
                    break;
                default:
                    // Séquence d'échappement inconnue : conservée telle quelle.
                    builder.Append(c);
                    break;
            }
#pragma warning restore S127
        }

        return builder.ToString();
    }
}
