using Clypher.Data;

namespace Clypher.Tests.Repositories;

public class FtsQueryTests
{
    [Theory]
    [InlineData("hello", "\"hello\"*")]
    [InlineData("hello world", "\"hello\"* \"world\"*")]
    [InlineData("  spaced   out  ", "\"spaced\"* \"out\"*")]
    [InlineData("%Zo", "\"%Zo\"*")]
    [InlineData("say \"hi\"", "\"say\"* \"\"\"hi\"\"\"*")]
    [InlineData("a OR b", "\"a\"* \"OR\"* \"b\"*")]
    public void FromUserText_QuotesEachWordAsPrefixTerm(string text, string expected)
    {
        Assert.Equal(expected, FtsQuery.FromUserText(text));
    }
}
