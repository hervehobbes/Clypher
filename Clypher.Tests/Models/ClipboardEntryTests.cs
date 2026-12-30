using Clypher.Models;

namespace Clypher.Tests.Models;

public class ClipboardEntryTests
{
    [Fact]
    public void NewEntry_HasContentLoaded()
    {
        var entry = new ClipboardEntry();

        Assert.True(entry.IsContentLoaded);
        Assert.Equal(string.Empty, entry.Content);
    }

    [Fact]
    public void Content_WhenNotLoaded_Throws()
    {
        var entry = new ClipboardEntry();
        entry.MarkContentNotLoaded();

        Assert.False(entry.IsContentLoaded);
        Assert.Throws<InvalidOperationException>(() => entry.Content);
    }

    [Fact]
    public void SettingContent_UpdatesPreviewAndMarksLoaded()
    {
        var entry = new ClipboardEntry();
        entry.MarkContentNotLoaded();

        entry.Content = new string('e', 1000);

        Assert.True(entry.IsContentLoaded);
        Assert.Equal(300, entry.Preview.Length);
        Assert.Equal(new string('e', 300), entry.Preview);
    }
}
