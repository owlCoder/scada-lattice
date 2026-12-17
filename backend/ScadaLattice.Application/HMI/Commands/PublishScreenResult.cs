namespace ScadaLattice.Application.HMI.Commands;

public sealed record PublishScreenResult(Guid ScreenId, int EditVersion, int VersionNumber);
