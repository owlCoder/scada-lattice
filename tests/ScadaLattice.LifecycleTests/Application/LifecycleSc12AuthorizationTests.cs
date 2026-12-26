using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.SimulationRuntime;

namespace ScadaLattice.LifecycleTests.Application;

/// <summary>
/// The SC-12 lifecycle authorization adapter over the SC-12 demo memberships: in project A every demo user has
/// the role of the same name, in project B the operator is only a viewer and the viewer is not a member.
/// </summary>
public sealed class LifecycleSc12AuthorizationTests : IAsyncLifetime
{
    private static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    private static readonly Guid B = ProjectAccessDemoSeed.ProjectB;

    private ServiceProvider _provider = null!;
    private LifecycleAuthorizationPort _port = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        _provider = services.BuildServiceProvider(validateScopes: true);
        await ProjectAccessDemoSeed.SeedAsync(_provider);

        _port = new LifecycleAuthorizationPort(
            new ProjectAuthorizer(_provider.GetRequiredService<IProjectMembershipRepository>()));
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    public static TheoryData<string, string, LifecycleAccess> Callers() => new()
    {
        { "sc12-operator", "A", LifecycleAccess.Allowed },
        { "sc12-viewer", "A", LifecycleAccess.Forbidden },
        { "sc12-engineer", "A", LifecycleAccess.Forbidden },
        { "sc12-admin", "A", LifecycleAccess.Forbidden },
        { "sc12-operator", "B", LifecycleAccess.Forbidden },
        { "sc12-viewer", "B", LifecycleAccess.NotMember },
        { "outsider", "A", LifecycleAccess.NotMember }
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task OnlyAnOperatorOfTheProject_MayRunLifecycleOperations(
        string userId,
        string project,
        LifecycleAccess expected)
    {
        var access = await _port.CheckAsync(userId, project == "A" ? A : B);

        Assert.Equal(expected, access);
    }

    [Fact]
    public void LifecycleOperations_RequireCommandExecute()
    {
        Assert.Equal(Permission.CommandExecute, LifecycleAuthorizationPort.RequiredPermission);
    }

    [Fact]
    public async Task UnknownProject_IsNotMember()
    {
        Assert.Equal(LifecycleAccess.NotMember, await _port.CheckAsync("sc12-operator", Guid.NewGuid()));
        Assert.Equal(LifecycleAccess.NotMember, await _port.CheckAsync("sc12-operator", Guid.Empty));
    }

    [Fact]
    public async Task MembershipStoreFailure_IsThrown_NotReportedAsADenial()
    {
        var port = new LifecycleAuthorizationPort(new ProjectAuthorizer(new FailingMemberships()));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => port.CheckAsync("sc12-operator", A));
    }

    [Fact]
    public async Task Viewer_GetsForbidden_AndStateAndVersionDoNotChange()
    {
        var store = new InstanceStoreFake();
        var runtime = new RuntimeFake();
        var audit = new AuditStub();
        var running = SeedRunning(store);

        var handler = Handler("sc12-viewer", store, runtime, audit);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => handler.HandleAsync(new LifecycleCommand(A, running.Id, running.StateVersion), LifecycleOperation.Pause));

        var stored = store.Stored(running.Id)!;
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(running.StateVersion, stored.StateVersion);
        Assert.Equal(0, store.UpdateCalls);
        Assert.Empty(runtime.Applied);

        var denied = Assert.Single(audit.Events);
        Assert.Equal(LifecycleAuditActions.Pause, denied.Action);
        Assert.Equal(LifecycleAuditOutcomes.Denied, denied.Outcome);
        Assert.Equal(ForbiddenException.ErrorCode, denied.Reason);
        Assert.Equal("sc12-viewer", denied.ActorId);
    }

    [Fact]
    public async Task Operator_MayPauseTheSameInstance()
    {
        var store = new InstanceStoreFake();
        var running = SeedRunning(store);

        var result = await Handler("sc12-operator", store, new RuntimeFake(), new AuditStub())
            .HandleAsync(new LifecycleCommand(A, running.Id, running.StateVersion), LifecycleOperation.Pause);

        Assert.Equal(InstanceState.Paused, result.State);
        Assert.Equal(running.StateVersion + 1, result.StateVersion);
    }

    [Fact]
    public async Task ScadaAuthorization_ReplacesTheAllowAllDevelopmentPort()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        services.AddDevelopmentLifecyclePorts();
        services.AddScadaAuthorization();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<LifecycleAuthorizationPort>(
            scope.ServiceProvider.GetRequiredService<ILifecycleAuthorizationPort>());
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ILifecycleAuthorizationPort));
    }

    private LifecycleHandler Handler(string userId, InstanceStoreFake store, RuntimeFake runtime, AuditStub audit) =>
        new(new CurrentUserStub(userId), new CorrelationStub(), _port, audit, store, runtime, new FixedTimeProvider());

    private static SimulatorInstance SeedRunning(InstanceStoreFake store)
    {
        var running = SimulatorInstance
            .CreateReady(Guid.NewGuid(), A, "tank-model", "tank-01", new Dictionary<string, double>())
            .Start(1);
        store.Seed(running);
        return running;
    }

    private sealed class FailingMemberships : IProjectMembershipRepository
    {
        public Task<RoleType?> GetRoleAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromException<RoleType?>(new DependencyUnavailableException());

        public Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> AssignRoleAsync(ProjectMembership membership, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ProjectMembership>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task RemoveAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
