namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Old-to-new identifier map shared by all sections of one transfer, so links between sections are preserved.
/// </summary>
public interface IIdMap
{
    /// <summary>Returns the new identifier for an element; the same kind and source identifier always map to the same value.</summary>
    Guid Map(string kind, Guid sourceId);
}
