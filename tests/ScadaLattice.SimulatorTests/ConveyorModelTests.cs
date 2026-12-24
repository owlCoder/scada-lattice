using ScadaLattice.Simulators.Conveyor;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.SimulatorTests;

public class ConveyorModelTests
{
    private readonly ConveyorModelFactory _factory = new();

    [Fact]
    public void ReferenceBelt_DeliversTheFirstItem_AfterTheWholeLength()
    {
        // 10 m at 0.5 m/s: the first item needs 20 seconds.
        var belt = _factory.Create(_factory.Manifest.Parameters);

        Assert.Equal(0, Delivered(Run(belt, 19)));
        Assert.Equal(1, Delivered(Run(belt, 1)));
    }

    [Fact]
    public void ReferenceBelt_After40Steps_HasDelivered6Items()
    {
        // 20 m travelled: one item at 10 m and one more for every 2 m after that.
        var belt = _factory.Create(_factory.Manifest.Parameters);

        var samples = Run(belt, 40);

        Assert.Equal(6, Delivered(samples));
        Assert.Equal(0.5, Speed(samples), 9);
        Assert.True(Running(samples));
    }

    [Fact]
    public void StoppedBelt_ShowsZeroSpeed_AndDeliversNothing()
    {
        var belt = _factory.Create(_factory.Manifest.Parameters);
        Run(belt, 20);

        var result = belt.HandleCommand(ConveyorModelFactory.SetRunningCommand, RunningArgs(false));
        var samples = Run(belt, 100);

        Assert.True(result.Accepted);
        Assert.Equal(1, Delivered(samples));
        Assert.Equal(0.0, Speed(samples), 9);
        Assert.False(Running(samples));
    }

    [Fact]
    public void RestartedBelt_ContinuesFromWhereItStopped()
    {
        var belt = _factory.Create(_factory.Manifest.Parameters);
        Run(belt, 10);
        belt.HandleCommand(ConveyorModelFactory.SetRunningCommand, RunningArgs(false));
        Run(belt, 50);

        belt.HandleCommand(ConveyorModelFactory.SetRunningCommand, RunningArgs(true));

        Assert.Equal(0, Delivered(Run(belt, 9)));
        Assert.Equal(1, Delivered(Run(belt, 1)));
    }

    [Fact]
    public void SetSpeed_ChangesHowFastItemsArrive()
    {
        var belt = _factory.Create(_factory.Manifest.Parameters);

        var result = belt.HandleCommand(ConveyorModelFactory.SetSpeedCommand, SpeedArgs(1.0));
        var samples = Run(belt, 10);

        Assert.True(result.Accepted);
        Assert.Equal(1, Delivered(samples));
        Assert.Equal(1.0, Speed(samples), 9);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(5.1)]
    public void SetSpeed_OutOfRange_IsRejected_AndChangesNothing(double speed)
    {
        var belt = _factory.Create(_factory.Manifest.Parameters);

        var result = belt.HandleCommand(ConveyorModelFactory.SetSpeedCommand, SpeedArgs(speed));

        Assert.False(result.Accepted);
        Assert.NotNull(result.Reason);
        Assert.Equal(0.5, Speed(Run(belt, 1)), 9);
    }

    [Fact]
    public void SetSpeed_WithWrongArgumentType_IsRejected()
    {
        var belt = _factory.Create(_factory.Manifest.Parameters);
        var args = new Dictionary<string, SimulatorValue>
        {
            [ConveyorModelFactory.SpeedArg] = SimulatorValue.Integer(1)
        };

        var result = belt.HandleCommand(ConveyorModelFactory.SetSpeedCommand, args);

        Assert.False(result.Accepted);
        Assert.Equal(0.5, Speed(Run(belt, 1)), 9);
    }

    [Fact]
    public void TwoBelts_HaveIndependentState()
    {
        var first = _factory.Create(Parameters(lengthM: 10, speedMPerS: 0.5));
        var second = _factory.Create(Parameters(lengthM: 4, speedMPerS: 1));

        first.HandleCommand(ConveyorModelFactory.SetRunningCommand, RunningArgs(false));

        Assert.Equal(0, Delivered(Run(first, 40)));
        Assert.Equal(4, Delivered(Run(second, 10)));
    }

    [Theory]
    [InlineData(0, 0.5, 2, "lengthM")]
    [InlineData(10, -1, 2, "speedMPerS")]
    [InlineData(10, 6, 2, "speedMPerS")]
    [InlineData(10, 0.5, 0, "itemSpacingM")]
    public void InvalidParameter_IsRejected_WithTheParameterName(
        double lengthM,
        double speedMPerS,
        double itemSpacingM,
        string expectedParameter)
    {
        var parameters = Parameters(lengthM, speedMPerS, itemSpacingM);

        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => _factory.Create(parameters));

        Assert.Equal(expectedParameter, exception.ParamName);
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

    private static long Delivered(IReadOnlyList<TagSample> samples) =>
        samples.Single(sample => sample.TagId == ConveyorModelFactory.ItemsDeliveredTag).Value.AsInteger();

    private static double Speed(IReadOnlyList<TagSample> samples) =>
        samples.Single(sample => sample.TagId == ConveyorModelFactory.SpeedTag).Value.AsFloat();

    private static bool Running(IReadOnlyList<TagSample> samples) =>
        samples.Single(sample => sample.TagId == ConveyorModelFactory.RunningTag).Value.AsBoolean();

    private static Dictionary<string, double> Parameters(double lengthM, double speedMPerS, double itemSpacingM = 2) => new()
    {
        [ConveyorModelFactory.LengthM] = lengthM,
        [ConveyorModelFactory.SpeedMPerS] = speedMPerS,
        [ConveyorModelFactory.ItemSpacingM] = itemSpacingM
    };

    private static Dictionary<string, SimulatorValue> RunningArgs(bool running) => new()
    {
        [ConveyorModelFactory.RunningArg] = SimulatorValue.Boolean(running)
    };

    private static Dictionary<string, SimulatorValue> SpeedArgs(double speed) => new()
    {
        [ConveyorModelFactory.SpeedArg] = SimulatorValue.Float(speed)
    };
}
