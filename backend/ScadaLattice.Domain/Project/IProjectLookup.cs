namespace ScadaLattice.Domain.Project;

/// <summary>
/// Port other modules use to check that a project exists and to record that its configuration changed.
/// Recording a change raises <see cref="ScadaProject.ConfigVersion"/> by exactly one.
/// </summary>
public interface IProjectLookup
{
    Task<bool> ExistsAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>The current configuration version, or null when the project does not exist.</summary>
    Task<int?> GetConfigVersionAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Appends a CONFIG_CHANGED history entry and returns the new configuration version.
    /// Throws <see cref="ProjectNotFoundException"/> or <see cref="ProjectVersionConflictException"/> without writing
    /// when the project is missing or <paramref name="expectedConfigVersion"/> is stale.
    /// </summary>
    Task<int> RecordConfigurationChangeAsync(
        Guid projectId,
        int expectedConfigVersion,
        string changedBy,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken = default);
}
