using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Registry;

/// <summary>
/// The in-memory tag store joins the SC-01 project unit of work, as import and copy require.
/// </summary>
public class InMemoryTagTransactionTests
{
    private readonly InMemoryTagStore _tagStore = new();
    private readonly InMemoryTagRegistry _registry;
    private readonly InMemoryUnitOfWork _unitOfWork;

    public InMemoryTagTransactionTests()
    {
        _registry = new InMemoryTagRegistry(_tagStore);
        _unitOfWork = new InMemoryUnitOfWork(new InMemoryProjectStore(), new IInMemoryTransactionParticipant[] { _tagStore });
    }

    [Fact]
    public async Task A_failed_unit_of_work_undoes_added_and_removed_tags()
    {
        var kept = TagExamples.Level(sourceId: TagExamples.InstanceB);
        await _registry.AddAsync(new[] { kept });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _unitOfWork.ExecuteAsync(async token =>
        {
            await _registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA), token);
            await _registry.RemoveSourceAsync(TagExamples.ProjectId, TagExamples.InstanceB, token);
            throw new InvalidOperationException("Import failed.");
        }));

        Assert.Empty(await _registry.ListAsync(TagExamples.ProjectId, TagExamples.InstanceA));
        Assert.Equal(kept, Assert.Single(await _registry.ListAsync(TagExamples.ProjectId, TagExamples.InstanceB)));
    }

    [Fact]
    public async Task A_completed_unit_of_work_keeps_its_tags()
    {
        await _unitOfWork.ExecuteAsync(token => _registry.AddAsync(TagExamples.Tank(), token));

        Assert.Equal(3, (await _registry.ListAsync(TagExamples.ProjectId)).Count);
    }

    [Fact]
    public void Restore_rejects_a_snapshot_from_elsewhere()
    {
        Assert.Throws<ArgumentException>(() => _tagStore.Restore(new object()));
    }
}
