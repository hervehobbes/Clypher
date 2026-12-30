using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Décision d'exclusion de capture basée sur les formats par lesquels une
/// application signale que son contenu ne doit pas être historisé (gestionnaires
/// de mots de passe, navigation privée). Sémantiques reprises de Ditto
/// (ClipboardViewer.cpp::GetIgnoreClipboardChange) — les 3 formats sont
/// conditionnés à l'option, contrairement à Ditto qui rend « Clipboard Viewer
/// Ignore » inconditionnel.
/// </summary>
internal sealed class ClipboardExclusionDetector
{
    internal const string IgnoreFormat = "Clipboard Viewer Ignore";
    internal const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
    internal const string HistoryFormat = "CanIncludeInClipboardHistory";

    private readonly IClipboardFormatProbe _probe;

    public ClipboardExclusionDetector(IClipboardFormatProbe probe) => _probe = probe;

    /// <summary>
    /// Nom du format qui demande l'exclusion, ou null si la capture est autorisée.
    /// Fail-closed on CanIncludeInClipboardHistory: an unreadable value (null)
    /// refuses the copy — that is exactly the locked-clipboard case, and a refused
    /// copy costs less than a recorded password.
    /// </summary>
    public string? GetExclusionReason(AppSettings settings)
    {
        if (!settings.RespectClipboardExclusionFormats) return null;
        if (_probe.IsFormatAvailable(IgnoreFormat)) return IgnoreFormat;
        if (_probe.IsFormatAvailable(ExcludeFormat)) return ExcludeFormat;
        if (_probe.IsFormatAvailable(HistoryFormat) && _probe.GetDwordData(HistoryFormat) is null or 0)
        {
            return HistoryFormat;
        }
        return null;
    }
}
