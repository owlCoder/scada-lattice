using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Domain.Commands;

/// <summary>
/// Which instance lifecycle states accept commands. The command handler checks it for a clear error, and every
/// <c>IInstanceCommandGateway</c> checks it again atomically with the state version, so both use this one rule.
/// </summary>
/// <remarks>
/// Only <see cref="InstanceState.Running"/> accepts commands, matching the reference scenario (start the model, then
/// change the pump). The specification does not fix this set; it is a team decision kept in one place.
/// </remarks>
public static class CommandInstanceRules
{
    public static bool AcceptsCommands(InstanceState state) => state == InstanceState.Running;
}
