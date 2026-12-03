namespace ScadaLattice.Application.Projects;

/// <summary>
/// Input to the create-project use case, independent of the transport.
/// </summary>
/// <param name="Name">Requested project name; validated by the domain.</param>
/// <param name="IdempotencyKey">
/// Retry key supplied by the caller. The REST adapter reads it from the Idempotency-Key header.
/// A missing value is represented by null so the use case can report a validation error.
/// </param>
public sealed record CreateProjectCommand(string? Name, string? IdempotencyKey = null);
