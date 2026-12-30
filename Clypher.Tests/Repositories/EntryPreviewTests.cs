using Clypher.Data;

namespace Clypher.Tests.Repositories;

public class EntryPreviewTests
{
    [Fact]
    public void From_ShortContent_ReturnsWholeContent()
    {
        var content = "texte court";

        Assert.Same(content, EntryPreview.From(content));
    }

    [Fact]
    public void From_LongContent_KeepsFirst300Chars()
    {
        var content = new string('a', 1000);

        var preview = EntryPreview.From(content);

        Assert.Equal(300, preview.Length);
        Assert.Equal(content[..300], preview);
    }

    [Fact]
    public void From_DoesNotSplitSurrogatePair()
    {
        // 299 ASCII puis une paire de substitution (émoji) : la coupe au 300ᵉ
        // caractère UTF-16 tomberait au milieu de la paire — elle doit reculer d'un.
        var content = new string('b', 299) + "🙂" + "suite";

        var preview = EntryPreview.From(content);

        Assert.Equal(299, preview.Length);
        Assert.Equal(content[..299], preview);
    }
}
