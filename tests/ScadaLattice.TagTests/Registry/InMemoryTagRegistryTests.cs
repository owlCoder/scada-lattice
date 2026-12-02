using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.TagTests.Registry;

public sealed class InMemoryTagRegistryTests : TagRegistryContractTests
{
    private readonly InMemoryTagStore _store = new();

    protected override Task<TagRegistrySet> CreateAsync() =>
        Task.FromResult(new TagRegistrySet(new InMemoryTagRegistry(_store), new InMemoryTagRegistry(_store)));
}
