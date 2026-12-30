using System.ComponentModel;
using System.Runtime.CompilerServices;
using Clypher.Data;

namespace Clypher.Models;

public class ClipboardEntry : INotifyPropertyChanged
{
    private int _id;
    private string? _content = string.Empty;
    private string _preview = string.Empty;
    private ContentType _contentType;
    private string? _sourceApp;
    private DateTime _capturedAt;
    private bool _isPinned;
    private int? _groupId;
    private int _workspaceId = Workspace.DefaultId;
    private List<Tag> _tags = [];
    private byte[]? _thumbnailData;
    private byte[]? _imageData;
    private string? _htmlData;
    private bool _hasHtml;
    private DateTime? _deletedAt;
    private int _pasteCount;
    private DateTime? _lastPastedAt;

    public int Id { get => _id; set => SetField(ref _id, value); }

    /// <summary>Texte intégral. Absent des entrées lues pour une liste (cf.
    /// <see cref="Preview"/>) tant que IClipboardService.EnsureContentAsync ne l'a pas
    /// chargé : le lire avant lève <see cref="InvalidOperationException"/>.</summary>
    public string Content
    {
        get => _content ?? throw new InvalidOperationException(
            $"Content of entry {_id} not loaded: call EnsureContentAsync before reading it.");
        set
        {
            if (SetField(ref _content, value)) Preview = EntryPreview.From(value);
        }
    }

    /// <summary>Vrai si <see cref="Content"/> peut être lu.</summary>
    public bool IsContentLoaded => _content is not null;

    /// <summary>Aperçu court (EntryPreview.MaxLength caractères au plus), seul texte
    /// des entrées lues pour une liste.</summary>
    public string Preview { get => _preview; set => SetField(ref _preview, value); }

    // Entrées de liste : le texte intégral n'est pas lu (ClipboardRepository.MapListRow).
    internal void MarkContentNotLoaded() => _content = null;

    public ContentType ContentType { get => _contentType; set => SetField(ref _contentType, value); }
    public string? SourceApp { get => _sourceApp; set => SetField(ref _sourceApp, value); }
    public DateTime CapturedAt { get => _capturedAt; set => SetField(ref _capturedAt, value); }
    public bool IsPinned { get => _isPinned; set => SetField(ref _isPinned, value); }
    public int? GroupId { get => _groupId; set => SetField(ref _groupId, value); }
    public int WorkspaceId { get => _workspaceId; set => SetField(ref _workspaceId, value); }
    public List<Tag> Tags { get => _tags; set => SetField(ref _tags, value); }
    public byte[]? ThumbnailData { get => _thumbnailData; set => SetField(ref _thumbnailData, value); }

    /// <summary>Date de soft delete (NULL = entrée active). Non modifiée par le trim
    /// ou le pin/restore (cf. règles soft delete).</summary>
    public DateTime? DeletedAt
    {
        get => _deletedAt;
        set
        {
            if (SetField(ref _deletedAt, value))
            {
                // IsDeleted est dérivé de DeletedAt : notifier pour les DataTriggers XAML.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDeleted)));
            }
        }
    }

    /// <summary>Vrai si l'entrée est soft-deletée. Non observable en soi (notifié via DeletedAt).</summary>
    public bool IsDeleted => _deletedAt is not null;

    /// <summary>Nombre de collages de cette entrée. Incrémenté au collage uniquement,
    /// jamais à la capture. Non rétro-remplissable (0 pour les entrées antérieures
    /// à la migration 9).</summary>
    public int PasteCount { get => _pasteCount; set => SetField(ref _pasteCount, value); }

    /// <summary>Date du dernier collage (NULL = jamais collée).</summary>
    public DateTime? LastPastedAt { get => _lastPastedAt; set => SetField(ref _lastPastedAt, value); }

    /// <summary>Octets bruts de l'image capturée. Utilisés pour générer la vignette
    /// à la capture, et pour le collage complet depuis l'historique.</summary>
    public byte[]? ImageData { get => _imageData; set => SetField(ref _imageData, value); }

    /// <summary>Fragment CF_HTML brut capturé à côté du texte, ou null. Écrit par
    /// AddAsync ; jamais relu par les lectures d'entrées (cf. GetHtmlDataAsync).</summary>
    public string? HtmlData { get => _htmlData; set => SetField(ref _htmlData, value); }

    /// <summary>Vrai si l'entrée porte un fragment HTML. Posé par les lectures de liste,
    /// qui ne chargent pas <see cref="HtmlData"/>.</summary>
    public bool HasHtml { get => _hasHtml; set => SetField(ref _hasHtml, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
