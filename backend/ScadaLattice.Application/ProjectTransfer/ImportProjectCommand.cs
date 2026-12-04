namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Input to the import-project use case, independent of the transport.
/// </summary>
/// <param name="Content">UTF-8 bytes of the export file.</param>
/// <param name="Name">Optional name of the new project; the name stored in the file is used when it is missing.</param>
/// <param name="IdempotencyKey">Caller-supplied retry key, read from the Idempotency-Key header by REST.</param>
/// <param name="ContentTooLarge">Set by a transport that stopped keeping the body after the size limit.</param>
public sealed record ImportProjectCommand(
    byte[] Content,
    string? Name = null,
    string? IdempotencyKey = null,
    bool ContentTooLarge = false);

/// <summary>
/// Identity and configuration version of the project created by an import.
/// </summary>
public sealed record ImportProjectResult(Guid ProjectId, int ConfigVersion);
