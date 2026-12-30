namespace Clypher.Models;

/// <summary>
/// Bilan d'un export .dto : entrées écrites dans le fichier, images écartées
/// (le format ne les porte pas, elles sont comptées puis ignorées).
/// </summary>
public sealed record DittoExportReport(int EntreesExportees, int ImagesIgnorees);
