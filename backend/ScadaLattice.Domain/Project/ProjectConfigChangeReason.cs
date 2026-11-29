namespace ScadaLattice.Domain.Project;

/// <summary>
/// Why a configuration version exists. Version 1 uses <see cref="Created"/>, <see cref="Imported"/>, or <see cref="Copied"/>.
/// Every later version uses <see cref="ConfigChanged"/>.
/// </summary>
public enum ProjectConfigChangeReason
{
    Created,
    Imported,
    Copied,
    ConfigChanged
}
