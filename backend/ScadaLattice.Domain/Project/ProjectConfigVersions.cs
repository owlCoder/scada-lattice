namespace ScadaLattice.Domain.Project;

public static class ProjectConfigVersions
{
    /// <summary>Value passed to <c>Save</c> when the project row does not exist yet.</summary>
    public const int NotStored = 0;

    /// <summary>Version assigned when a project is first stored.</summary>
    public const int Initial = 1;
}
