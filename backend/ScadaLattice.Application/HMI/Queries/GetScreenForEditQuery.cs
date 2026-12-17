namespace ScadaLattice.Application.HMI.Queries;

public sealed record GetScreenForEditQuery(
    Guid ProjectId,
    Guid ScreenId,
    string ActorId,
    string CorrelationId);
