namespace ScadaLattice.Application.HMI.Queries;

public sealed record ListScreensResult(IReadOnlyList<ScreenSummaryResult> Screens);

public sealed record ScreenSummaryResult(
    Guid ScreenId,
    string Name,
    int EditVersion,
    bool HasDraft,
    bool IsPublished);
