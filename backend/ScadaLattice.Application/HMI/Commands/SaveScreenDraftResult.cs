namespace ScadaLattice.Application.HMI.Commands;

public sealed record SaveScreenDraftResult(Guid ScreenId, int EditVersion, int VersionNumber);
