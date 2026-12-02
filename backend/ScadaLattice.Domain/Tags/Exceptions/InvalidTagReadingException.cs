namespace ScadaLattice.Domain.Tags;

/// <summary>
/// A reading violates a model rule: missing value on a non-BAD reading, negative sequence or simulation time,
/// a receive time that is not UTC, or an unknown quality.
/// </summary>
public sealed class InvalidTagReadingException : TagException
{
    public const string ErrorCode = "TAG_READING_INVALID";

    public InvalidTagReadingException(string message)
        : base(ErrorCode, message)
    {
    }
}
