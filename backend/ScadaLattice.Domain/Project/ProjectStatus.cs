namespace ScadaLattice.Domain.Project;

/// <summary>
/// Persisted project status. Section 4.2 does not define a project lifecycle, so a stored project is <see cref="Active"/>.
/// The word CREATED in the create-operation result belongs to the API (SC-01 member 2), not to this enum.
/// </summary>
public enum ProjectStatus
{
    Active
}
