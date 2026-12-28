using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues;

namespace ScadaLattice.TagTests.Quality;

public sealed class InMemoryCurrentTagValueStoreTests : CurrentTagValueStoreContractTests
{
    protected override ICurrentTagValueStore Store { get; } = new InMemoryCurrentTagValueStore();
}
