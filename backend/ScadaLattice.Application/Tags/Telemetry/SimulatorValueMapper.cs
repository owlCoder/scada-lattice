using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>Translates a value of the simulator SDK into the tag model.</summary>
public static class SimulatorValueMapper
{
    /// <summary>The same value with the same type. An integer stays a <see cref="long"/> all the way.</summary>
    public static TagValue ToTagValue(SimulatorValue value) => value.Type switch
    {
        SimulatorValueType.Float => TagValue.Float(value.AsFloat()),
        SimulatorValueType.Integer => TagValue.Integer(value.AsInteger()),
        SimulatorValueType.Boolean => TagValue.Boolean(value.AsBoolean()),
        _ => throw new ArgumentOutOfRangeException(nameof(value), "Unknown simulator value type.")
    };
}
