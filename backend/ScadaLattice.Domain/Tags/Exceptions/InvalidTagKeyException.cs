namespace ScadaLattice.Domain.Tags;

/// <summary>
/// The tag key does not satisfy <see cref="TagKeyRules"/>.
/// </summary>
public sealed class InvalidTagKeyException : TagException
{
    public const string ErrorCode = "TAG_KEY_INVALID";

    public InvalidTagKeyException(string message)
        : base(ErrorCode, message)
    {
    }
}
