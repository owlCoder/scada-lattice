namespace ScadaLattice.Application.HMI;

public static class HmiScreenAccessPolicy
{
    public static bool CanEdit(ProjectRole role) =>
        role is ProjectRole.Engineer or ProjectRole.Administrator;

    public static bool CanReadPublished(ProjectRole role) =>
        role is ProjectRole.Viewer
            or ProjectRole.Operator
            or ProjectRole.Engineer
            or ProjectRole.Administrator;
}
