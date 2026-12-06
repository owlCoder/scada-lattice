using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Commands;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.CommandTests.Support;

/// <summary>
/// One project with two tank instances I1 and I2, both RUNNING at state version 3, and users of every role.
/// Real catalog, instance store, interlock rules, tag values, idempotency and command history; fakes only for the
/// ports other modules implement (identity, permission, runtime gateway, audit).
/// </summary>
internal sealed class CommandHandlerFixture
{
    public const string Operator = "operator-1";
    public const string Viewer = "viewer-1";
    public const string Outsider = "outsider-1";
    public const int InitialVersion = 3;

    public static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid OtherProjectId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    public CommandHandlerFixture()
    {
        I1 = AddInstance(ProjectId, "tank-01");
        I2 = AddInstance(ProjectId, "tank-02");
        OtherProjectInstance = AddInstance(OtherProjectId, "tank-01");

        Authorization.Set(Operator, ProjectId, CommandAccess.Allowed);
        Authorization.Set(Viewer, ProjectId, CommandAccess.Forbidden);
        CurrentUser.UserId = Operator;

        Handler = new ExecuteSimulatorCommandHandler(
            CurrentUser,
            Correlation,
            Authorization,
            Instances,
            Catalog,
            Idempotency,
            Gateway,
            new CommandInterlockGuard(Rules, Tags),
            Executions,
            Audit,
            Time);

        History = new GetCommandExecutionsHandler(CurrentUser, Authorization, Instances, Executions);
    }

    public Guid I1 { get; }

    public Guid I2 { get; }

    public Guid OtherProjectInstance { get; }

    public FixedTimeProvider Time { get; } = new();

    public FakeCurrentUser CurrentUser { get; } = new();

    public FakeCorrelation Correlation { get; } = new();

    public FakeCommandAuthorization Authorization { get; } = new();

    public InMemorySimulatorInstanceRepository Instances { get; } = new();

    public SimulatorCatalog Catalog { get; } = new(new[] { new TankModelFactory() });

    public InMemoryCommandIdempotency Idempotency { get; } = new();

    public FakeInstanceGateway Gateway { get; } = new();

    public InMemoryInterlockRuleRepository Rules { get; } = new();

    public InMemoryCurrentTagValues Tags { get; } = new();

    public InMemoryCommandExecutionRepository Executions { get; } = new();

    public FakeCommandAudit Audit { get; } = new();

    public ExecuteSimulatorCommandHandler Handler { get; }

    public GetCommandExecutionsHandler History { get; }

    /// <summary>The recorded executions of one instance, newest first.</summary>
    public IReadOnlyList<CommandExecution> Recorded(Guid instanceId) =>
        Executions.ListAsync(instanceId == OtherProjectInstance ? OtherProjectId : ProjectId, instanceId, 1, CommandExecutionPage.MaxPageSize)
            .GetAwaiter().GetResult().Items;

    /// <summary>The recorded executions of every instance of the fixture.</summary>
    public IReadOnlyList<CommandExecution> RecordedAll() =>
        new[] { I1, I2, OtherProjectInstance }.SelectMany(Recorded).ToList();

    public static ExecuteSimulatorCommand SetPump(
        Guid instanceId,
        bool enabled = true,
        string key = "key-1",
        int expectedVersion = InitialVersion,
        Guid? projectId = null) =>
        new(
            projectId ?? ProjectId,
            instanceId,
            TankModelFactory.SetPumpCommand,
            new Dictionary<string, object?> { [TankModelFactory.EnabledArg] = enabled },
            key,
            expectedVersion);

    public Task AddManualBlockAsync(Guid instanceId, bool active, bool onlyWhenEnabling = true, Guid? ruleId = null) =>
        Rules.AddAsync(InterlockRule.Create(
            ruleId ?? Guid.NewGuid(),
            ProjectId,
            instanceId,
            TankModelFactory.SetPumpCommand,
            onlyWhenEnabling ? ArgumentCondition.Create("enabled", ComparisonOperator.Equal, TagValue.Boolean(true)) : null,
            InterlockCondition.ManualBlock(active),
            "Pump run is prohibited during maintenance."));

    public Task AddLevelRuleAsync(Guid instanceId, double limit) =>
        Rules.AddAsync(InterlockRule.Create(
            Guid.NewGuid(),
            ProjectId,
            instanceId,
            TankModelFactory.SetPumpCommand,
            ArgumentCondition.Create("enabled", ComparisonOperator.Equal, TagValue.Boolean(true)),
            InterlockCondition.TagComparison(TankModelFactory.LevelTag, ComparisonOperator.GreaterOrEqual, TagValue.Float(limit)),
            "The tank is too full to start the pump."));

    private Guid AddInstance(Guid projectId, string name)
    {
        var instance = SimulatorInstance.CreateReady(
            Guid.NewGuid(),
            projectId,
            "tank-model",
            name,
            new Dictionary<string, double>
            {
                [TankModelFactory.CapacityM3] = 10,
                [TankModelFactory.InitialM3] = 4,
                [TankModelFactory.InflowM3PerS] = 0.1,
                [TankModelFactory.OutflowM3PerS] = 0.05
            });
        Instances.AddAsync(instance).GetAwaiter().GetResult();
        Gateway.Set(instance.Id, InstanceState.Running, InitialVersion);
        return instance.Id;
    }
}
