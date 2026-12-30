using System.Globalization;
using Clypher.Converters;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Tests.Converters;

public class TagsToTooltipConverterTests
{
    [Fact]
    public void Format_SansTag_RendUneChaineVide()
    {
        Assert.Equal(string.Empty, TagsToTooltipConverter.Format(null, CultureInfo.InvariantCulture));
        Assert.Equal(string.Empty, TagsToTooltipConverter.Format(new List<Tag>(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Format_TroisTags_UnParLigne()
    {
        var tags = new List<Tag> { new() { Name = "a" }, new() { Name = "b" }, new() { Name = "c" } };

        var result = TagsToTooltipConverter.Format(tags, CultureInfo.InvariantCulture);

        Assert.Equal("a\nb\nc", result);
    }

    [Fact]
    public void Format_DixTags_LesListeTousSansMentionDeReste()
    {
        var tags = Enumerable.Range(1, 10).Select(i => new Tag { Name = $"t{i}" }).ToList();

        var result = TagsToTooltipConverter.Format(tags, CultureInfo.InvariantCulture);

        // L'égalité avec la jointure complète verrouille la frontière du plafond :
        // pour exactement MaxTagsShown tags, aucune ligne « … et N de plus » ne doit suivre.
        Assert.Equal(string.Join("\n", tags.Select(t => t.Name)), result);
    }

    [Fact]
    public void Format_OnzeTags_TronqueADixEtAnnonceLeReste()
    {
        var tags = Enumerable.Range(1, TagsToTooltipConverter.MaxTagsShown + 1)
            .Select(i => new Tag { Name = $"t{i}" }).ToList();
        var format = Strings.ResourceManager.GetString("QuickSearch_Tooltip_MoreTags", Strings.Culture)!;
        var attendu = string.Join("\n", tags.Take(TagsToTooltipConverter.MaxTagsShown).Select(t => t.Name))
            + "\n" + string.Format(CultureInfo.InvariantCulture, format, 1);

        var result = TagsToTooltipConverter.Format(tags, CultureInfo.InvariantCulture);

        Assert.Equal(attendu, result);
    }
}
