namespace Clypher.Models;

/// <summary>
/// Bilan d'un import de base Ditto : clips lus en première passe, ventilation
/// des insertions et des exclusions. <see cref="TotalImporte"/> agrège les
/// trois compteurs d'insertion.
/// </summary>
public sealed record DittoImportReport(
    int ClipsLus,
    int TexteImporte,
    int ImagesImportees,
    int FichiersImportes,
    int IgnoresPreference,
    int IgnoresFormat,
    int Erreurs)
{
    public int TotalImporte => TexteImporte + ImagesImportees + FichiersImportes;
}
