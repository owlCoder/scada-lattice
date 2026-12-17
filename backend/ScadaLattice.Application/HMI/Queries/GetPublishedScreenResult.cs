namespace ScadaLattice.Application.HMI.Queries;

public sealed record GetPublishedScreenResult(
    Guid ScreenId,
    Guid ProjectId,
    string Name,
    string? Description,
    int Width,
    int Height,
    int EditVersion,
    int VersionNumber,
    string SchemaVersion,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? PublishedBy,
    DateTimeOffset? PublishedAt,
    ScreenDefinitionResult Definition);
