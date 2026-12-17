using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// A command whose id, arguments, argument types and ranges match the simulator manifest.
/// <see cref="Args"/> go to the model; <see cref="TagArgs"/> are the same values for <c>CommandExecution</c>.
/// </summary>
public sealed record ValidatedCommand(
    CommandDescriptor Descriptor,
    IReadOnlyDictionary<string, SimulatorValue> Args,
    IReadOnlyDictionary<string, TagValue> TagArgs);
