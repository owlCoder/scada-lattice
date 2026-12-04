namespace ScadaLattice.Domain.Tags;

/// <summary>
/// The value cannot be represented as a tag value, for example a float that is NaN or infinite.
/// </summary>
public sealed class InvalidTagValueException : TagException
{
    public const string ErrorCode = "TAG_VALUE_INVALID";

    public InvalidTagValueException(string message)
        : base(ErrorCode, message)
    {
    }
}
