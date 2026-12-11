namespace ScadaLattice.Application.HMI.Commands;

public sealed record CreateScreenCommand(
    Guid ProjectId,
    string Name,
    string? Description,
    int Width,
    int Height,
    string ActorId,
    string CorrelationId);
