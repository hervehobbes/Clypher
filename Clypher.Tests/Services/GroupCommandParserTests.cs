using Clypher.Models;
using Clypher.Services;

namespace Clypher.Tests.Services;

/// <summary>Tests de la logique pure de la commande « /g &lt;groupe&gt; [texte] ».</summary>
public class GroupCommandParserTests
{
    private static readonly string[] GroupsPersoPhotos = ["Perso", "Photos"];

    [Fact]
    public void Parse_ExactName_ReturnsGroupAndEmptyText()
    {
        var groups = new[] { new ClipGroup { Id = 1, Name = "Travail" } };

        var (group, text) = GroupCommandParser.Parse("travail", groups);

        Assert.NotNull(group);
        Assert.Equal("Travail", group!.Name);
        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void Parse_ExactNameWithText_ReturnsGroupAndText()
    {
        var groups = new[] { new ClipGroup { Id = 1, Name = "Travail" } };

        var (group, text) = GroupCommandParser.Parse("TRAVAIL facture 2026", groups);

        Assert.NotNull(group);
        Assert.Equal("Travail", group!.Name);
        Assert.Equal("facture 2026", text);
    }

    [Fact]
    public void Parse_NameWithSpaces_LongestNameWins()
    {
        var groups = new[]
        {
            new ClipGroup { Id = 1, Name = "Mots" },
            new ClipGroup { Id = 2, Name = "Mots de passe" },
        };

        var (group, text) = GroupCommandParser.Parse("mots de passe banque", groups);

        Assert.NotNull(group);
        Assert.Equal("Mots de passe", group!.Name);
        Assert.Equal("banque", text);
    }

    [Fact]
    public void Parse_ExactNameWinsOverLongerPrefix()
    {
        var groups = new[]
        {
            new ClipGroup { Id = 1, Name = "Pro" },
            new ClipGroup { Id = 2, Name = "Projets" },
        };

        var (group, text) = GroupCommandParser.Parse("pro x", groups);

        Assert.NotNull(group);
        Assert.Equal("Pro", group!.Name);
        Assert.Equal("x", text);
    }

    [Fact]
    public void Parse_FirstWordPrefix_ReturnsGroupAndRest()
    {
        var groups = new[] { new ClipGroup { Id = 1, Name = "Travail" } };

        var (group, text) = GroupCommandParser.Parse("tra facture", groups);

        Assert.NotNull(group);
        Assert.Equal("Travail", group!.Name);
        Assert.Equal("facture", text);
    }

    [Fact]
    public void Parse_AmbiguousPrefix_TakesFirstAlphabetically()
    {
        // Ordre d'entrée volontairement non alphabétique : la résolution trie.
        var groups = new[]
        {
            new ClipGroup { Id = 1, Name = "Projets" },
            new ClipGroup { Id = 2, Name = "Perso" },
        };

        var (group, text) = GroupCommandParser.Parse("p", groups);

        Assert.NotNull(group);
        Assert.Equal("Perso", group!.Name);
        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void Parse_UnknownGroup_ReturnsNullAndText()
    {
        var groups = new[] { new ClipGroup { Id = 1, Name = "Travail" } };

        var (group, text) = GroupCommandParser.Parse("zzz facture", groups);

        Assert.Null(group);
        Assert.Equal("zzz facture", text);
    }

    [Fact]
    public void Parse_EmptyInput_ReturnsNullAndEmpty()
    {
        var groups = new[] { new ClipGroup { Id = 1, Name = "Travail" } };

        var (group, text) = GroupCommandParser.Parse("   ", groups);

        Assert.Null(group);
        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void Suggest_ReturnsMatchingNamesSortedAndCapped()
    {
        var groups = new[]
        {
            new ClipGroup { Id = 1, Name = "Travail" },
            new ClipGroup { Id = 2, Name = "Projets" },
            new ClipGroup { Id = 3, Name = "Perso" },
            new ClipGroup { Id = 4, Name = "Photos" },
        };

        var suggestions = GroupCommandParser.Suggest("p", groups, 2);

        Assert.Equal(GroupsPersoPhotos, suggestions);
    }
}
