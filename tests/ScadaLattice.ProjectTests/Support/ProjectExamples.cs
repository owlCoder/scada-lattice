using ScadaLattice.Domain.Project;

namespace ScadaLattice.ProjectTests.Support;

internal static class ProjectExamples
{
    public static readonly DateTimeOffset CreatedAt = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    public static ScadaProject Create(
        string name = "Postrojenje A",
        string ownerId = "owner-1",
        string? actorId = null,
        ProjectConfigChangeReason origin = ProjectConfigChangeReason.Created,
        Guid? id = null,
        DateTimeOffset? createdAt = null) =>
        ScadaProject.Create(
            id ?? Guid.NewGuid(),
            name,
            ownerId,
            actorId ?? ownerId,
            createdAt ?? CreatedAt,
            origin);
}
