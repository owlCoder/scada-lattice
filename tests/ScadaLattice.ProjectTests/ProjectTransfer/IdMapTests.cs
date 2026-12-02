using ScadaLattice.Application.ProjectTransfer;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class IdMapTests
{
    [Fact]
    public void The_same_kind_and_source_identifier_always_map_to_the_same_new_identifier()
    {
        var map = new IdMap();
        var source = Guid.NewGuid();

        var first = map.Map("tag", source);
        var second = map.Map("tag", source);

        Assert.Equal(first, second);
        Assert.NotEqual(source, first);
        Assert.NotEqual(Guid.Empty, first);
    }

    [Fact]
    public void Different_kinds_with_the_same_source_identifier_get_different_identifiers()
    {
        var map = new IdMap();
        var source = Guid.NewGuid();

        Assert.NotEqual(map.Map("tag", source), map.Map("screen", source));
    }

    [Fact]
    public void Kinds_are_compared_case_sensitively()
    {
        var map = new IdMap();
        var source = Guid.NewGuid();

        Assert.NotEqual(map.Map("tag", source), map.Map("Tag", source));
    }

    [Fact]
    public void Identifiers_come_from_the_supplied_generator_in_request_order()
    {
        var generated = new Queue<Guid>(new[] { Guid.NewGuid(), Guid.NewGuid() });
        var expected = generated.ToArray();
        var map = new IdMap(generated.Dequeue);

        Assert.Equal(expected[0], map.Map("tag", Guid.NewGuid()));
        Assert.Equal(expected[1], map.Map("tag", Guid.NewGuid()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void A_missing_kind_is_rejected(string? kind)
    {
        var map = new IdMap();

        Assert.ThrowsAny<ArgumentException>(() => map.Map(kind!, Guid.NewGuid()));
    }

    [Fact]
    public void An_empty_source_identifier_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new IdMap().Map("tag", Guid.Empty));
    }

    [Fact]
    public void An_empty_generated_identifier_is_rejected()
    {
        var map = new IdMap(() => Guid.Empty);

        Assert.Throws<InvalidOperationException>(() => map.Map("tag", Guid.NewGuid()));
    }
}
