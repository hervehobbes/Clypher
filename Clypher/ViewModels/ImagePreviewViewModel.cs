using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Clypher.Models;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Fenêtre de prévisualisation d'image en lecture seule : charge l'image
/// complète (préchargée ou à la demande via le service) et expose ses métadonnées.</summary>
public sealed class ImagePreviewViewModel : BaseViewModel
{
    private readonly IClipboardService _service;
    private BitmapSource? _imageSource;
    private string? _dimensions;

    public ClipboardEntry Entry { get; }

    public BitmapSource? ImageSource
    {
        get => _imageSource;
        private set => SetProperty(ref _imageSource, value);
    }

    /// <summary>Dimensions « largeur × hauteur » de l'image décodée, ou null tant que non chargée.</summary>
    public string? Dimensions
    {
        get => _dimensions;
        private set => SetProperty(ref _dimensions, value);
    }

    public ICommand CloseCommand { get; }

    public event EventHandler? Closed;

    public ImagePreviewViewModel(IClipboardService service, ClipboardEntry entry)
    {
        _service = service;
        Entry = entry;
        CloseCommand = new RelayCommand(() => Closed?.Invoke(this, EventArgs.Empty));
    }

    public async Task LoadAsync()
    {
        var imageBytes = Entry.ImageData is { Length: > 0 } loaded
            ? loaded
            : await _service.GetImageDataAsync(Entry.Id);

        if (imageBytes is not { Length: > 0 }) return;

        using var stream = new MemoryStream(imageBytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();

        ImageSource = bitmap;
        Dimensions = $"{bitmap.PixelWidth} × {bitmap.PixelHeight}";
    }
}
