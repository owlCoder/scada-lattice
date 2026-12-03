namespace ScadaLattice.Application.Projects;

/// <summary>
/// Integration boundary for the configuration snapshot/transfer service supplied by SC-01 member 3.
/// </summary>
public interface IProjectConfigurationCopyPort
{
    /// <summary>
    /// Takes an in-memory snapshot of the source configuration and imports its sections into the destination.
    /// </summary>
    /// <remarks>
    /// Both projects must already exist and access must have been checked by the caller.
    /// Allocate fresh section entity IDs and share one old-to-new ID map across all sections.
    /// Remap project references to the destination and preserve links between sections.
    /// Do not modify source data, copy runtime data or credentials, or change either project's configuration version.
    /// The caller owns the transaction; participate in its unit of work without starting a nested transaction.
    /// Report any snapshot, validation, or import failure to the caller so the entire copy can be rolled back.
    /// An unavailable transfer service must report failure rather than silently copy no sections.
    /// </remarks>
    Task CopyAsync(
        Guid sourceProjectId,
        Guid destinationProjectId,
        CancellationToken cancellationToken = default);
}
