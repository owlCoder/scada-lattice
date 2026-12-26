namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Entry point of instance removal (SC-02): checks the caller, runs <see cref="RemoveInstanceHandler"/>
/// and sends one audit event for every outcome to <see cref="ISimulatorAuditPort"/> (SC-09).
/// </summary>
public sealed class AuditedRemoveInstanceHandler
{
    private readonly SimulatorAccess _access;
    private readonly RemoveInstanceHandler _remove;
    private readonly SimulatorAudit _audit;

    public AuditedRemoveInstanceHandler(SimulatorAccess access, RemoveInstanceHandler remove, SimulatorAudit audit)
    {
        _access = access;
        _remove = remove;
        _audit = audit;
    }

    /// <summary>
    /// Removes the instance for the authenticated caller. A denied or rejected attempt is audited and thrown
    /// again unchanged.
    /// </summary>
    public Task<RemoveInstanceResult> HandleAsync(
        Guid projectId,
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        _audit.RunAsync(
            SimulatorAuditActions.Remove,
            projectId,
            instanceId,
            async token =>
            {
                var userId = await _access.RequireProjectAsync(projectId, token).ConfigureAwait(false);
                return await _remove
                    .HandleAsync(new RemoveInstanceCommand(projectId, instanceId, userId), token)
                    .ConfigureAwait(false);
            },
            createdInstanceId: null,
            cancellationToken);
}