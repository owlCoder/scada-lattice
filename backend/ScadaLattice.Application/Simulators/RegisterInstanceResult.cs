using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Simulators;

/// <summary>Outcome of a successful registration.</summary>
/// <param name="InstanceId">New unique id of the instance.</param>
/// <param name="State">Always <see cref="InstanceState.Ready"/>.</param>
/// <param name="StateVersion">Version the next state-changing request must name.</param>
/// <param name="ProjectConfigVersion">Configuration version of the project after the registration.</param>
/// <param name="Tags">Tags the instance will report, as declared by the manifest.</param>
public sealed record RegisterInstanceResult(
    Guid InstanceId,
    InstanceState State,
    int StateVersion,
    int ProjectConfigVersion,
    IReadOnlyList<TagDescriptor> Tags);
