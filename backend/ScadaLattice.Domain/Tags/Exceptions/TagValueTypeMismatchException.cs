namespace ScadaLattice.Domain.Tags;

/// <summary>
/// A value has a different type than the tag or the accessor expects. There is no implicit conversion.
/// </summary>
public sealed class TagValueTypeMismatchException : TagException
{
    public const string ErrorCode = "TAG_VALUE_TYPE_MISMATCH";

    public TagValueTypeMismatchException(TagDataType expected, TagDataType actual)
        : base(ErrorCode, $"Expected a {TagTokens.ToToken(expected)} value, got {TagTokens.ToToken(actual)}.")
    {
        Expected = expected;
        Actual = actual;
    }

    public TagDataType Expected { get; }

    public TagDataType Actual { get; }
}
