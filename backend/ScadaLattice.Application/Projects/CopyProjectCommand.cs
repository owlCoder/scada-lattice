namespace ScadaLattice.Application.Projects;

/// <summary>
/// Input to the copy-project use case, independent of the transport.
/// </summary>
/// <param name="SourceProjectId">Identifier of the existing project to copy.</param>
/// <param name="Name">Requested name of the new project; validated by the domain.</param>
/// <param name="IdempotencyKey">Caller-supplied retry key, read from the Idempotency-Key header by REST.</param>
public sealed record CopyProjectCommand(
    Guid SourceProjectId,
    string? Name,
    string? IdempotencyKey = null);
