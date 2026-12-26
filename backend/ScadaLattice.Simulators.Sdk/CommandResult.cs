namespace ScadaLattice.Simulators.Sdk;

/// <summary>Outcome of a command sent to a model. A rejected command changes nothing and carries a reason.</summary>
public sealed record CommandResult(bool Accepted, string? Reason = null)
{
    public static CommandResult Ok() => new(true);

    public static CommandResult Rejected(string reason) => new(false, reason);
}