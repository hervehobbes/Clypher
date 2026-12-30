using Clypher.Helpers;
using Clypher.Resources;

namespace Clypher.Models;

/// <summary>Échec d'une transformation (règle au motif invalide, script qui
/// lève) : la transformation est sautée sans interrompre le pipeline — un
/// échec n'empêche jamais le collage. Porte une raison courte
/// pour l'affichage ; le détail de l'exception vit dans le journal
/// (ErrorLog, catégorie <c>transform</c> ou <c>script</c>).</summary>
public sealed record TransformFailure(TransformKind Kind, string Name, TransformFailureReason Reason)
{
    /// <summary>Lignes courtes de la palette, une par transformation en échec :
    /// « Règle « X » ignorée : motif invalide » / « Script « Y » ignoré :
    /// erreur d'exécution ». Les doublons (même transformation échouant sur
    /// plusieurs entrées collées) sont fusionnés ; l'ordre de première
    /// apparition est conservé.</summary>
    public static IReadOnlyList<string> BuildPaletteLines(IEnumerable<TransformFailure> failures) =>
        failures
            .Distinct()
            .Select(f => string.Format(AppCulture.Formatting,
                f.Kind == TransformKind.Rule ? Strings.QuickSearch_Palette_Failure_Rule : Strings.QuickSearch_Palette_Failure_Script,
                f.Name, ReasonLabel(f.Reason)))
            .ToList();

    private static string ReasonLabel(TransformFailureReason reason) => reason switch
    {
        TransformFailureReason.Timeout => Strings.QuickSearch_Palette_Reason_Timeout,
        TransformFailureReason.InvalidPattern => Strings.QuickSearch_Palette_Reason_InvalidPattern,
        TransformFailureReason.ScriptError => Strings.QuickSearch_Palette_Reason_ScriptError,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };
}
