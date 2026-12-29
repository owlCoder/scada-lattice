using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.SimulationRuntime;
using ScadaLattice.Infrastructure.SimulationTelemetry;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.LifecycleTests.Application;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.LifecycleTests.Composition;

/// <summary>
/// The lifecycle services as the host registers them, resolved from a real service provider over the in-memory
/// instance store, with scope and build validation on.
/// </summary>
public sealed class SimulationLifecycleRegistrationTests
{
    private static readonly Guid ProjectA = Guid.Parse("a0000000-0000-0000-0000-000000000001");

    private static readonly IReadOnlyDictionary<string, double> TankParameters = new Dictionary<string, double>
    {
        ["capacityM3"] = 10,
        ["initialM3"] = 4,
        ["inflowM3PerS"] = 0.1,
        ["outflowM3PerS"] = 0.05
    };

    [Fact]
    public void StateWriter_IsTheRegisteredInstanceStore()
    {
        using var provider = Build();

        var repository = provider.GetRequiredService<ISimulatorInstanceRepository>();

        Assert.Same(repository, provider.GetRequiredService<ISimulatorInstanceStateWriter>());
        Assert.IsType<LifecycleInstanceStore>(provider.GetRequiredService<ILifecycleInstanceStore>());
    }

    [Fact]
    public void StateWriter_FailsClearlyWhenTheStoreCannotUpdateConditionally()
    {
        var services = new ServiceCollection();
        services.AddSingleton(DispatchProxy.Create<ISimulatorInstanceRepository, UnsupportedCallProxy>());
        services.AddSimulationLifecycle();
        using var provider = services.BuildServiceProvider();

        var error = Assert.Throws<InvalidOperationException>(
            () => provider.GetRequiredService<ISimulatorInstanceStateWriter>());

        Assert.Contains("conditional state updates", error.Message);
    }

    [Fact]
    public void Runtime_IsOneObjectBehindBothNames()
    {
        using var provider = Build();

        Assert.Same(
            provider.GetRequiredService<SimulationRuntime>(),
            provider.GetRequiredService<ISimulationRuntime>());
        Assert.Same(
            provider.GetRequiredService<SimulationWorker>(),
            provider.GetRequiredService<SimulationWorker>());
    }

    [Fact]
    public void Handler_IsResolvedOncePerScope()
    {
        using var provider = Build();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var handler = first.ServiceProvider.GetRequiredService<ILifecycleHandler>();

        Assert.IsType<LifecycleHandler>(handler);
        Assert.Same(handler, first.ServiceProvider.GetRequiredService<ILifecycleHandler>());
        Assert.NotSame(handler, second.ServiceProvider.GetRequiredService<ILifecycleHandler>());
    }

    [Fact]
    public void Handler_IsNotResolvedOutsideAScope()
    {
        using var provider = Build();

        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<ILifecycleHandler>());
    }

    [Fact]
    public async Task RegisteredInstance_StartsAndStepsThroughTheContainer()
    {
        using var provider = Build();
        var instance = await RegisterAndStartAsync(provider);

        var output = await provider.GetRequiredService<SimulationRuntime>()
            .ExecuteTickAsync(ProjectA, instance.Id, 1.0);

        Assert.NotNull(output);
        Assert.Equal(1, output.Sequence);
        Assert.Equal(TimeSpan.FromSeconds(1), output.SimulatedAt);
        Assert.NotEmpty(output.Samples);

        var stored = await provider.GetRequiredService<ISimulatorInstanceRepository>().GetAsync(ProjectA, instance.Id);
        Assert.NotNull(stored);
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
        Assert.Equal(TimeSpan.FromSeconds(1), stored.SimulatedAt);

        var audit = Assert.IsType<DevelopmentLifecycleAuditPort>(provider.GetRequiredService<ILifecycleAuditPort>());
        Assert.Contains(audit.Events, auditEvent =>
            auditEvent.Action == LifecycleAuditActions.Start && auditEvent.InstanceId == instance.Id);
    }

    [Fact]
    public async Task Worker_StepsARunningInstanceWithTheConfiguredStep()
    {
        using var provider = Build(stepSeconds: 0.5, tickInterval: TimeSpan.FromMilliseconds(20));
        var instance = await RegisterAndStartAsync(provider);
        var publisher = Assert.IsType<InMemoryTelemetryPublisher>(provider.GetRequiredService<ITelemetryPublisher>());
        var worker = provider.GetRequiredService<SimulationWorker>();

        await worker.StartAsync();
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (publisher.GetLatest(ProjectA, instance.Id) is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }
        }
        finally
        {
            await worker.StopAsync();
        }

        var latest = publisher.GetLatest(ProjectA, instance.Id);
        Assert.NotNull(latest);
        Assert.Equal(TimeSpan.FromSeconds(0.5 * latest.Sequence), latest.SimulatedAt);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void Worker_RejectsAStepThatIsNotPositive(double stepSeconds)
    {
        using var provider = Build(stepSeconds: stepSeconds);

        Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetRequiredService<SimulationWorker>());
    }

    [Fact]
    public void TelemetryPublisher_DefaultsToTheInMemoryPublisher()
    {
        using var provider = Build();

        Assert.IsType<InMemoryTelemetryPublisher>(provider.GetRequiredService<ITelemetryPublisher>());
    }

    [Fact]
    public void TelemetryPublisher_RegisteredEarlierIsKept()
    {
        var publisher = new RecordingPublisher();
        using var provider = Build(before: services => services.AddSingleton<ITelemetryPublisher>(publisher));

        Assert.Same(publisher, provider.GetRequiredService<ITelemetryPublisher>());
    }

    [Fact]
    public void DevelopmentPorts_AreUsedWhenNoAdapterIsRegistered()
    {
        using var provider = Build();

        Assert.IsType<DevelopmentLifecycleAuthorizationPort>(provider.GetRequiredService<ILifecycleAuthorizationPort>());
        Assert.IsType<DevelopmentLifecycleAuditPort>(provider.GetRequiredService<ILifecycleAuditPort>());
    }

    [Fact]
    public void DevelopmentPorts_KeepAnAdapterRegisteredEarlier()
    {
        var authorization = new AuthorizationStub();
        var audit = new AuditStub();
        using var provider = Build(before: services =>
        {
            services.AddSingleton<ILifecycleAuthorizationPort>(authorization);
            services.AddSingleton<ILifecycleAuditPort>(audit);
        });

        Assert.Same(authorization, provider.GetRequiredService<ILifecycleAuthorizationPort>());
        Assert.Same(audit, provider.GetRequiredService<ILifecycleAuditPort>());
    }

    [Fact]
    public void DevelopmentPorts_GiveWayToAnAdapterRegisteredLater()
    {
        var audit = new AuditStub();
        using var provider = Build(after: services => services.AddSingleton<ILifecycleAuditPort>(audit));

        Assert.Same(audit, provider.GetRequiredService<ILifecycleAuditPort>());
    }

    [Fact]
    public void Registration_TwiceAddsEachServiceOnce()
    {
        var services = Services();

        services.AddSimulationLifecycle().AddSimulationLifecycle();
        services.AddDevelopmentLifecyclePorts().AddDevelopmentLifecyclePorts();

        var types = new[]
        {
            typeof(ISimulatorInstanceStateWriter), typeof(ILifecycleInstanceStore), typeof(SimulationRuntime),
            typeof(ISimulationRuntime), typeof(ILifecycleHandler), typeof(ITelemetryPublisher),
            typeof(SimulationWorker), typeof(ILifecycleAuthorizationPort), typeof(ILifecycleAuditPort)
        };
        foreach (var type in types)
        {
            Assert.Single(services, descriptor => descriptor.ServiceType == type);
        }
    }

    private static async Task<SimulatorInstance> RegisterAndStartAsync(IServiceProvider provider)
    {
        var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), ProjectA, "tank-model", "tank-01", TankParameters);
        await provider.GetRequiredService<ISimulatorInstanceRepository>().AddAsync(instance);

        using var scope = provider.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ILifecycleHandler>()
            .HandleAsync(new LifecycleCommand(ProjectA, instance.Id, 1), LifecycleOperation.Start);

        Assert.Equal(InstanceState.Running, result.State);
        Assert.Equal(2, result.StateVersion);
        return instance;
    }

    private static ServiceProvider Build(
        Action<IServiceCollection>? before = null,
        Action<IServiceCollection>? after = null,
        double stepSeconds = 1.0,
        TimeSpan? tickInterval = null)
    {
        var services = Services();
        before?.Invoke(services);
        services.AddSimulationLifecycle(stepSeconds, tickInterval);
        services.AddDevelopmentLifecyclePorts();
        after?.Invoke(services);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    // What the host provides before the lifecycle registration: logging, the instance store,
    // a simulator and the caller's identity per request.
    private static ServiceCollection Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInMemorySimulatorRegistry();
        services.AddSingleton<ISimulatorModelFactory, TankModelFactory>();
        services.AddScoped<ICurrentUser>(_ => new CurrentUserStub("operator-1"));
        services.AddScoped<ICorrelationContext, CorrelationStub>();
        return services;
    }

    /// <summary>An instance store without conditional state updates; built at run time, so it fits any version of the port.</summary>
    public class UnsupportedCallProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingPublisher : ITelemetryPublisher
    {
        public Task PublishAsync(SimulationStepOutput output, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}