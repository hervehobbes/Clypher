using Clypher.Services;

namespace Clypher.Tests.Services;

public class MultiPasteComposerTests
{
    private static readonly string[] AlphaBetaGamma = ["alpha", "bêta", "gamma"];
    private static readonly string[] AlphaSeul = ["alpha"];

    [Fact]
    public void MultiPasteComposer_Compose_ThreeContents_JoinsInOrderWithSeparator()
    {
        var result = MultiPasteComposer.Compose(AlphaBetaGamma, " | ");

        Assert.Equal("alpha | bêta | gamma", result);
    }

    [Fact]
    public void MultiPasteComposer_Compose_SingleContent_ReturnsItBare()
    {
        var result = MultiPasteComposer.Compose(AlphaSeul, " | ");

        Assert.Equal("alpha", result);
    }

    [Fact]
    public void MultiPasteComposer_Compose_EmptyList_ReturnsNull()
    {
        Assert.Null(MultiPasteComposer.Compose(Array.Empty<string?>(), " | "));
    }

    [Fact]
    public void MultiPasteComposer_Compose_NullOrEmptyContents_AreFilteredBeforeJoining()
    {
        var result = MultiPasteComposer.Compose(new string?[] { null, "", "alpha", null, "", "bêta", "" }, " | ");

        Assert.Equal("alpha | bêta", result);
    }

    [Fact]
    public void MultiPasteComposer_Compose_ReverseOrder_JoinsInReverseOrder()
    {
        var result = MultiPasteComposer.Compose(AlphaBetaGamma, " | ", reverseOrder: true);

        Assert.Equal("gamma | bêta | alpha", result);
    }

    [Fact]
    public void MultiPasteComposer_Compose_ReverseOrder_EmptyContentsFilteredThenReversed()
    {
        var result = MultiPasteComposer.Compose(new string?[] { "alpha", null, "", "bêta", null, "gamma", "" }, " | ", reverseOrder: true);

        Assert.Equal("gamma | bêta | alpha", result);
    }

    [Fact]
    public void MultiPasteComposer_Compose_ReverseOrder_SingleContent_ReturnsItBare()
    {
        var result = MultiPasteComposer.Compose(AlphaSeul, " | ", reverseOrder: true);

        Assert.Equal("alpha", result);
    }
}
