namespace ScadaLattice.Domain.Commands;

/// <summary>An execution with the same id is already stored. Nothing was written.</summary>
public sealed class DuplicateCommandExecutionException : CommandException
{
    public const string ErrorCode = "COMMAND_EXECUTION_DUPLICATE";

    public DuplicateCommandExecutionException(Guid executionId)
        : base(ErrorCode, "A command execution with this id already exists.")
    {
        ExecutionId = executionId;
    }

    public Guid ExecutionId { get; }
}
