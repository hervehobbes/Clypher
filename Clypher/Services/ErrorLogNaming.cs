using Clypher.Models;

namespace Clypher.Services;

/// <summary>Nommage des fichiers de journal d'erreur : horodatage à la milliseconde,
/// puis suffixe anti-collision — deux erreurs dans la même seconde ne s'écrasent plus
/// (l'ancien nommage à la seconde écrasait silencieusement).</summary>
public static class ErrorLogNaming
{
    /// <summary>Construit le nom du fichier de journal : <c>{category}-error-{yyyyMMdd-HHmmss-fff}.log</c>,
    /// ou <c>crash-{yyyyMMdd-HHmmss-fff}.log</c> pour la catégorie <see cref="ErrorLogEntry.CrashCategory"/>
    /// (nom historique, cf. ci-dessous). Si ce nom est déjà pris (collision à la
    /// milliseconde), suffixe <c>-2</c>, <c>-3</c>… jusqu'au premier nom libre.</summary>
    public static string BuildFileName(string category, DateTime timestamp, Func<string, bool> fileExists)
    {
        // Les crashs gardent leur nom historique « crash-{ts}.log » : ErrorLogEntry le
        // reconnaît par préfixe, et « crash-error-{ts}.log » y échouerait silencieusement
        // (le lecteur couperait sur « crash- » puis buterait sur « error- » comme horodatage).
        var motif = category == ErrorLogEntry.CrashCategory
            ? $"crash-{timestamp:yyyyMMdd-HHmmss-fff}"
            : $"{category}-error-{timestamp:yyyyMMdd-HHmmss-fff}";

        var baseName = $"{motif}.log";
        if (!fileExists(baseName))
        {
            return baseName;
        }

#pragma warning disable S1994 // Boucle sans borne voulue : s'arrête au premier nom libre
        for (var suffix = 2; ; suffix++)
        {
            var candidate = $"{motif}-{suffix}.log";
            if (!fileExists(candidate))
            {
                return candidate;
            }
        }
#pragma warning restore S1994
    }
}
