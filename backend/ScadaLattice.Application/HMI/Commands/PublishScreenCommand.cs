namespace ScadaLattice.Application.HMI.Commands;

public sealed record PublishScreenCommand(
    Guid ProjectId,
    Guid ScreenId,
    int ExpectedEditVersion,
    string ActorId,
    string CorrelationId);
