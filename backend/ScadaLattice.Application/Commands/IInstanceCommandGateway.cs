using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// The narrow port between the command use case and the runtime that holds live simulator models (specification
/// Annex B, steps 3 and 5). SC-03 owns the runtime; until it exists a development gateway implements this port.
/// </summary>
/// <remarks>
/// <see cref="ExecuteAsync"/> checks the state and the state version and applies the command as one atomic step, so of
/// two commands with the same expected version exactly one succeeds. <see cref="GetStateAsync"/> only lets the handler
/// reject a request early with a clear error; it does not replace the atomic check. Both operations throw
/// <c>DependencyUnavailableException</c> when the runtime or the simulator cannot be reached, and then nothing changed.
/// </remarks>
public interface IInstanceCommandGateway
{
    /// <summary>
    /// The current lifecycle state and state version of a registered instance. An instance the runtime has not
    /// started reports its registered state, for example <see cref="InstanceState.Ready"/>.
    /// </summary>
    Task<InstanceRuntimeState> GetStateAsync(
        Guid projectId,
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies the command to the instance's model only when the instance accepts commands
    /// (<see cref="CommandInstanceRules.AcceptsCommands"/>) and its state version equals
    /// <paramref name="expectedStateVersion"/>. When the model applies the command, the state version grows by exactly
    /// one. Every other outcome changes nothing. A command of instance I1 never reaches the model of I2.
    /// </summary>
    Task<InstanceCommandOutcome> ExecuteAsync(
        Guid projectId,
        Guid instanceId,
        string commandId,
        IReadOnlyDictionary<string, SimulatorValue> args,
        int expectedStateVersion,
        CancellationToken cancellationToken = default);
}

/// <summary>The lifecycle state and state version of an instance at one moment.</summary>
public sealed record InstanceRuntimeState(InstanceState State, int StateVersion);

/// <summary>What <see cref="IInstanceCommandGateway.ExecuteAsync"/> did.</summary>
public enum InstanceCommandOutcomeKind
{
    /// <summary>The model applied the command; <see cref="InstanceCommandOutcome.StateVersion"/> is the new version.</summary>
    Applied,

    /// <summary>The model was called and refused the command with a reason. Nothing changed.</summary>
    RejectedByModel,

    /// <summary>The instance is not in a state that accepts commands. Nothing changed.</summary>
    StateConflict,

    /// <summary>The state version is not the expected one. Nothing changed.</summary>
    VersionConflict
}

/// <summary>
/// Result of <see cref="IInstanceCommandGateway.ExecuteAsync"/>. <see cref="State"/> and <see cref="StateVersion"/> are
/// the instance state after the call: the new version when the command was applied, the unchanged one otherwise.
/// </summary>
public sealed record InstanceCommandOutcome(
    InstanceCommandOutcomeKind Kind,
    InstanceState State,
    int StateVersion,
    string? Reason = null)
{
    public static InstanceCommandOutcome Applied(InstanceState state, int newStateVersion) =>
        new(InstanceCommandOutcomeKind.Applied, state, newStateVersion);

    public static InstanceCommandOutcome RejectedByModel(InstanceState state, int stateVersion, string reason) =>
        new(InstanceCommandOutcomeKind.RejectedByModel, state, stateVersion, reason);

    public static InstanceCommandOutcome StateConflict(InstanceState state, int stateVersion) =>
        new(InstanceCommandOutcomeKind.StateConflict, state, stateVersion);

    public static InstanceCommandOutcome VersionConflict(InstanceState state, int stateVersion) =>
        new(InstanceCommandOutcomeKind.VersionConflict, state, stateVersion);
}
