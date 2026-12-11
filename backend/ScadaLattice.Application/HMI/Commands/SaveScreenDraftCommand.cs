using ScadaLattice.Domain.HMI;

namespace ScadaLattice.Application.HMI.Commands;

public sealed record SaveScreenDraftCommand(
    Guid ProjectId,
    Guid ScreenId,
    ScreenDefinition Definition,
    int ExpectedEditVersion,
    string ActorId,
    string CorrelationId);
