using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.TagTests.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

/// <summary>While its tags exist, the store used by the application passes the whole store contract.</summary>
public sealed class RegisteredTagValueStoreContractTests : CurrentTagValueStoreContractTests
{
    protected override ICurrentTagValueStore Store { get; } =
        new RegisteredTagValueStore(new InMemoryCurrentTagValueStore(), new EveryTagExists());

    private sealed class EveryTagExists : ITagLookup
    {
        public Task<TagDefinition?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
            Task.FromResult<TagDefinition?>(TagExamples.Level(projectId: projectId, id: tagId));

        public Task<TagDefinition?> FindAsync(
            Guid projectId, Guid sourceId, string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TagDefinition>> ListAsync(
            Guid projectId, Guid? sourceId = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
