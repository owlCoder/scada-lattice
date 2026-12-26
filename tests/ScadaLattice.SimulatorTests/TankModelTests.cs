using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests;

public class TankModelTests
{
    private readonly TankModelFactory _factory = new();

    [Fact]
    public void ReferenceTank_After20Steps_Has50PercentLevel()
    {
        var tank = _factory.Create(_factory.Manifest.Parameters);

        var samples = Run(tank, 20);

        Assert.Equal(50.0, Level(samples), 9);
    }

    [Fact]
    public void TwoTanks_HaveIndependentState()
    {
        var first = _factory.Create(Parameters(capacityM3: 10, initialM3: 4));
        var second = _factory.Create(Parameters(capacityM3: 20, initialM3: 5));

        first.HandleCommand(TankModelFactory.SetPumpCommand, PumpArgs(false));

        Assert.Equal(35.0, Level(Run(first, 10)), 9);
        Assert.Equal(30.0, Level(Run(second, 20)), 9);
    }

    [Fact]
    public void Level_NeverExceeds100Percent()
    {
        var tank = _factory.Create(_factory.Manifest.Parameters);

        var samples = Run(tank, 1000);

        Assert.Equal(100.0, Level(samples), 9);
    }

    [Fact]
    public void Level_NeverDropsBelowZero()
    {
        var tank = _factory.Create(_factory.Manifest.Parameters);
        tank.HandleCommand(TankModelFactory.SetPumpCommand, PumpArgs(false));

        var samples = Run(tank, 1000);

        Assert.Equal(0.0, Level(samples), 9);
    }

    [Fact]
    public void UnknownCommand_IsRejected_AndChangesNothing()
    {
        var tank = _factory.Create(_factory.Manifest.Parameters);

        var result = tank.HandleCommand("open_valve", PumpArgs(false));

        Assert.False(result.Accepted);
        Assert.Equal(50.0, Level(Run(tank, 20)), 9);
    }

    [Fact]
    public void SetPump_WithWrongArgumentType_IsRejected()
    {
        var tank = _factory.Create(_factory.Manifest.Parameters);
        var args = new Dictionary<string, SimulatorValue>
        {
            [TankModelFactory.EnabledArg] = SimulatorValue.Integer(1)
        };

        var result = tank.HandleCommand(TankModelFactory.SetPumpCommand, args);

        Assert.False(result.Accepted);
        Assert.NotNull(result.Reason);
    }

    private static IReadOnlyList<TagSample> Run(ISimulatorModel model, int steps)
    {
        IReadOnlyList<TagSample> samples = Array.Empty<TagSample>();
        for (var step = 0; step < steps; step++)
        {
            samples = model.Step(1);
        }

        return samples;
    }

    private static double Level(IReadOnlyList<TagSample> samples) =>
        samples.Single(sample => sample.TagId == TankModelFactory.LevelTag).Value.AsFloat();

    private static Dictionary<string, double> Parameters(double capacityM3, double initialM3) => new()
    {
        [TankModelFactory.CapacityM3] = capacityM3,
        [TankModelFactory.InitialM3] = initialM3,
        [TankModelFactory.InflowM3PerS] = 0.1,
        [TankModelFactory.OutflowM3PerS] = 0.05
    };

    private static Dictionary<string, SimulatorValue> PumpArgs(bool enabled) => new()
    {
        [TankModelFactory.EnabledArg] = SimulatorValue.Boolean(enabled)
    };
}