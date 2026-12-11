namespace ScadaLattice.Application.HMI.Queries;

public sealed record GetPublishedScreenQuery(
    Guid ProjectId,
    Guid ScreenId,
    string ActorId,
    string CorrelationId);
