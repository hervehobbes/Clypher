using System.Globalization;
using Clypher.Helpers;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class TrashContentsTests
{
    [Theory]
    [InlineData(1, 0, "Common_Trash_Entries_One", null)]
    [InlineData(3, 0, "Common_Trash_Entries_Many", null)]
    [InlineData(0, 1, null, "Common_Trash_Workspaces_One")]
    [InlineData(0, 2, null, "Common_Trash_Workspaces_Many")]
    [InlineData(2, 1, "Common_Trash_Entries_Many", "Common_Trash_Workspaces_One")]
    public void Describe_PicksSingularAndPluralKeys(int entries, int workspaces, string? entriesKey, string? workspacesKey)
    {
        var fr = CultureInfo.GetCultureInfo("fr");

        var entriesPart = entriesKey is null ? null
            : string.Format(AppCulture.Formatting, Strings.ResourceManager.GetString(entriesKey, fr)!, entries);
        var workspacesPart = workspacesKey is null ? null
            : string.Format(AppCulture.Formatting, Strings.ResourceManager.GetString(workspacesKey, fr)!, workspaces);
        var expected = (entriesPart, workspacesPart) switch
        {
            ({ } e, { } w) => string.Format(AppCulture.Formatting,
                Strings.ResourceManager.GetString("Common_Trash_Both", fr)!, e, w),
            ({ } e, null) => e,
            (null, { } w) => w,
            _ => string.Empty,
        };

        Assert.Equal(expected, TrashContents.Describe(new TrashContents(entries, workspaces), fr));
    }
}
