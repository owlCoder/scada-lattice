using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Registration;

public class RegisterInstanceHandlerTests
{
    private const string User = "engineer-1";

    private readonly InMemoryProjectRepository _projects;
    private readonly InMemorySimulatorInstanceRepository _instances = new();
    private readonly RegisterInstanceHandler _handler;
    private readonly Guid _projectId = Guid.NewGuid();

    public RegisterInstanceHandlerTests()
    {
        var store = new InMemoryProjectStore();
        _projects = new InMemoryProjectRepository(store);
        _handler = new RegisterInstanceHandler(
            new SimulatorCatalog(new[] { new TankModelFactory() }),
            _instances,
            new ProjectLookup(_projects),
            new InMemoryUnitOfWork(store),
            TimeProvider.System,
            new SimulatorTagRegistrar(new InMemoryTagRegistry(new InMemoryTagStore())));

        AddProject(_projectId, "Postrojenje A");
    }

    [Fact]
    public async Task ValidRequest_CreatesReadyInstanceWithNewId()
    {
        var result = await _handler.HandleAsync(Command("tank-01"));

        Assert.NotEqual(Guid.Empty, result.InstanceId);
        Assert.Equal(InstanceState.Ready, result.State);
        Assert.Equal(SimulatorInstance.InitialStateVersion, result.StateVersion);
        Assert.Equal(new[] { "level", "pump_enabled" }, result.Tags.Select(tag => tag.Id));

        var stored = await _instances.GetAsync(_projectId, result.InstanceId);
        Assert.NotNull(stored);
        Assert.Equal("tank-01", stored.Name);
        Assert.Equal("tank-model", stored.DefinitionId);
        Assert.Equal(TimeSpan.Zero, stored.SimulatedAt);
    }

    [Fact]
    public async Task SameModelTwice_GivesTwoInstancesWithOwnIdsAndParameters()
    {
        var first = await _handler.HandleAsync(Command("tank-01", capacityM3: 10, initialM3: 4));
        var second = await _handler.HandleAsync(Command("tank-02", capacityM3: 20, initialM3: 5));

        Assert.NotEqual(first.InstanceId, second.InstanceId);

        var stored = await _instances.ListAsync(_projectId);
        Assert.Equal(new[] { "tank-01", "tank-02" }, stored.Select(instance => instance.Name));
        Assert.Equal(10, stored[0].Parameters[TankModelFactory.CapacityM3]);
        Assert.Equal(20, stored[1].Parameters[TankModelFactory.CapacityM3]);
    }

    [Fact]
    public async Task Registration_RaisesProjectConfigVersionByOne()
    {
        var result = await _handler.HandleAsync(Command("tank-01"));

        Assert.Equal(ProjectConfigVersions.Initial + 1, result.ProjectConfigVersion);
        Assert.Equal(ProjectConfigVersions.Initial + 1, await ConfigVersion());
    }

    [Fact]
    public async Task UnknownDefinition_IsRejected_AndStoresNothing()
    {
        var command = Command("belt-01") with { DefinitionId = "conveyor-model" };

        await Assert.ThrowsAsync<UnknownSimulatorDefinitionException>(() => _handler.HandleAsync(command));

        await AssertNothingStored();
    }

    [Fact]
    public async Task MissingParameter_IsRejectedWithFieldName_AndStoresNothing()
    {
        var parameters = Parameters(10, 4);
        parameters.Remove(TankModelFactory.CapacityM3);
        var command = Command("tank-01") with { Parameters = parameters };

        var exception = await Assert.ThrowsAsync<InvalidInstanceException>(() => _handler.HandleAsync(command));

        Assert.Equal("parameters.capacityM3", exception.Field);
        await AssertNothingStored();
    }

    [Fact]
    public async Task UndeclaredParameter_IsRejected_AndStoresNothing()
    {
        var parameters = Parameters(10, 4);
        parameters["colour"] = 3;
        var command = Command("tank-01") with { Parameters = parameters };

        await Assert.ThrowsAsync<InvalidInstanceException>(() => _handler.HandleAsync(command));

        await AssertNothingStored();
    }

    [Fact]
    public async Task ParameterRejectedByTheModel_IsRejectedWithFieldName_AndStoresNothing()
    {
        var command = Command("tank-01", capacityM3: 10, initialM3: 25);

        var exception = await Assert.ThrowsAsync<InvalidInstanceException>(() => _handler.HandleAsync(command));

        Assert.Equal("parameters.initialM3", exception.Field);
        await AssertNothingStored();
    }

    [Fact]
    public async Task MissingName_IsRejected_AndStoresNothing()
    {
        var command = Command("   ");

        var exception = await Assert.ThrowsAsync<InvalidInstanceException>(() => _handler.HandleAsync(command));

        Assert.Equal("name", exception.Field);
        await AssertNothingStored();
    }

    [Fact]
    public async Task DuplicateName_IsRejected_AndKeepsTheFirstInstanceOnly()
    {
        var first = await _handler.HandleAsync(Command("tank-01"));

        await Assert.ThrowsAsync<DuplicateInstanceNameException>(() => _handler.HandleAsync(Command("tank-01")));

        var stored = await _instances.ListAsync(_projectId);
        Assert.Equal(first.InstanceId, Assert.Single(stored).Id);
        Assert.Equal(first.ProjectConfigVersion, await ConfigVersion());
    }

    [Fact]
    public async Task UnknownProject_IsRejected_AndStoresNothing()
    {
        var command = Command("tank-01") with { ProjectId = Guid.NewGuid() };

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => _handler.HandleAsync(command));

        await AssertNothingStored();
    }

    [Fact]
    public async Task UnsupportedSchemaVersion_IsRejected_AndStoresNothing()
    {
        var command = Command("tank-01") with { SchemaVersion = "2.0" };

        await Assert.ThrowsAsync<UnsupportedSimulatorSchemaVersionException>(() => _handler.HandleAsync(command));

        await AssertNothingStored();
    }

    [Fact]
    public async Task SameNameInAnotherProject_IsAllowed_AndProjectsStaySeparate()
    {
        var otherProjectId = Guid.NewGuid();
        AddProject(otherProjectId, "Postrojenje B");

        var first = await _handler.HandleAsync(Command("tank-01"));
        var second = await _handler.HandleAsync(Command("tank-01") with { ProjectId = otherProjectId });

        Assert.Single(await _instances.ListAsync(_projectId));
        Assert.Single(await _instances.ListAsync(otherProjectId));
        Assert.Null(await _instances.GetAsync(_projectId, second.InstanceId));
        Assert.NotNull(await _instances.GetAsync(_projectId, first.InstanceId));
    }

    private RegisterInstanceCommand Command(string name, double capacityM3 = 10, double initialM3 = 4) =>
        new(
            _projectId,
            "tank-model",
            name,
            Parameters(capacityM3, initialM3),
            RegisterInstanceHandler.SupportedSchemaVersion,
            User);

    private static Dictionary<string, double> Parameters(double capacityM3, double initialM3) => new()
    {
        [TankModelFactory.CapacityM3] = capacityM3,
        [TankModelFactory.InitialM3] = initialM3,
        [TankModelFactory.InflowM3PerS] = 0.1,
        [TankModelFactory.OutflowM3PerS] = 0.05
    };

    private void AddProject(Guid id, string name)
    {
        var createdAt = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(id, name, "owner-1", "owner-1", createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    private async Task<int> ConfigVersion() =>
        (await _projects.GetAsync(_projectId))!.ConfigVersion;

    private async Task AssertNothingStored()
    {
        Assert.Empty(await _instances.ListAsync(_projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion());
    }
}
