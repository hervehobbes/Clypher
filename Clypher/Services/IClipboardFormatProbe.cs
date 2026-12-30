namespace Clypher.Services;

/// <summary>
/// Sonde d'accès au presse-papiers pour les formats d'exclusion. Isole les appels
/// statiques Clipboard.* (non testables) derrière une interface injectable.
/// </summary>
public interface IClipboardFormatProbe
{
    /// <summary>Le format (enregistré par nom) est-il présent sur le presse-papiers ?
    /// Also true when Windows cannot answer.</summary>
    bool IsFormatAvailable(string formatName);

    /// <summary>Valeur DWORD du format, ou null si absent/illisible. Null means the
    /// clipboard could not be read: the caller then refuses the copy.</summary>
    uint? GetDwordData(string formatName);
}
