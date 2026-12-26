using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Simulators.Conveyor;

/// <summary>
/// One conveyor belt. The first item is on its start when the simulation begins, and another one is placed
/// there every <c>itemSpacingM</c> metres of belt travel. An item is delivered when it reaches the end.
/// </summary>
internal sealed class ConveyorModel : ISimulatorModel
{
    private const double Tolerance = 1e-9;

    private readonly double _lengthM;
    private readonly double _itemSpacingM;
    private double _speedMPerS;
    private double _travelledM;
    private bool _running = true;

    public ConveyorModel(double lengthM, double speedMPerS, double itemSpacingM)
    {
        if (lengthM <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthM), "Length must be positive.");
        }

        if (speedMPerS < 0 || speedMPerS > ConveyorModelFactory.MaxSpeedMPerS)
        {
            throw new ArgumentOutOfRangeException(nameof(speedMPerS), "Speed must be between zero and the maximum speed.");
        }

        if (itemSpacingM <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(itemSpacingM), "Item spacing must be positive.");
        }

        _lengthM = lengthM;
        _speedMPerS = speedMPerS;
        _itemSpacingM = itemSpacingM;
    }

    public IReadOnlyList<TagSample> Step(double dtSeconds)
    {
        if (dtSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dtSeconds), "The time step must be positive.");
        }

        var speed = _running ? _speedMPerS : 0;
        _travelledM += speed * dtSeconds;

        return new[]
        {
            new TagSample(ConveyorModelFactory.SpeedTag, SimulatorValue.Float(speed)),
            new TagSample(ConveyorModelFactory.RunningTag, SimulatorValue.Boolean(_running)),
            new TagSample(ConveyorModelFactory.ItemsDeliveredTag, SimulatorValue.Integer(ItemsDelivered()))
        };
    }

    public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args)
    {
        switch (commandId)
        {
            case ConveyorModelFactory.SetRunningCommand:
                if (args.Count != 1
                    || !args.TryGetValue(ConveyorModelFactory.RunningArg, out var running)
                    || running.Type != SimulatorValueType.Boolean)
                {
                    return CommandResult.Rejected("The command requires one boolean argument named running.");
                }

                _running = running.AsBoolean();
                return CommandResult.Ok();

            case ConveyorModelFactory.SetSpeedCommand:
                if (args.Count != 1
                    || !args.TryGetValue(ConveyorModelFactory.SpeedArg, out var speed)
                    || speed.Type != SimulatorValueType.Float)
                {
                    return CommandResult.Rejected("The command requires one float argument named speed.");
                }

                if (speed.AsFloat() < 0 || speed.AsFloat() > ConveyorModelFactory.MaxSpeedMPerS)
                {
                    return CommandResult.Rejected("The speed must be between zero and the maximum speed.");
                }

                _speedMPerS = speed.AsFloat();
                return CommandResult.Ok();

            default:
                return CommandResult.Rejected("Unknown command.");
        }
    }

    /// <summary>
    /// The first item is delivered when the belt has travelled its whole length, and one more for every
    /// further spacing. The small tolerance keeps a sum of many steps from landing just below a whole item.
    /// </summary>
    private long ItemsDelivered()
    {
        var beyondTheEndM = _travelledM - _lengthM;
        return beyondTheEndM < -Tolerance
            ? 0
            : (long)Math.Floor(beyondTheEndM / _itemSpacingM + Tolerance) + 1;
    }
}
