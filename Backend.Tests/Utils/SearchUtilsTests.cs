using Backend.Utils;

namespace Backend.Tests.Utils;

public class SearchUtilsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Tokenize_EmptyQuery_ReturnsNoTerms(string? search)
    {
        Assert.Empty(SearchUtils.Tokenize(search));
    }

    [Fact]
    public void Tokenize_SplitsLowercasesAndDeduplicatesWords()
    {
        Assert.Equal(["jansen", "jan"], SearchUtils.Tokenize("  Jansen,  JAN jan "));
    }

    [Fact]
    public void Tokenize_LimitsTheNumberOfTerms()
    {
        Assert.Equal(SearchUtils.MaxTerms, SearchUtils.Tokenize("a b c d e f g h i j k").Count);
    }

    [Theory]
    [InlineData("06 1234 5678", "0612345678")]
    [InlineData("+31 6-1234", "061234")]
    [InlineData("0031 (6) 12", "0612")]
    [InlineData("1234567", "1234567")]
    public void Tokenize_PhoneLikeQuery_KeepsOneNormalizedNumber(string search, string expected)
    {
        Assert.Equal([expected], SearchUtils.Tokenize(search));
    }

    [Theory]
    [InlineData("+31612345678", "0612345678")]
    [InlineData("0031612", "0612")]
    [InlineData("+44 20 7946", "44207946")]
    [InlineData("06-12.34", "061234")]
    [InlineData("12", null)]
    [InlineData("+31", null)]
    [InlineData("jan", null)]
    public void NormalizePhoneNumber_NormalizesFormattingAndCountryCode(string value, string? expected)
    {
        Assert.Equal(expected, SearchUtils.NormalizePhoneNumber(value));
    }
}
