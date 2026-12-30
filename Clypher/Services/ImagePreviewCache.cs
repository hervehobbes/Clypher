using System.Windows.Media.Imaging;

namespace Clypher.Services;

/// <summary>
/// Cache LRU borné des aperçus décodés, indexé par identifiant d'entrée.
/// Le survol d'une même liste revient sans cesse sur les mêmes images : sans
/// cache, chaque passage de souris relit <c>image_data</c> en base et redécode.
/// Les bitmaps stockés sont gelés (<see cref="System.Windows.Freezable.Freeze"/>),
/// donc partageables entre threads.
/// </summary>
internal sealed class ImagePreviewCache(int capacity)
{
    private readonly Dictionary<int, BitmapSource> _items = [];

    /// <summary>Identifiants du plus récemment utilisé (tête) au plus ancien (queue).</summary>
    private readonly LinkedList<int> _recency = new();

    public int Count => _items.Count;

    public bool TryGet(int id, out BitmapSource? image)
    {
        if (!_items.TryGetValue(id, out var found))
        {
            image = null;
            return false;
        }

        Touch(id);
        image = found;
        return true;
    }

    public void Set(int id, BitmapSource image)
    {
        _items[id] = image;
        Touch(id);

        while (_items.Count > capacity && _recency.Last is { } oldest)
        {
            _recency.RemoveLast();
            _items.Remove(oldest.Value);
        }
    }

    private void Touch(int id)
    {
        _recency.Remove(id);
        _recency.AddFirst(id);
    }
}
