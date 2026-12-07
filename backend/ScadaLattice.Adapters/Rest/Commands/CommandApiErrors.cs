using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Commands;

namespace ScadaLattice.Adapters.Rest.Commands;

internal static class CommandApiErrors
{
    internal const string ModelRefusal = "The simulator refused the command.";

    public static (int StatusCode, ApiErrorResponse Response) Map(
        CommandException exception, string correlationId, int? expectedStateVersion = null)
    {
        var (status, code, message) = exception.Code switch
        {
            CommandReasonCodes.CommandUnknown or CommandReasonCodes.ArgumentsInvalid or
                CommandReasonCodes.ArgumentOutOfRange or InvalidExpectedStateVersionException.ErrorCode or
                InvalidCommandQueryException.ErrorCode => (400, "VALIDATION_ERROR", exception.Message),
            CommandReasonCodes.StateConflict or CommandReasonCodes.StateVersionConflict =>
                (409, "CONFLICT", exception.Message),
            CommandReasonCodes.InterlockActive or CommandReasonCodes.InterlockUnverifiable =>
                (422, "DOMAIN_RULE", exception.Message),
            CommandReasonCodes.SimulatorRejected => (422, "DOMAIN_RULE", ModelRefusal),
            CommandReasonCodes.DependencyUnavailable => (503, "DEPENDENCY_UNAVAILABLE", "The simulator is unavailable."),
            _ when exception is CommandExecutionNotFoundException or CommandInstanceNotFoundException =>
                (404, "NOT_FOUND", "The resource was not found."),
            _ => (500, "INTERNAL_ERROR", "An unexpected error occurred.")
        };
        if (status is 404 or 500)
        {
            return (status, new ApiErrorResponse(new ApiError(code, message, correlationId)));
        }

        var details = new Dictionary<string, object?> { ["domainCode"] = exception.Code };
        if (expectedStateVersion is int expected)
        {
            details["expectedStateVersion"] = expected;
        }
        var cause = exception;
        if (exception is CommandRejectedException rejected)
        {
            details["commandExecutionId"] = rejected.CommandExecutionId;
            details["outcome"] = rejected.Result.Outcome.ToString().ToUpperInvariant();
            if (rejected.Result.StateVersion is int version)
            {
                details["currentStateVersion"] = version;
            }
            if (rejected.Result.CurrentState is { } state)
            {
                details["currentState"] = state.ToString().ToUpperInvariant();
            }
            if (rejected.Result.InterlockRuleId is Guid ruleId)
            {
                details["ruleId"] = ruleId;
            }
            cause = rejected.InnerException as CommandException ?? rejected;
        }

        switch (cause)
        {
            case InvalidCommandArgumentsException invalid:
                details["field"] = ArgumentField(invalid.Argument);
                break;
            case CommandArgumentOutOfRangeException range:
                details["field"] = ArgumentField(range.Argument);
                details["minimum"] = range.Min;
                details["maximum"] = range.Max;
                break;
            case InvalidExpectedStateVersionException:
                details["field"] = "expectedStateVersion";
                break;
            case InvalidCommandQueryException query:
                details["field"] = query.Field;
                break;
        }

        return (status, new ApiErrorResponse(new ApiError(code, message, correlationId, details)));
    }

    private static string ArgumentField(string argument) => argument == "args" ? argument : "args." + argument;
}
