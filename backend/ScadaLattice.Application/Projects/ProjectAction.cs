namespace ScadaLattice.Application.Projects;

/// <summary>
/// Project operations passed to the authorization port. Permission rules belong to SC-12.
/// </summary>
public enum ProjectAction
{
    /// <summary>Create a new project; there is no existing target project.</summary>
    Create,

    /// <summary>Read project details or include the project in a list.</summary>
    Read,

    /// <summary>Copy an existing source project; creating the destination also requires Create.</summary>
    Copy,

    /// <summary>Export a visible project's configuration; the caller must also be allowed to Read it.</summary>
    Export,

    /// <summary>Import a project from an export file; creating the new project also requires Create.</summary>
    Import
}
