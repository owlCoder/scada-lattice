using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ScadaLattice.Adapters.Simulation;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.SimulationTelemetry;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.LifecycleTests.Application;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.LifecycleTests.Composition;

/// <summary>
/// The lifecycle registration the application calls at startup: settings, environment rules and the worker
/// running as a hosted service.
/// </summary>
public sealed class SimulatorLifecycleHostingTests
{
    private static readonly Guid ProjectA = Guid.Parse("a0000000-0000-0000-0000-000000000001");

    private static readonly IReadOnlyDictionary<string, double> TankParameters = new Dictionary<string, double>
    {
        ["capacityM3"] = 10,
        ["initialM3"] = 4,
        ["inflowM3PerS"] = 0.1,
        ["outflowM3PerS"] = 0.05
    };

    private static readonly ServiceProviderOptions Validation = new()
    {
        ValidateScopes = true,
        ValidateOnBuild = true
    };

    [Fact]
    public void Development_UsesTheStandInPorts()
    {
        using var provider = Build(Environments.Development);

        Assert.IsType<DevelopmentLifecycleAuthorizationPort>(provider.GetRequiredService<ILifecycleAuthorizationPort>());
        Assert.IsType<DevelopmentLifecycleAuditPort>(provider.GetRequiredService<ILifecycleAuditPort>());
    }

    [Fact]
    public void OutsideDevelopment_TheStandInPortsAreNotRegistered()
    {
        var services = Services();

        services.AddSimulatorLifecycle(Configuration(), new TestEnvironment(Environments.Production));

        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(ILifecycleAuthorizationPort));
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(ILifecycleAuditPort));
    }

    [Fact]
    public void OutsideDevelopment_TheRegisteredAdaptersAreUsed()
    {
        var authorization = new AuthorizationStub();
        var audit = new AuditStub();
        var services = Services();
        services.AddSingleton<ILifecycleAuthorizationPort>(authorization);
        services.AddSingleton<ILifecycleAuditPort>(audit);

        services.AddSimulatorLifecycle(Configuration(), new TestEnvironment(Environments.Production));
        using var provider = services.BuildServiceProvider(Validation);

        Assert.Same(authorization, provider.GetRequiredService<ILifecycleAuthorizationPort>());
        Assert.Same(audit, provider.GetRequiredService<ILifecycleAuditPort>());
    }

    [Fact]
    public void Worker_IsRegisteredOnceAsAHostedService()
    {
        var services = Services();
        var environment = new TestEnvironment(Environments.Development);

        services.AddSimulatorLifecycle(Configuration(), environment);
        services.AddSimulatorLifecycle(Configuration(), environment);

        Assert.Single(services, descriptor =>
            descriptor.ServiceType == typeof(IHostedService)
            && descriptor.ImplementationType == typeof(SimulationWorkerHostedService));
    }

    [Fact]
    public void WithoutSettings_TheHostedWorkerIsCreated()
    {
        using var provider = Build(Environments.Development);

        Assert.IsType<SimulationWorkerHostedService>(Assert.Single(provider.GetServices<IHostedService>()));
    }

    [Fact]
    public async Task HostedWorker_StepsARunningInstanceWithTheConfiguredSettings()
    {
        using var provider = Build(
            Environments.Development,
            (SimulatorLifecycleServiceCollectionExtensions.StepSecondsKey, "0.5"),
            (SimulatorLifecycleServiceCollectionExtensions.TickIntervalKey, "20"));
        var instance = await RegisterAndStartAsync(provider);
        var publisher = Assert.IsType<InMemoryTelemetryPublisher>(provider.GetRequiredService<ITelemetryPublisher>());
        var hosted = Assert.Single(provider.GetServices<IHostedService>());

        await hosted.StartAsync(CancellationToken.None);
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
            await hosted.StopAsync(CancellationToken.None);
        }

        var latest = publisher.GetLatest(ProjectA, instance.Id);
        Assert.NotNull(latest);
        Assert.Equal(TimeSpan.FromSeconds(0.5 * latest.Sequence), latest.SimulatedAt);
    }

    [Theory]
    [InlineData(SimulatorLifecycleServiceCollectionExtensions.StepSecondsKey, "0")]
    [InlineData(SimulatorLifecycleServiceCollectionExtensions.StepSecondsKey, "-1")]
    [InlineData(SimulatorLifecycleServiceCollectionExtensions.StepSecondsKey, "NaN")]
    [InlineData(SimulatorLifecycleServiceCollectionExtensions.StepSecondsKey, "fast")]
    [InlineData(SimulatorLifecycleServiceCollectionExtensions.TickIntervalKey, "0")]
    [InlineData(SimulatorLifecycleServiceCollectionExtensions.TickIntervalKey, "-20")]
    public void InvalidSetting_StopsTheRegistrationAndNamesTheKey(string key, string value)
    {
        var services = Services();

        var error = Assert.Throws<InvalidOperationException>(() => services.AddSimulatorLifecycle(
            Configuration((key, value)),
            new TestEnvironment(Environments.Development)));

        Assert.Contains(key, error.Message);
    }

    private static async Task<SimulatorInstance> RegisterAndStartAsync(IServiceProvider provider)
    {
        var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), ProjectA, "tank-model", "tank-01", TankParameters);
        await provider.GetRequiredService<ISimulatorInstanceRepository>().AddAsync(instance);

        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ILifecycleHandler>()
            .HandleAsync(new LifecycleCommand(ProjectA, instance.Id, 1), LifecycleOperation.Start);
        return instance;
    }

    private static ServiceProvider Build(string environmentName, params (string Key, string Value)[] settings)
    {
        var services = Services();
        services.AddSimulatorLifecycle(Configuration(settings), new TestEnvironment(environmentName));
        return services.BuildServiceProvider(Validation);
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting =>
                new KeyValuePair<string, string?>(setting.Key, setting.Value)))
            .Build();

    // What the host registers before the lifecycle: logging, the instance store, a simulator and the
    // caller's identity per request.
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

    private sealed class TestEnvironment : IHostEnvironment
    {
        public TestEnvironment(string environmentName)
        {
            EnvironmentName = environmentName;
        }

        public string EnvironmentName { get; set; }

        public string ApplicationName { get; set; } = "ScadaLattice.LifecycleTests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}