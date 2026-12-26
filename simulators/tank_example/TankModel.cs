using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Simulators.Tank;

/// <summary>
/// One tank. The pump fills it, the outflow empties it, and the volume stays between zero and the capacity.
/// </summary>
internal sealed class TankModel : ISimulatorModel
{
    private readonly double _capacityM3;
    private readonly double _inflowM3PerS;
    private readonly double _outflowM3PerS;
    private double _volumeM3;
    private bool _pumpEnabled = true;

    public TankModel(double capacityM3, double initialM3, double inflowM3PerS, double outflowM3PerS)
    {
        if (capacityM3 <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacityM3), "Capacity must be positive.");
        }

        if (initialM3 < 0 || initialM3 > capacityM3)
        {
            throw new ArgumentOutOfRangeException(nameof(initialM3), "Initial volume must be between zero and the capacity.");
        }

        if (inflowM3PerS < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inflowM3PerS), "Inflow cannot be negative.");
        }

        if (outflowM3PerS < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outflowM3PerS), "Outflow cannot be negative.");
        }

        _capacityM3 = capacityM3;
        _volumeM3 = initialM3;
        _inflowM3PerS = inflowM3PerS;
        _outflowM3PerS = outflowM3PerS;
    }

    public IReadOnlyList<TagSample> Step(double dtSeconds)
    {
        if (dtSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dtSeconds), "The time step must be positive.");
        }

        var inflow = _pumpEnabled ? _inflowM3PerS : 0;
        var volume = _volumeM3 + (inflow - _outflowM3PerS) * dtSeconds;
        _volumeM3 = Math.Clamp(volume, 0, _capacityM3);

        return new[]
        {
            new TagSample(TankModelFactory.LevelTag, SimulatorValue.Float(100 * _volumeM3 / _capacityM3)),
            new TagSample(TankModelFactory.PumpEnabledTag, SimulatorValue.Boolean(_pumpEnabled))
        };
    }

    public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args)
    {
        if (commandId != TankModelFactory.SetPumpCommand)
        {
            return CommandResult.Rejected("Unknown command.");
        }

        if (args.Count != 1
            || !args.TryGetValue(TankModelFactory.EnabledArg, out var enabled)
            || enabled.Type != SimulatorValueType.Boolean)
        {
            return CommandResult.Rejected("The command requires one boolean argument named enabled.");
        }

        _pumpEnabled = enabled.AsBoolean();
        return CommandResult.Ok();
    }
}