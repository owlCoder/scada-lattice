namespace ScadaLattice.Domain.Project;

/// <summary>
/// Persistence-independent checks shared by every <see cref="IProjectRepository"/> implementation.
/// </summary>
internal static class ProjectSaveRules
{
    public static void EnsureInsert(ScadaProject project, int expectedConfigVersion)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (expectedConfigVersion != ProjectConfigVersions.NotStored)
        {
            throw new InvalidProjectStateException(
                "A new project is saved with expected configuration version 0, because no row exists yet.");
        }

        if (project.ConfigVersion != ProjectConfigVersions.Initial || project.Versions.Count != 1)
        {
            throw new InvalidProjectStateException("A new project must be stored at configuration version 1.");
        }
    }

    public static void EnsureUpdate(ScadaProject current, ScadaProject incoming, int expectedConfigVersion)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(incoming);

        if (incoming.Id != current.Id)
        {
            throw new InvalidProjectStateException("Project id cannot change.");
        }

        if (current.ConfigVersion != expectedConfigVersion)
        {
            throw new ProjectVersionConflictException(current.Id, expectedConfigVersion, current.ConfigVersion);
        }

        if (incoming.ConfigVersion != expectedConfigVersion + 1)
        {
            throw new InvalidProjectStateException("Configuration version must increase by exactly 1.");
        }

        if (!string.Equals(incoming.Name, current.Name, StringComparison.Ordinal))
        {
            throw new InvalidProjectStateException("Project name cannot change through Save.");
        }

        if (incoming.Status != current.Status)
        {
            throw new InvalidProjectStateException("Project status cannot change through Save.");
        }

        if (!incoming.Ownership.Equals(current.Ownership))
        {
            throw new InvalidProjectStateException("Project ownership cannot change through Save.");
        }

        if (incoming.CreatedAt != current.CreatedAt)
        {
            throw new InvalidProjectStateException("Project creation time cannot change.");
        }

        if (incoming.Versions.Count != current.Versions.Count + 1)
        {
            throw new InvalidProjectStateException("A configuration change appends exactly one history entry.");
        }

        for (var index = 0; index < current.Versions.Count; index++)
        {
            if (!incoming.Versions[index].Equals(current.Versions[index]))
            {
                throw new InvalidProjectStateException("Existing configuration history cannot be rewritten.");
            }
        }
    }
}
