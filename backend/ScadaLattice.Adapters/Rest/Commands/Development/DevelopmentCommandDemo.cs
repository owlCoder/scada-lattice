using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Commands.Development;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.Adapters.Rest.Commands.Development;

public static class DevelopmentCommandDemo
{
    public static readonly Guid ProjectId = new("00000000-0006-4000-8000-000000000001");
    public static readonly Guid TankAId = new("00000000-0006-4000-8000-000000000002");
    public static readonly Guid TankBId = new("00000000-0006-4000-8000-000000000003");
    public static readonly Guid FullTankRuleId = new("00000000-0006-4000-8000-000000000004");

    public static async Task SeedAsync(
        ISimulatorInstanceRepository instances,
        ISimulatorCatalog catalog,
        DevelopmentCommandRuntime runtime,
        IInterlockRuleRepository interlocks,
        CancellationToken cancellationToken = default)
    {
        var factory = catalog.Find("tank-model")
            ?? throw new InvalidOperationException("The demonstration tank model is not in the simulator catalog.");
        await AttachTankAsync(TankAId, "Tank A", 4);
        await AttachTankAsync(TankBId, "Tank B", 10);

        var rule = InterlockRule.Create(FullTankRuleId, ProjectId, TankBId, TankModelFactory.SetPumpCommand,
            ArgumentCondition.Create(TankModelFactory.EnabledArg, ComparisonOperator.Equal, TagValue.Boolean(true)),
            InterlockCondition.TagComparison(TankModelFactory.LevelTag, ComparisonOperator.GreaterOrEqual, TagValue.Float(100)),
            "The pump cannot be started while the tank is full.");
        await interlocks.AddAsync(rule, cancellationToken);

        async Task AttachTankAsync(Guid id, string name, double initialVolume)
        {
            var parameters = new Dictionary<string, double>(factory.Manifest.Parameters)
            {
                [TankModelFactory.InitialM3] = initialVolume,
                [TankModelFactory.OutflowM3PerS] = 0
            };
            var instance = SimulatorInstance.CreateReady(id, ProjectId, factory.Manifest.DefinitionId, name, parameters);
            var model = factory.Create(parameters);
            var initial = model.HandleCommand(TankModelFactory.SetPumpCommand,
                new Dictionary<string, SimulatorValue> { [TankModelFactory.EnabledArg] = SimulatorValue.Boolean(false) });
            if (!initial.Accepted)
            {
                throw new InvalidOperationException("Could not prepare the demonstration tank with its pump off.");
            }

            runtime.Attach(instance, factory.Manifest, model);
            await instances.AddAsync(instance, cancellationToken);
        }
    }
}
