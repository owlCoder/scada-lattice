namespace ScadaLattice.Application.HMI.Queries;

public sealed record GetScreenForEditResult(
    Guid ScreenId,
    Guid ProjectId,
    string Name,
    string? Description,
    int Width,
    int Height,
    int EditVersion,
    string Source,
    ScreenDefinitionResult Definition);
