using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.Simulators.Conveyor;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Registration;

/// <summary>
/// AT-SC-08: the conveyor is added only through the SDK and its manifest. The catalog, the registration use
/// case and the tag registry used here are the ones the tank uses, without any change.
/// </summary>
public class NewSimulatorRegistrationTests
{
    private const string User = "engineer-1";

    private readonly InMemoryProjectRepository _projects;
    private readonly InMemorySimulatorInstanceRepository _instances = new();
    private readonly InMemoryTagRegistry _tags;
    private readonly SimulatorCatalog _catalog;
    private readonly RegisterInstanceHandler _handler;
    private readonly Guid _projectId = Guid.NewGuid();

    public NewSimulatorRegistrationTests()
    {
        var store = new InMemoryProjectStore();
        var tagStore = new InMemoryTagStore();
        _projects = new InMemoryProjectRepository(store);
        _tags = new InMemoryTagRegistry(tagStore);
        _catalog = new SimulatorCatalog(new ISimulatorModelFactory[] { new TankModelFactory(), new ConveyorModelFactory() });
        _handler = new RegisterInstanceHandler(
            _catalog,
            _instances,
            new ProjectLookup(_projects),
            new InMemoryUnitOfWork(store, new IInMemoryTransactionParticipant[] { tagStore, _instances }),
            TimeProvider.System,
            new SimulatorTagRegistrar(_tags));

        var createdAt = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(_projectId, "Postrojenje A", "owner-1", "owner-1", createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    [Fact]
    public void Catalog_OffersBothSimulators()
    {
        Assert.Equal(new[] { "conveyor-model", "tank-model" }, _catalog.List().Select(manifest => manifest.DefinitionId));
        Assert.NotNull(_catalog.Find("conveyor-model"));
    }

    [Fact]
    public async Task Conveyor_IsRegisteredReady_AndItsTagsReachTheTagRegistry()
    {
        var result = await _handler.HandleAsync(Conveyor("belt-01"));

        Assert.Equal(InstanceState.Ready, result.State);
        var stored = await _instances.GetAsync(_projectId, result.InstanceId);
        Assert.NotNull(stored);
        Assert.Equal("conveyor-model", stored.DefinitionId);
        Assert.Equal(10, stored.Parameters[ConveyorModelFactory.LengthM]);

        var tags = await _tags.ListAsync(_projectId, result.InstanceId);
        Assert.Equal(
            new[]
            {
                (ConveyorModelFactory.ItemsDeliveredTag, TagDataType.Integer, TagAccess.Read),
                (ConveyorModelFactory.RunningTag, TagDataType.Boolean, TagAccess.ReadWrite),
                (ConveyorModelFactory.SpeedTag, TagDataType.Float, TagAccess.ReadWrite)
            },
            tags.OrderBy(tag => tag.Key, StringComparer.Ordinal).Select(tag => (tag.Key, tag.DataType, tag.Access)));
        Assert.All(tags, tag => Assert.Equal(TagSourceKind.Simulator, tag.SourceKind));
    }

    [Fact]
    public async Task TankAndConveyor_InOneProject_KeepTheirOwnTags()
    {
        var tank = await _handler.HandleAsync(Tank("tank-01"));
        var belt = await _handler.HandleAsync(Conveyor("belt-01"));

        Assert.Equal(2, (await _instances.ListAsync(_projectId)).Count);
        Assert.Equal(
            new[] { TankModelFactory.LevelTag, TankModelFactory.PumpEnabledTag },
            (await _tags.ListAsync(_projectId, tank.InstanceId)).Select(tag => tag.Key).Order(StringComparer.Ordinal));
        Assert.Equal(3, (await _tags.ListAsync(_projectId, belt.InstanceId)).Count);
        Assert.Equal(5, (await _tags.ListAsync(_projectId)).Count);
    }

    [Fact]
    public async Task ConveyorParameterRejectedByTheModel_NamesTheField_AndStoresNothing()
    {
        var command = Conveyor("belt-01", speedMPerS: ConveyorModelFactory.MaxSpeedMPerS + 1);

        var exception = await Assert.ThrowsAsync<InvalidInstanceException>(() => _handler.HandleAsync(command));

        Assert.Equal("parameters.speedMPerS", exception.Field);
        Assert.Empty(await _instances.ListAsync(_projectId));
        Assert.Empty(await _tags.ListAsync(_projectId));
    }

    [Fact]
    public async Task TankParameters_AreNotAcceptedForTheConveyor()
    {
        var command = Tank("belt-01") with { DefinitionId = "conveyor-model" };

        var exception = await Assert.ThrowsAsync<InvalidInstanceException>(() => _handler.HandleAsync(command));

        Assert.StartsWith("parameters", exception.Field);
        Assert.Empty(await _instances.ListAsync(_projectId));
    }

    private RegisterInstanceCommand Conveyor(string name, double speedMPerS = 0.5) => new(
        _projectId,
        "conveyor-model",
        name,
        new Dictionary<string, double>
        {
            [ConveyorModelFactory.LengthM] = 10,
            [ConveyorModelFactory.SpeedMPerS] = speedMPerS,
            [ConveyorModelFactory.ItemSpacingM] = 2
        },
        RegisterInstanceHandler.SupportedSchemaVersion,
        User);

    private RegisterInstanceCommand Tank(string name) => new(
        _projectId,
        "tank-model",
        name,
        new Dictionary<string, double>
        {
            [TankModelFactory.CapacityM3] = 10,
            [TankModelFactory.InitialM3] = 4,
            [TankModelFactory.InflowM3PerS] = 0.1,
            [TankModelFactory.OutflowM3PerS] = 0.05
        },
        RegisterInstanceHandler.SupportedSchemaVersion,
        User);
}
