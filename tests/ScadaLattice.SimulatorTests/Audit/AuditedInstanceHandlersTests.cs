using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Audit;

/// <summary>
/// The handlers that the API calls: each one checks the caller, runs the use case and sends one audit event
/// to the port for every outcome (SC-09).
/// </summary>
public class AuditedInstanceHandlersTests
{
    private const string Owner = "owner-1";

    private readonly InMemoryProjectRepository _projects;
    private readonly InMemorySimulatorInstanceRepository _instances = new();
    private readonly InMemoryTagRegistry _tags;
    private readonly DevelopmentSimulatorAudit _port = new();
    private readonly CurrentUser _user = new();
    private readonly AuditedRegisterInstanceHandler _register;
    private readonly AuditedRemoveInstanceHandler _remove;
    private readonly Guid _projectId = Guid.NewGuid();

    public AuditedInstanceHandlersTests()
    {
        var store = new InMemoryProjectStore();
        var tagStore = new InMemoryTagStore();
        _projects = new InMemoryProjectRepository(store);
        _tags = new InMemoryTagRegistry(tagStore);
        var unitOfWork = new InMemoryUnitOfWork(store, new IInMemoryTransactionParticipant[] { tagStore, _instances });
        var lookup = new ProjectLookup(_projects);
        var access = new SimulatorAccess(_user, new OwnerOnly());
        var audit = new SimulatorAudit(_port, _user, new FixedCorrelation(), TimeProvider.System);

        _register = new AuditedRegisterInstanceHandler(
            access,
            new RegisterInstanceHandler(
                new SimulatorCatalog(new[] { new TankModelFactory() }),
                _instances,
                lookup,
                unitOfWork,
                TimeProvider.System,
                new SimulatorTagRegistrar(_tags)),
            audit);
        _remove = new AuditedRemoveInstanceHandler(
            access,
            new RemoveInstanceHandler(_instances, _tags, lookup, unitOfWork, TimeProvider.System),
            audit);

        var createdAt = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(_projectId, "Postrojenje A", Owner, Owner, createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Registration_StoresTheInstance_AndSendsOneSucceededEventWithItsId()
    {
        _user.UserId = Owner;

        var result = await Register("tank-01");

        Assert.NotNull(await _instances.GetAsync(_projectId, result.InstanceId));
        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal(SimulatorAuditActions.Register, written.Action);
        Assert.Equal(SimulatorAuditOutcomes.Succeeded, written.Outcome);
        Assert.Null(written.Reason);
        Assert.Equal(Owner, written.ActorId);
        Assert.Equal(_projectId, written.ProjectId);
        Assert.Equal(result.InstanceId, written.InstanceId);
        Assert.Equal(result.InstanceId.ToString("D"), written.ResourceId);
        Assert.Equal("req-1", written.CorrelationId);
        Assert.Equal(TimeSpan.Zero, written.OccurredAt.Offset);
    }

    [Fact]
    public async Task Registration_WithoutIdentity_IsDenied_Audited_AndStoresNothing()
    {
        _user.UserId = null;

        await Assert.ThrowsAsync<UnauthenticatedException>(() => Register("tank-01"));

        Assert.Empty(await _instances.ListAsync(_projectId));
        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal(SimulatorAuditOutcomes.Denied, written.Outcome);
        Assert.Equal("UNAUTHENTICATED", written.Reason);
        Assert.Null(written.ActorId);
        Assert.Null(written.InstanceId);
    }

    [Fact]
    public async Task Registration_InAProjectTheCallerCannotSee_IsRejected_Audited_AndStoresNothing()
    {
        _user.UserId = "stranger";

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => Register("tank-01"));

        Assert.Empty(await _instances.ListAsync(_projectId));
        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal(SimulatorAuditOutcomes.Failed, written.Outcome);
        Assert.Equal(ProjectNotFoundException.ErrorCode, written.Reason);
        Assert.Equal("stranger", written.ActorId);
    }

    [Fact]
    public async Task Registration_RejectedByARule_IsAuditedAsFailed_WithTheRuleCode()
    {
        _user.UserId = Owner;
        await Register("tank-01");

        await Assert.ThrowsAsync<DuplicateInstanceNameException>(() => Register("tank-01"));
        await Assert.ThrowsAsync<UnsupportedSimulatorSchemaVersionException>(() => Register("tank-02", schemaVersion: "9.9"));

        var events = _port.ReadEvents();
        Assert.Equal(3, events.Count);
        Assert.Equal(DuplicateInstanceNameException.ErrorCode, events[1].Reason);
        Assert.Equal(UnsupportedSimulatorSchemaVersionException.ErrorCode, events[2].Reason);
        Assert.All(events.Skip(1), written => Assert.Equal(SimulatorAuditOutcomes.Failed, written.Outcome));
        Assert.Single(await _instances.ListAsync(_projectId));
    }

    [Fact]
    public async Task Removal_RemovesTheInstance_AndSendsOneSucceededEvent()
    {
        _user.UserId = Owner;
        var instanceId = (await Register("tank-01")).InstanceId;

        var result = await _remove.HandleAsync(_projectId, instanceId);

        Assert.Equal(2, result.RemovedTagCount);
        Assert.Null(await _instances.GetAsync(_projectId, instanceId));
        var written = _port.ReadEvents()[1];
        Assert.Equal(SimulatorAuditActions.Remove, written.Action);
        Assert.Equal(SimulatorAuditOutcomes.Succeeded, written.Outcome);
        Assert.Equal(instanceId, written.InstanceId);
        Assert.Equal(Owner, written.ActorId);
    }

    [Fact]
    public async Task Removal_ThatIsDeniedOrRejected_IsAudited_AndLeavesTheInstance()
    {
        _user.UserId = Owner;
        var instanceId = (await Register("tank-01")).InstanceId;
        var missing = Guid.NewGuid();

        await Assert.ThrowsAsync<SimulatorInstanceNotFoundException>(() => _remove.HandleAsync(_projectId, missing));
        _user.UserId = null;
        await Assert.ThrowsAsync<UnauthenticatedException>(() => _remove.HandleAsync(_projectId, instanceId));

        var events = _port.ReadEvents();
        Assert.Equal(3, events.Count);
        Assert.Equal(SimulatorAuditOutcomes.Failed, events[1].Outcome);
        Assert.Equal(SimulatorInstanceNotFoundException.ErrorCode, events[1].Reason);
        Assert.Equal(missing, events[1].InstanceId);
        Assert.Equal(SimulatorAuditOutcomes.Denied, events[2].Outcome);
        Assert.Equal(instanceId, events[2].InstanceId);
        Assert.NotNull(await _instances.GetAsync(_projectId, instanceId));
    }

    private Task<RegisterInstanceResult> Register(
        string name,
        string schemaVersion = RegisterInstanceHandler.SupportedSchemaVersion) =>
        _register.HandleAsync(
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
            schemaVersion);

    private sealed class CurrentUser : ICurrentUser
    {
        public string? UserId { get; set; }
    }

    private sealed class FixedCorrelation : ICorrelationContext
    {
        public string CorrelationId => "req-1";
    }

    /// <summary>Only the owner sees the project, as the development authorization port decides.</summary>
    private sealed class OwnerOnly : IProjectAuthorizationPort
    {
        public Task<bool> IsAllowedAsync(
            string userId,
            ProjectAction action,
            Guid? projectId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(userId == Owner);
    }
}