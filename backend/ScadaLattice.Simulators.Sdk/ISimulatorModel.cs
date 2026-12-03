namespace ScadaLattice.Simulators.Sdk;

/// <summary>
/// One running simulator instance. It holds its own state and shares nothing with other instances.
/// </summary>
public interface ISimulatorModel
{
    /// <summary>Advances the simulation by the given time and returns the current value of every tag.</summary>
    IReadOnlyList<TagSample> Step(double dtSeconds);

    /// <summary>Applies a command declared in the manifest, or rejects it with a reason.</summary>
    CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args);
}