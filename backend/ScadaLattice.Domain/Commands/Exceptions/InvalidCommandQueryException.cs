namespace ScadaLattice.Domain.Commands;

/// <summary>A history query has an invalid page or page size. <see cref="Field"/> names the parameter.</summary>
public sealed class InvalidCommandQueryException : CommandException
{
    public const string ErrorCode = "COMMAND_QUERY_INVALID";

    public InvalidCommandQueryException(string field, string message)
        : base(ErrorCode, message)
    {
        Field = field;
    }

    public string Field { get; }
}
