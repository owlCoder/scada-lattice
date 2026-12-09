using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Datasets;
using ScadaLattice.Infrastructure.Datasets.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;

namespace ScadaLattice.DatasetTests.Storage;

public sealed class InMemoryDatasetRepositoryTests
{
    private readonly InMemoryDatasetStore _store = new();
    private readonly InMemoryDatasetRepository _repository;

    public InMemoryDatasetRepositoryTests()
    {
        _repository = new InMemoryDatasetRepository(_store);
    }

    [Fact]
    public async Task AddedDataset_IsReturnedById()
    {
        var dataset = DatasetExamples.Create();

        await _repository.AddAsync(dataset);

        Assert.Same(dataset, await _repository.GetAsync(dataset.Id));
    }

    [Fact]
    public async Task UnknownId_ReturnsNull()
    {
        Assert.Null(await _repository.GetAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task AddingTheSameIdTwice_FailsAndKeepsTheFirstDataset()
    {
        var first = DatasetExamples.Create();
        await _repository.AddAsync(first);

        var error = await Assert.ThrowsAsync<DuplicateDatasetException>(
            () => _repository.AddAsync(DatasetExamples.Create(id: first.Id)));

        Assert.Equal(first.Id, error.DatasetId);
        Assert.Same(first, await _repository.GetAsync(first.Id));
    }

    [Fact]
    public async Task ListAsync_ReturnsOnlyTheProjectsDatasets_OldestImportFirst()
    {
        var projectId = Guid.NewGuid();
        var newer = DatasetExamples.Create(projectId: projectId, importedAt: DatasetExamples.Start.AddHours(2));
        var older = DatasetExamples.Create(projectId: projectId, importedAt: DatasetExamples.Start.AddHours(1));
        await _repository.AddAsync(newer);
        await _repository.AddAsync(older);
        await _repository.AddAsync(DatasetExamples.Create());

        var datasets = await _repository.ListAsync(projectId);

        Assert.Equal(new[] { older.Id, newer.Id }, datasets.Select(dataset => dataset.Id));
    }

    [Fact]
    public async Task Restore_RemovesDatasetsAddedAfterCapture()
    {
        var kept = DatasetExamples.Create();
        await _repository.AddAsync(kept);
        var snapshot = _store.Capture();
        var added = DatasetExamples.Create();
        await _repository.AddAsync(added);

        _store.Restore(snapshot);

        Assert.Same(kept, await _repository.GetAsync(kept.Id));
        Assert.Null(await _repository.GetAsync(added.Id));
    }

    [Fact]
    public async Task FailedUnitOfWork_LeavesNoDatasetBehind()
    {
        using var services = new ServiceCollection()
            .AddInMemoryProjectRepository()
            .AddInMemoryDatasetRepository()
            .BuildServiceProvider();
        var repository = services.GetRequiredService<IDatasetRepository>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var dataset = DatasetExamples.Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync(async token =>
        {
            await repository.AddAsync(dataset, token);
            throw new InvalidOperationException("Failure after the dataset was added.");
        }));

        Assert.Null(await repository.GetAsync(dataset.Id));
    }
}
