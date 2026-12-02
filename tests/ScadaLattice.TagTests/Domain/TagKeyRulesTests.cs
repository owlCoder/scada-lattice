using ScadaLattice.Domain.Tags;

namespace ScadaLattice.TagTests.Domain;

public class TagKeyRulesTests
{
    [Theory]
    [InlineData("level")]
    [InlineData("pump.enabled")]
    [InlineData("pump_enabled")]
    [InlineData("tank-01.level")]
    [InlineData("q")]
    public void Require_accepts_manifest_and_telemetry_keys(string key)
    {
        Assert.Equal(key, TagKeyRules.Require(key));
    }

    [Fact]
    public void Require_keeps_the_case_of_the_key()
    {
        Assert.Equal("Level", TagKeyRules.Require("Level"));
    }

    [Fact]
    public void Require_accepts_sixty_four_characters_and_rejects_sixty_five()
    {
        var longest = "a" + new string('b', TagKeyRules.MaxLength - 1);

        Assert.Equal(longest, TagKeyRules.Require(longest));
        Assert.Throws<InvalidTagKeyException>(() => TagKeyRules.Require(longest + "c"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" level")]
    [InlineData("level ")]
    [InlineData("tank level")]
    [InlineData("1level")]
    [InlineData(".level")]
    [InlineData("_level")]
    [InlineData("tank/level")]
    [InlineData("nivó")]
    [InlineData("level\n")]
    public void Require_rejects_keys_outside_the_rules(string? key)
    {
        var exception = Assert.Throws<InvalidTagKeyException>(() => TagKeyRules.Require(key));

        Assert.Equal(InvalidTagKeyException.ErrorCode, exception.Code);
    }
}
