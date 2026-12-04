namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Declared access right of a tag (specification 4.1). Only a <see cref="ReadWrite"/> tag can be the target of a command.
/// </summary>
public enum TagAccess
{
    Read,
    ReadWrite
}
