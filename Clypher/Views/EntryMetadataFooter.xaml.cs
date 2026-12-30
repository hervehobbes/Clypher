using System.Windows;
using System.Windows.Controls;
using Clypher.Models;

namespace Clypher.Views;

/// <summary>Pied de fenêtre partagé affichant les métadonnées d'une entrée
/// (date de capture, application source, et dimensions pour les images).
/// Réutilisé par <see cref="EditEntryWindow"/> et <see cref="ImagePreviewWindow"/>.</summary>
public partial class EntryMetadataFooter : UserControl
{
    public EntryMetadataFooter()
    {
        InitializeComponent();
    }

    public static readonly DependencyProperty EntryProperty =
        DependencyProperty.Register(nameof(Entry), typeof(ClipboardEntry), typeof(EntryMetadataFooter));

    /// <summary>Entrée dont on affiche les métadonnées (CapturedAt, SourceApp).</summary>
    public ClipboardEntry? Entry
    {
        get => (ClipboardEntry?)GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }

    public static readonly DependencyProperty DimensionsProperty =
        DependencyProperty.Register(nameof(Dimensions), typeof(string), typeof(EntryMetadataFooter));

    /// <summary>Dimensions « largeur × hauteur » (images uniquement) ; null pour du texte
    /// masque le groupe correspondant. Calculées côté vue à partir du BitmapSource décodé.</summary>
    public string? Dimensions
    {
        get => (string?)GetValue(DimensionsProperty);
        set => SetValue(DimensionsProperty, value);
    }
}
