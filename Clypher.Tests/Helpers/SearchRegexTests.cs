using Clypher.Helpers;

namespace Clypher.Tests.Helpers;

/// <summary>
/// Validation des motifs de la recherche « /r » : un motif ne déclenche une requête que
/// s'il compile avec les options du moteur NonBacktracking. Les constructions refusées
/// par ce moteur (lookaround, référence arrière, groupe atomique) rendent le motif
/// invalide — c'est aussi ce qui garantit qu'aucun motif ne peut ralentir la fenêtre.
/// </summary>
public class SearchRegexTests
{
    [Fact]
    public void IsValid_WithPlainPattern_ReturnsTrue()
    {
        Assert.True(SearchRegex.IsValid(@"fact\d+"));
    }

    [Fact]
    public void IsValid_WithSyntaxError_ReturnsFalse()
    {
        Assert.False(SearchRegex.IsValid("[a-"));
    }

    [Theory]
    [InlineData("(?=a)")]
    [InlineData(@"(a)\1")]
    [InlineData("(?>a)")]
    public void IsValid_WithUnsupportedConstruct_ReturnsFalse(string pattern)
    {
        Assert.False(SearchRegex.IsValid(pattern));
    }
}
