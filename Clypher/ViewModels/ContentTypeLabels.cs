using Clypher.Models;
using Clypher.Resources;

namespace Clypher.ViewModels;

/// <summary>Libellé affiché d'un type de contenu, commun à la palette de filtres et aux Statistiques.</summary>
public static class ContentTypeLabels
{
    /// <summary>Rend le libellé traduit du type, ou le nom de la valeur si elle n'a pas de libellé.</summary>
    public static string Of(ContentType type) => type switch
    {
        ContentType.Text => Strings.QuickSearch_TypeFilter_Text,
        ContentType.Image => Strings.QuickSearch_TypeFilter_Image,
        ContentType.Files => Strings.QuickSearch_TypeFilter_Files,
        _ => type.ToString(),
    };
}
