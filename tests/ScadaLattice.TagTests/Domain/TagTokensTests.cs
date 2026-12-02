using ScadaLattice.Domain.Tags;

namespace ScadaLattice.TagTests.Domain;

public class TagTokensTests
{
    [Fact]
    public void Tokens_match_the_specification_examples()
    {
        Assert.Equal("float", TagTokens.ToToken(TagDataType.Float));
        Assert.Equal("integer", TagTokens.ToToken(TagDataType.Integer));
        Assert.Equal("boolean", TagTokens.ToToken(TagDataType.Boolean));
        Assert.Equal("read", TagTokens.ToToken(TagAccess.Read));
        Assert.Equal("readwrite", TagTokens.ToToken(TagAccess.ReadWrite));
        Assert.Equal("GOOD", TagTokens.ToToken(TagQuality.Good));
        Assert.Equal("UNCERTAIN", TagTokens.ToToken(TagQuality.Uncertain));
        Assert.Equal("BAD", TagTokens.ToToken(TagQuality.Bad));
        Assert.Equal("STALE", TagTokens.ToToken(TagQuality.Stale));
        Assert.Equal("simulator", TagTokens.ToToken(TagSourceKind.Simulator));
        Assert.Equal("csv", TagTokens.ToToken(TagSourceKind.Csv));
    }

    [Fact]
    public void Every_value_round_trips()
    {
        foreach (var value in Enum.GetValues<TagDataType>())
        {
            Assert.True(TagTokens.TryParseDataType(TagTokens.ToToken(value), out var parsed));
            Assert.Equal(value, parsed);
        }

        foreach (var value in Enum.GetValues<TagAccess>())
        {
            Assert.True(TagTokens.TryParseAccess(TagTokens.ToToken(value), out var parsed));
            Assert.Equal(value, parsed);
        }

        foreach (var value in Enum.GetValues<TagQuality>())
        {
            Assert.True(TagTokens.TryParseQuality(TagTokens.ToToken(value), out var parsed));
            Assert.Equal(value, parsed);
        }

        foreach (var value in Enum.GetValues<TagSourceKind>())
        {
            Assert.True(TagTokens.TryParseSourceKind(TagTokens.ToToken(value), out var parsed));
            Assert.Equal(value, parsed);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Float")]
    [InlineData("double")]
    [InlineData("string")]
    public void Unknown_or_differently_cased_type_tokens_are_not_parsed(string? token)
    {
        Assert.False(TagTokens.TryParseDataType(token, out _));
    }

    [Fact]
    public void Quality_access_and_source_tokens_are_case_sensitive()
    {
        Assert.False(TagTokens.TryParseQuality("good", out _));
        Assert.False(TagTokens.TryParseAccess("READ", out _));
        Assert.False(TagTokens.TryParseSourceKind("CSV", out _));
    }

    [Fact]
    public void ToToken_rejects_an_undefined_value()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TagTokens.ToToken((TagDataType)99));
    }
}
