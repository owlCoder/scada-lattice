namespace ScadaLattice.Application.Commands;

/// <summary>
/// A request to run a command on a simulator instance (specification 7: <c>commandId</c>, <c>args</c>,
/// <c>idempotencyKey</c>, <c>expectedStateVersion</c>). The actor is never part of the request: the handler takes it
/// from the authenticated context. Arguments are plain JSON values as the REST adapter read them, see
/// <see cref="CommandArgumentValidator"/>.
/// </summary>
public sealed record ExecuteSimulatorCommand(
    Guid ProjectId,
    Guid InstanceId,
    string? CommandId,
    IReadOnlyDictionary<string, object?>? Args,
    string? IdempotencyKey,
    int ExpectedStateVersion);
