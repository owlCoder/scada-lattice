using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Simulators;

/// <summary>
/// The SC-02 registration use case stores the manifest tags of a new instance in the same unit of work.
/// </summary>
public class InstanceRegistrationTagsTests
{
    private const string User = "engineer-1";

    private readonly Guid _projectId = TagExamples.ProjectId;
    private readonly InMemoryProjectStore _projectStore = new();
    private readonly InMemoryProjectRepository _projects;
    private readonly InMemoryTagStore _tagStore = new();
    private readonly InMemoryTagRegistry _tags;
    private readonly InMemorySimulatorInstanceRepository _instances = new();

    public InstanceRegistrationTagsTests()
    {
        _projects = new InMemoryProjectRepository(_projectStore);
        _tags = new InMemoryTagRegistry(_tagStore);
        var project = ScadaProject.Create(
            _projectId, "Postrojenje A", "owner-1", "owner-1", TagExamples.ReceivedAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Registering_an_instance_stores_the_tags_of_its_manifest()
    {
        var result = await Handler().HandleAsync(Command("tank-01"));

        var level = await _tags.FindAsync(_projectId, result.InstanceId, TagExamples.LevelKey);
        var pump = await _tags.FindAsync(_projectId, result.InstanceId, TagExamples.PumpEnabledManifestKey);
        Assert.NotNull(level);
        Assert.NotNull(pump);
        Assert.Equal(TagSourceKind.Simulator, level.SourceKind);
        Assert.Equal(result.InstanceId, level.SourceId);
        Assert.Equal(TagDataType.Float, level.DataType);
        Assert.Equal(TagDataType.Boolean, pump.DataType);
        Assert.Equal(TagAccess.ReadWrite, pump.Access);
        Assert.Equal(2, (await _tags.ListAsync(_projectId, result.InstanceId)).Count);
        Assert.Equal(ProjectConfigVersions.Initial + 1, await ConfigVersion());
        Assert.Equal(ProjectConfigVersions.Initial + 1, result.ProjectConfigVersion);
    }

    [Fact]
    public async Task Two_instances_of_the_tank_get_separate_tags_with_the_same_keys()
    {
        var handler = Handler();

        var first = await handler.HandleAsync(Command("tank-01"));
        var second = await handler.HandleAsync(Command("tank-02"));

        var firstLevel = await _tags.FindAsync(_projectId, first.InstanceId, TagExamples.LevelKey);
        var secondLevel = await _tags.FindAsync(_projectId, second.InstanceId, TagExamples.LevelKey);
        Assert.NotNull(firstLevel);
        Assert.NotNull(secondLevel);
        Assert.NotEqual(firstLevel.Id, secondLevel.Id);
        Assert.Equal(4, (await _tags.ListAsync(_projectId)).Count);
    }

    [Fact]
    public async Task When_storing_the_tags_fails_neither_the_instance_nor_the_version_change_remains()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(tags: new ThrowingTagRegistry()).HandleAsync(Command("tank-01")));

        Assert.Empty(await _instances.ListAsync(_projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion());
    }

    [Fact]
    public async Task A_manifest_that_breaks_a_tag_rule_is_rejected_and_leaves_nothing()
    {
        var handler = Handler(factory: new BrokenManifestFactory());

        var exception = await Assert.ThrowsAsync<InvalidTagDefinitionException>(() =>
            handler.HandleAsync(Command("broken-01", BrokenManifestFactory.DefinitionId, new Dictionary<string, double>())));

        Assert.Equal("tags[1].unit", exception.Field);
        Assert.Empty(await _instances.ListAsync(_projectId));
        Assert.Empty(await _tags.ListAsync(_projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion());
    }

    [Fact]
    public async Task A_bad_manifest_fails_before_the_unit_of_work_starts()
    {
        var unitOfWork = new CountingUnitOfWork(
            new InMemoryUnitOfWork(_projectStore, new IInMemoryTransactionParticipant[] { _tagStore }));
        var handler = Handler(factory: new BrokenManifestFactory(), unitOfWork: unitOfWork);

        await Assert.ThrowsAsync<InvalidTagDefinitionException>(() =>
            handler.HandleAsync(Command("broken-01", BrokenManifestFactory.DefinitionId, new Dictionary<string, double>())));

        Assert.Equal(0, unitOfWork.Executions);
        Assert.Empty(await _instances.ListAsync(_projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion());
    }

    [Fact]
    public async Task When_storing_the_instance_fails_after_the_tags_the_tags_are_rolled_back()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(instances: new FailingInstanceRepository()).HandleAsync(Command("tank-01")));

        Assert.Empty(await _tags.ListAsync(_projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion());
    }

    private RegisterInstanceHandler Handler(
        ITagRegistry? tags = null,
        ISimulatorInstanceRepository? instances = null,
        ISimulatorModelFactory? factory = null,
        IUnitOfWork? unitOfWork = null) =>
        new(
            new SimulatorCatalog(new[] { factory ?? new TankModelFactory() }),
            instances ?? _instances,
            new ProjectLookup(_projects),
            unitOfWork ?? new InMemoryUnitOfWork(_projectStore, new IInMemoryTransactionParticipant[] { _tagStore }),
            TimeProvider.System,
            new SimulatorTagRegistrar(tags ?? _tags));

    private RegisterInstanceCommand Command(
        string name,
        string definitionId = "tank-model",
        IReadOnlyDictionary<string, double>? parameters = null) =>
        new(
            _projectId,
            definitionId,
            name,
            parameters ?? new TankModelFactory().Manifest.Parameters,
            RegisterInstanceHandler.SupportedSchemaVersion,
            User);

    private async Task<int> ConfigVersion() => (await _projects.GetAsync(_projectId))!.ConfigVersion;

    /// <summary>A simulator whose manifest declares a unit on a boolean tag, at index 1.</summary>
    private sealed class BrokenManifestFactory : ISimulatorModelFactory
    {
        public const string DefinitionId = "broken-model";

        public SimulatorManifest Manifest { get; } = new(
            "1.0",
            DefinitionId,
            "Broken model",
            new Dictionary<string, double>(),
            new[]
            {
                new TagDescriptor("level", SimulatorValueType.Float, SimulatorTagAccess.Read, "%", 0, 100),
                new TagDescriptor("pump_enabled", SimulatorValueType.Boolean, SimulatorTagAccess.ReadWrite, Unit: "on")
            },
            Array.Empty<CommandDescriptor>());

        public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters) => new IdleModel();

        private sealed class IdleModel : ISimulatorModel
        {
            public IReadOnlyList<TagSample> Step(double dtSeconds) => Array.Empty<TagSample>();

            public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args) =>
                CommandResult.Rejected("No commands.");
        }
    }

    /// <summary>Counts how often the use case opens its unit of work.</summary>
    private sealed class CountingUnitOfWork(IUnitOfWork inner) : IUnitOfWork
    {
        public int Executions { get; private set; }

        public Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
        {
            Executions++;
            return inner.ExecuteAsync(work, cancellationToken);
        }
    }

    /// <summary>An instance store that fails when the instance is written, after the tags were stored.</summary>
    private sealed class FailingInstanceRepository : ISimulatorInstanceRepository
    {
        public Task AddAsync(SimulatorInstance instance, CancellationToken cancellationToken = default) =>
            Task.FromException(new InvalidOperationException("Storing the instance failed."));

        public Task<SimulatorInstance?> GetAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default) =>
            Task.FromResult<SimulatorInstance?>(null);

        public Task<IReadOnlyList<SimulatorInstance>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SimulatorInstance>>(Array.Empty<SimulatorInstance>());

        public Task<bool> ExistsByNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
        
        public Task<bool> RemoveAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
