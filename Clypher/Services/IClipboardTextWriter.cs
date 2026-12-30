namespace Clypher.Services;

/// <summary>Pose du texte brut sur le presse-papiers Windows.</summary>
public interface IClipboardTextWriter
{
    /// <summary>Remplace le contenu du presse-papiers par <paramref name="text"/>.</summary>
    void SetText(string text);
}
