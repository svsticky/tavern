using Backend.Utils;
using Xunit;

namespace Backend.Tests.Utils;

public class StringUtilsTests
{
    [Theory]
    [InlineData("a\r\nb", "a\nb")]
    [InlineData("a\rb", "a\nb")]
    [InlineData("a\r\n\r\nb\rc\nd", "a\n\nb\nc\nd")]
    [InlineData("no breaks", "no breaks")]
    [InlineData("", "")]
    public void NormalizeLineEndings_ConvertsAllLineBreaksToLf(string input, string expected)
    {
        Assert.Equal(expected, StringUtils.NormalizeLineEndings(input));
    }

    [Fact]
    public void NormalizeLineEndings_Null_ReturnsNull()
    {
        Assert.Null(StringUtils.NormalizeLineEndings(null));
    }
}
