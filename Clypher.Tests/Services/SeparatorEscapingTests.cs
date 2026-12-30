using Clypher.Services;

namespace Clypher.Tests.Services;

public class SeparatorEscapingTests
{
    [Fact]
    public void SeparatorEscaping_Decode_EscapedNewline_YieldsLineFeed()
    {
        Assert.Equal("\n", SeparatorEscaping.Decode("\\n"));
    }

    [Fact]
    public void SeparatorEscaping_Decode_EscapedTab_YieldsTab()
    {
        Assert.Equal("\t", SeparatorEscaping.Decode("\\t"));
    }

    [Fact]
    public void SeparatorEscaping_Decode_EscapedBackslashFollowedByN_YieldsLiteralBackslashAndN()
    {
        // Prouve le passage unique : "\\n" stocké (antislash échappé + n) ne doit pas
        // devenir un LF — un Replace en chaîne le réinterpréterait.
        Assert.Equal("\\n", SeparatorEscaping.Decode("\\\\n"));
    }

    [Fact]
    public void SeparatorEscaping_Decode_PlainSeparator_Unchanged()
    {
        Assert.Equal(", ", SeparatorEscaping.Decode(", "));
    }

    [Fact]
    public void SeparatorEscaping_Decode_NullOrEmpty_YieldsLineFeed()
    {
        Assert.Equal("\n", SeparatorEscaping.Decode(null));
        Assert.Equal("\n", SeparatorEscaping.Decode(string.Empty));
    }

    [Fact]
    public void SeparatorEscaping_Decode_UnknownSequence_Unchanged()
    {
        Assert.Equal("\\z", SeparatorEscaping.Decode("\\z"));
    }
}
