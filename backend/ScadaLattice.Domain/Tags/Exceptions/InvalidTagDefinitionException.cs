namespace ScadaLattice.Domain.Tags;

/// <summary>
/// A tag definition attribute is missing or invalid. <see cref="Field"/> names the attribute,
/// for example <c>unit</c>, <c>min</c> or <c>sourceId</c>.
/// </summary>
public sealed class InvalidTagDefinitionException : TagException
{
    public const string ErrorCode = "TAG_DEFINITION_INVALID";

    public InvalidTagDefinitionException(string field, string message)
        : base(ErrorCode, message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        Field = field;
    }

    public string Field { get; }
}
