namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Entry point of instance registration (SC-02): checks the caller, runs <see cref="RegisterInstanceHandler"/>
/// and sends one audit event for every outcome to <see cref="ISimulatorAuditPort"/> (SC-09).
/// </summary>
public sealed class AuditedRegisterInstanceHandler
{
    private readonly SimulatorAccess _access;
    private readonly RegisterInstanceHandler _register;
    private readonly SimulatorAudit _audit;

    public AuditedRegisterInstanceHandler(SimulatorAccess access, RegisterInstanceHandler register, SimulatorAudit audit)
    {
        _access = access;
        _register = register;
        _audit = audit;
    }

    /// <summary>
    /// Registers the instance for the authenticated caller. The user comes from the security context, never
    /// from the request. A denied or rejected attempt is audited and thrown again unchanged.
    /// </summary>
    public Task<RegisterInstanceResult> HandleAsync(
        Guid projectId,
        string? definitionId,
        string? name,
        IReadOnlyDictionary<string, double>? parameters,
        string? schemaVersion,
        CancellationToken cancellationToken = default) =>
        _audit.RunAsync(
            SimulatorAuditActions.Register,
            projectId,
            instanceId: null,
            async token =>
            {
                var userId = await _access.RequireProjectAsync(projectId, token).ConfigureAwait(false);
                return await _register
                    .HandleAsync(
                        new RegisterInstanceCommand(projectId, definitionId, name, parameters, schemaVersion, userId),
                        token)
                    .ConfigureAwait(false);
            },
            registered => registered.InstanceId,
            cancellationToken);
}