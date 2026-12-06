namespace ScadaLattice.Domain.Commands;

/// <summary>One page of command executions and the total number of executions of the instance.</summary>
public sealed record CommandExecutionPage(
    IReadOnlyList<CommandExecution> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    /// <summary>Requires <paramref name="page"/> of at least 1 and <paramref name="pageSize"/> from 1 to <see cref="MaxPageSize"/>.</summary>
    public static void RequireValid(int page, int pageSize)
    {
        if (page < 1)
        {
            throw new InvalidCommandQueryException("page", "Page must be at least 1.");
        }

        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            throw new InvalidCommandQueryException("pageSize", $"Page size must be from 1 to {MaxPageSize}.");
        }
    }
}
