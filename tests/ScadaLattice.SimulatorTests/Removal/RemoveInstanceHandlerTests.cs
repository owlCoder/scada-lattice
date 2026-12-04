using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Removal;

public class RemoveInstanceHandlerTests
{
    private const string User = "engineer-1";

    private readonly InMemoryProjectRepository _projects;
    private readonly InMemorySimulatorInstanceRepository _instances = new();
    private readonly InMemoryTagRegistry _tags;
    private readonly IUnitOfWork _unitOfWork;
    private readonly RegisterInstanceHandler _register;
    private readonly RemoveInstanceHandler _remove;
    private readonly Guid _projectId = Guid.NewGuid();

    public RemoveInstanceHandlerTests()
    {
        var store = new InMemoryProjectStore();
        var tagStore = new InMemoryTagStore();
        _projects = new InMemoryProjectRepository(store);
        _tags = new InMemoryTagRegistry(tagStore);
        _unitOfWork = new InMemoryUnitOfWork(store, new IInMemoryTransactionParticipant[] { tagStore, _instances });

        var lookup = new ProjectLookup(_projects);
        _register = new RegisterInstanceHandler(
            new SimulatorCatalog(new[] { new TankModelFactory() }),
            _instances,
            lookup,
            _unitOfWork,
            TimeProvider.System,
            new SimulatorTagRegistrar(_tags));
        _remove = new RemoveInstanceHandler(_instances, _tags, lookup, _unitOfWork, TimeProvider.System);

        AddProject(_projectId, "Postrojenje A");
    }
    
    [Fact]
    public async Task ExistingInstance_IsRemovedTogetherWithItsTags()
    {
        var instanceId = await Register("tank-01");

        var result = await _remove.HandleAsync(new RemoveInstanceCommand(_projectId, instanceId, User));

        Assert.Equal(instanceId, result.InstanceId);
        Assert.Equal(2, result.RemovedTagCount);
        Assert.Null(await _instances.GetAsync(_projectId, instanceId));
        Assert.Empty(await _tags.ListAsync(_projectId, instanceId));
    }

    [Fact]
    public async Task Removal_RaisesProjectConfigVersionByOne()
    {
        var instanceId = await Register("tank-01");
        var before = await ConfigVersion(_projectId);

        var result = await _remove.HandleAsync(new RemoveInstanceCommand(_projectId, instanceId, User));

        Assert.Equal(before + 1, result.ProjectConfigVersion);
        Assert.Equal(before + 1, await ConfigVersion(_projectId));
    }

    [Fact]
    public async Task OtherInstance_KeepsItsTags()
    {
        var first = await Register("tank-01");
        var second = await Register("tank-02");

        await _remove.HandleAsync(new RemoveInstanceCommand(_projectId, first, User));

        Assert.NotNull(await _instances.GetAsync(_projectId, second));
        Assert.Equal(2, (await _tags.ListAsync(_projectId, second)).Count);
        Assert.Equal(2, (await _tags.ListAsync(_projectId)).Count);
    }

    [Fact]
    public async Task NameCanBeUsedAgain_AfterRemoval()
    {
        var first = await Register("tank-01");
        await _remove.HandleAsync(new RemoveInstanceCommand(_projectId, first, User));

        var second = await Register("tank-01");

        Assert.NotEqual(first, second);
        Assert.Single(await _instances.ListAsync(_projectId));
    }

    [Fact]
    public async Task UnknownInstance_IsRejected_AndChangesNothing()
    {
        var instanceId = await Register("tank-01");
        var before = await ConfigVersion(_projectId);

        await Assert.ThrowsAsync<SimulatorInstanceNotFoundException>(
            () => _remove.HandleAsync(new RemoveInstanceCommand(_projectId, Guid.NewGuid(), User)));

        await AssertStillThere(_projectId, instanceId, before);
    }

    [Fact]
    public async Task InstanceOfAnotherProject_IsNotFound_AndStays()
    {
        var otherProjectId = Guid.NewGuid();
        AddProject(otherProjectId, "Postrojenje B");
        var instanceId = await Register("tank-01", otherProjectId);
        var before = await ConfigVersion(otherProjectId);

        await Assert.ThrowsAsync<SimulatorInstanceNotFoundException>(
            () => _remove.HandleAsync(new RemoveInstanceCommand(_projectId, instanceId, User)));

        await AssertStillThere(otherProjectId, instanceId, before);
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion(_projectId));
    }

    [Fact]
    public async Task UnknownProject_IsRejected()
    {
        var instanceId = await Register("tank-01");

        await Assert.ThrowsAsync<ProjectNotFoundException>(
            () => _remove.HandleAsync(new RemoveInstanceCommand(Guid.NewGuid(), instanceId, User)));

        Assert.NotNull(await _instances.GetAsync(_projectId, instanceId));
    }

    [Fact]
    public async Task FailureAfterTheWrites_RestoresInstanceTagsAndVersion()
    {
        var instanceId = await Register("tank-01");
        var before = await ConfigVersion(_projectId);
        var failing = new RemoveInstanceHandler(
            new FailsAfterRemoval(_instances),
            _tags,
            new ProjectLookup(_projects),
            _unitOfWork,
            TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => failing.HandleAsync(new RemoveInstanceCommand(_projectId, instanceId, User)));

        await AssertStillThere(_projectId, instanceId, before);
    }
    
    private async Task<Guid> Register(string name, Guid? projectId = null)
    {
        var parameters = new Dictionary<string, double>
        {
            [TankModelFactory.CapacityM3] = 10,
            [TankModelFactory.InitialM3] = 4,
            [TankModelFactory.InflowM3PerS] = 0.1,
            [TankModelFactory.OutflowM3PerS] = 0.05
        };
        var command = new RegisterInstanceCommand(
            projectId ?? _projectId,
            "tank-model",
            name,
            parameters,
            RegisterInstanceHandler.SupportedSchemaVersion,
            User);

        return (await _register.HandleAsync(command)).InstanceId;
    }

    private void AddProject(Guid id, string name)
    {
        var createdAt = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(id, name, "owner-1", "owner-1", createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    private async Task<int> ConfigVersion(Guid projectId) =>
        (await _projects.GetAsync(projectId))!.ConfigVersion;

    private async Task AssertStillThere(Guid projectId, Guid instanceId, int configVersion)
    {
        Assert.NotNull(await _instances.GetAsync(projectId, instanceId));
        Assert.Equal(2, (await _tags.ListAsync(projectId, instanceId)).Count);
        Assert.Equal(configVersion, await ConfigVersion(projectId));
    }

    /// <summary>Removes the instance and then fails, as a later write in the same unit of work would.</summary>
    private sealed class FailsAfterRemoval : ISimulatorInstanceRepository
    {
        private readonly ISimulatorInstanceRepository _inner;

        public FailsAfterRemoval(ISimulatorInstanceRepository inner) => _inner = inner;

        public Task AddAsync(SimulatorInstance instance, CancellationToken cancellationToken = default) =>
            _inner.AddAsync(instance, cancellationToken);

        public Task<SimulatorInstance?> GetAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default) =>
            _inner.GetAsync(projectId, instanceId, cancellationToken);

        public Task<IReadOnlyList<SimulatorInstance>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            _inner.ListAsync(projectId, cancellationToken);

        public Task<bool> ExistsByNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default) =>
            _inner.ExistsByNameAsync(projectId, name, cancellationToken);

        public async Task<bool> RemoveAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default)
        {
            await _inner.RemoveAsync(projectId, instanceId, cancellationToken);
            throw new InvalidOperationException("A later write failed.");
        }
    }
}