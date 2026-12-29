using Microsoft.AspNetCore.Http;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Adapters;

public sealed class LifecycleErrorMappingTests
{
    private const string CorrelationId = "lifecycle-test";

    [Fact]
    public void InvalidExpectedStateVersion_MapsToBadRequest()
    {
        var exception = new InvalidInstanceException(
            "expectedStateVersion",
            "Expected state version must be positive.");

        var (statusCode, response) =
            ApiExceptionMapper.Map(exception, CorrelationId);

        Assert.Equal(StatusCodes.Status400BadRequest, statusCode);
        Assert.Equal("VALIDATION_ERROR", response.Error.Code);
        Assert.Equal(CorrelationId, response.Error.CorrelationId);

        var details = Assert.IsAssignableFrom<
            IReadOnlyDictionary<string, object?>>(
                response.Error.Details);

        Assert.Equal(exception.Code, details["domainCode"]);

        var errors = Assert.IsType<string[]>(
            details["expectedStateVersion"]);

        Assert.Single(errors);
        Assert.Equal(
            "Expected state version must be positive.",
            errors[0]);
    }

    [Fact]
    public void InvalidStateTransition_MapsToConflict()
    {
        var exception = new InvalidStateTransitionException(
            InstanceState.Running,
            "Start");

        var (statusCode, response) =
            ApiExceptionMapper.Map(exception, CorrelationId);

        Assert.Equal(StatusCodes.Status409Conflict, statusCode);
        Assert.Equal("CONFLICT", response.Error.Code);
        Assert.Equal(CorrelationId, response.Error.CorrelationId);

        var details = Assert.IsAssignableFrom<
            IReadOnlyDictionary<string, object?>>(
                response.Error.Details);

        Assert.Equal("STATE_CONFLICT", details["domainCode"]);
        Assert.Equal("RUNNING", details["state"]);
        Assert.Equal("Start", details["operation"]);
    }

    [Fact]
    public void StateVersionConflict_MapsToConflict()
    {
        var exception = new StateVersionConflictException(2, 3);

        var (statusCode, response) =
            ApiExceptionMapper.Map(exception, CorrelationId);

        Assert.Equal(StatusCodes.Status409Conflict, statusCode);
        Assert.Equal("CONFLICT", response.Error.Code);
        Assert.Equal(CorrelationId, response.Error.CorrelationId);

        var details = Assert.IsAssignableFrom<
            IReadOnlyDictionary<string, object?>>(
                response.Error.Details);

        Assert.Equal(
            "STATE_VERSION_CONFLICT",
            details["domainCode"]);

        Assert.Equal(2, details["expectedStateVersion"]);
        Assert.Equal(3, details["actualStateVersion"]);
    }
}
