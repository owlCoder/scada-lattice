namespace ScadaLattice.Domain.Project;

internal static class ProjectIds
{
    public static Guid Require(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidProjectStateException("Project id is required.");
        }

        return id;
    }
}
