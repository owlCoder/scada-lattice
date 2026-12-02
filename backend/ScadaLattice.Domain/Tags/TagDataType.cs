namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Value type of a tag (SC-04). Text tokens used by manifests, telemetry and storage are in <see cref="TagTokens"/>.
/// </summary>
public enum TagDataType
{
    Float,
    Integer,
    Boolean
}
