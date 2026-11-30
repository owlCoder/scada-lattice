using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ApiExceptionMapperTests
{
    private const string CorrelationId = "request-error-1";

    [Fact]
    public void Missing_authentication_returns_401()
    {
        var error = AssertError(new UnauthenticatedException(), 401, "UNAUTHENTICATED");

        Assert.Null(error.Details);
    }

    [Fact]
    public void Denied_permission_returns_403()
    {
        var error = AssertError(new ForbiddenException(), 403, "FORBIDDEN");

        Assert.Null(error.Details);
    }

    [Fact]
    public void Not_found_response_does_not_reveal_the_project_identifier()
    {
        var projectId = Guid.NewGuid();

        var error = AssertError(new ProjectNotFoundException(projectId), 404, "NOT_FOUND");

        Assert.Null(error.Details);
        Assert.DoesNotContain(projectId.ToString(), Serialize(error));
    }

    [Theory]
    [InlineData(ProjectNameViolation.Missing, null)]
    [InlineData(ProjectNameViolation.TooShort, 2)]
    [InlineData(ProjectNameViolation.TooLong, 101)]
    [InlineData(ProjectNameViolation.ContainsControlCharacter, 10)]
    public void Invalid_name_returns_400_with_a_field_error(ProjectNameViolation violation, int? length)
    {
        var exception = new InvalidProjectNameException(violation, length);

        var error = AssertError(exception, 400, "VALIDATION_ERROR");

        Assert.NotNull(error.Details);
        Assert.Equal("PROJECT_NAME_INVALID", error.Details["domainCode"]);
        var messages = Assert.IsType<string[]>(error.Details["name"]);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(messages)));
    }

    [Fact]
    public void Duplicate_name_returns_409_without_exposing_the_owner_or_submitted_name()
    {
        var exception = new DuplicateProjectNameException("private-owner-42", "Private plant name");

        var error = AssertError(exception, 409, "CONFLICT");

        Assert.NotNull(error.Details);
        Assert.Equal("DUPLICATE_PROJECT_NAME", error.Details["domainCode"]);
        Assert.Single(Assert.IsType<string[]>(error.Details["name"]));
        var json = Serialize(error);
        Assert.DoesNotContain("private-owner-42", json);
        Assert.DoesNotContain("Private plant name", json);
    }

    [Fact]
    public void Idempotency_conflict_returns_409_with_a_stable_reason_and_no_request_data()
    {
        var error = AssertError(new IdempotencyConflictException(), 409, "CONFLICT");

        Assert.NotNull(error.Details);
        var detail = Assert.Single(error.Details);
        Assert.Equal("reasonCode", detail.Key);
        Assert.Equal("IDEMPOTENCY_CONFLICT", detail.Value);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public void Version_conflict_returns_409_with_expected_and_current_versions()
    {
        var projectId = Guid.NewGuid();
        var exception = new ProjectVersionConflictException(projectId, 3, 5);

        var error = AssertError(exception, 409, "CONFLICT");

        Assert.NotNull(error.Details);
        Assert.Equal("PROJECT_VERSION_CONFLICT", error.Details["domainCode"]);
        Assert.Equal(3, Assert.IsType<int>(error.Details["expectedConfigVersion"]));
        Assert.Equal(5, Assert.IsType<int>(error.Details["actualConfigVersion"]));
        Assert.DoesNotContain(projectId.ToString(), Serialize(error));
    }

    [Fact]
    public void Invalid_user_identifier_returns_400_without_exposing_its_exception_message()
    {
        var exception = new InvalidExternalUserIdException("Sensitive identity provider details.");

        var error = AssertError(exception, 400, "VALIDATION_ERROR");

        Assert.NotNull(error.Details);
        Assert.Equal("INVALID_USER_ID", error.Details["domainCode"]);
        Assert.DoesNotContain(exception.Message, Serialize(error));
    }

    [Fact]
    public void Domain_rule_failure_returns_422_without_exposing_internal_state_details()
    {
        var exception = new InvalidProjectStateException("Internal persistence state details.");

        var error = AssertError(exception, 422, "DOMAIN_RULE");

        Assert.NotNull(error.Details);
        Assert.Equal("INVALID_PROJECT_STATE", error.Details["domainCode"]);
        Assert.DoesNotContain(exception.Message, Serialize(error));
    }

    [Fact]
    public void Malformed_http_request_returns_400_without_exposing_parser_details()
    {
        var exception = new BadHttpRequestException("Sensitive parser details.", 400);

        var error = AssertError(exception, 400, "VALIDATION_ERROR");

        Assert.Null(error.Details);
        Assert.DoesNotContain(exception.Message, Serialize(error));
    }

    [Fact]
    public void Unexpected_failure_returns_500_without_exposing_secrets_paths_or_exception_types()
    {
        var exception = new InvalidOperationException(
            @"Connection failed: Password=secret-value; C:\private\settings.json",
            new Exception("Private inner exception details."));

        var error = AssertError(exception, 500, "INTERNAL_ERROR");

        Assert.Null(error.Details);
        var json = Serialize(error);
        Assert.DoesNotContain("secret-value", json);
        Assert.DoesNotContain("private", json);
        Assert.DoesNotContain("settings.json", json);
        Assert.DoesNotContain("InvalidOperationException", json);
        Assert.DoesNotContain("Private inner exception details.", json);
    }

    [Fact]
    public void Web_serialization_preserves_the_error_envelope_and_structured_field_details()
    {
        var mapped = ApiExceptionMapper.Map(
            new InvalidProjectNameException(ProjectNameViolation.Missing, null), CorrelationId);
        var json = JsonSerializer.Serialize(mapped.Response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Single(root.EnumerateObject());
        var error = root.GetProperty("error");
        Assert.Equal("VALIDATION_ERROR", error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        Assert.Equal(CorrelationId, error.GetProperty("correlationId").GetString());
        var details = error.GetProperty("details");
        Assert.Equal("PROJECT_NAME_INVALID", details.GetProperty("domainCode").GetString());
        var messages = details.GetProperty("name");
        Assert.Equal(JsonValueKind.Array, messages.ValueKind);
        Assert.Equal(1, messages.GetArrayLength());
        Assert.False(string.IsNullOrWhiteSpace(messages[0].GetString()));
    }

    private static ApiError AssertError(Exception exception, int expectedStatus, string expectedCode)
    {
        var mapped = ApiExceptionMapper.Map(exception, CorrelationId);

        Assert.Equal(expectedStatus, mapped.StatusCode);
        var error = mapped.Response.Error;
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(CorrelationId, error.CorrelationId);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        return error;
    }

    private static string Serialize(ApiError error) =>
        JsonSerializer.Serialize(new ApiErrorResponse(error), new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
