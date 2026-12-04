using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ProjectTransferErrorMappingTests
{
    private const string CorrelationId = "transfer-request-1";

    [Fact]
    public void Import_format_error_returns_400_with_every_field_path()
    {
        var exception = new ImportFormatException(new[]
        {
            new ImportFormatError("$.exportedAt", "A UTC timestamp is required."),
            new ImportFormatError("$.source.projectId", "A non-empty project identifier is required.")
        });

        var (status, body) = Map(exception);

        Assert.Equal(400, status);
        Assert.Equal("VALIDATION_ERROR", body.GetProperty("code").GetString());
        Assert.Equal(CorrelationId, body.GetProperty("correlationId").GetString());
        var details = body.GetProperty("details");
        Assert.Equal("IMPORT_FORMAT_INVALID", details.GetProperty("reasonCode").GetString());
        Assert.Equal(
            new[] { "$.exportedAt", "$.source.projectId" },
            details.GetProperty("errors").EnumerateArray().Select(error => error.GetProperty("path").GetString()));
    }

    [Fact]
    public void Too_large_import_returns_413_with_the_limit()
    {
        var (status, body) = Map(new ImportTooLargeException(1024));

        Assert.Equal(413, status);
        Assert.Equal("VALIDATION_ERROR", body.GetProperty("code").GetString());
        Assert.Equal("IMPORT_TOO_LARGE", body.GetProperty("details").GetProperty("reasonCode").GetString());
        Assert.Equal(1024, body.GetProperty("details").GetProperty("maxBytes").GetInt64());
    }

    [Fact]
    public void Request_body_rejected_by_the_server_limit_returns_413()
    {
        var (status, body) = Map(new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge));

        Assert.Equal(413, status);
        Assert.Equal("IMPORT_TOO_LARGE", body.GetProperty("details").GetProperty("reasonCode").GetString());
        Assert.DoesNotContain("Request body too large", body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public void Unsupported_schema_version_returns_422_domain_rule_with_supported_versions()
    {
        var (status, body) = Map(new UnsupportedSchemaVersionException(new[] { "1.0" }));

        Assert.Equal(422, status);
        Assert.Equal("DOMAIN_RULE", body.GetProperty("code").GetString());
        Assert.Equal("Project export schema version is not supported.", body.GetProperty("message").GetString());
        var details = body.GetProperty("details");
        Assert.Equal("UNSUPPORTED_SCHEMA_VERSION", details.GetProperty("domainCode").GetString());
        Assert.Equal(new[] { "1.0" }, details.GetProperty("supportedVersions").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public void Transfer_rules_return_422_with_their_domain_code_and_location()
    {
        var unknown = Map(new UnknownSectionException("$.sections[2]")).Body.GetProperty("details");
        var foreign = Map(new ForeignProjectReferenceException("links")).Body.GetProperty("details");
        var dangling = Map(new DanglingReferenceException("links", "item")).Body.GetProperty("details");

        Assert.Equal("UNKNOWN_SECTION", unknown.GetProperty("domainCode").GetString());
        Assert.Equal("$.sections[2]", unknown.GetProperty("sectionPath").GetString());
        Assert.Equal("FOREIGN_PROJECT_REFERENCE", foreign.GetProperty("domainCode").GetString());
        Assert.Equal("links", foreign.GetProperty("section").GetString());
        Assert.Equal("DANGLING_REFERENCE", dangling.GetProperty("domainCode").GetString());
        Assert.Equal("item", dangling.GetProperty("kind").GetString());
    }

    [Fact]
    public void Checksum_mismatch_returns_422_domain_rule()
    {
        var (status, body) = Map(new ChecksumMismatchException());

        Assert.Equal(422, status);
        Assert.Equal("DOMAIN_RULE", body.GetProperty("code").GetString());
        Assert.Equal("CHECKSUM_MISMATCH", body.GetProperty("details").GetProperty("domainCode").GetString());
    }

    [Fact]
    public void Section_errors_are_listed_with_section_and_path()
    {
        var (status, body) = Map(new SectionInvalidException(new[]
        {
            new SectionValidationError("items", "$.items[0].id", "An item identifier is required."),
            new SectionValidationError("links", "$.links[3]", "A link is invalid.")
        }));

        Assert.Equal(422, status);
        var errors = body.GetProperty("details").GetProperty("errors").EnumerateArray().ToArray();
        Assert.Equal("SECTION_INVALID", body.GetProperty("details").GetProperty("domainCode").GetString());
        Assert.Equal(
            new[] { ("items", "$.items[0].id"), ("links", "$.links[3]") },
            errors.Select(error => (error.GetProperty("section").GetString()!, error.GetProperty("path").GetString()!)));
    }

    [Fact]
    public void Tag_rule_errors_return_422_domain_rule_with_their_code_and_a_generic_message()
    {
        var errors = new TagException[]
        {
            new InvalidTagDefinitionException("unit", "Unit 'lozinka-123' is invalid."),
            new InvalidTagKeyException("Key 'lozinka-123' is invalid."),
            new DuplicateTagException(Guid.NewGuid())
        };

        foreach (var exception in errors)
        {
            var (status, body) = Map(exception);

            Assert.Equal(422, status);
            Assert.Equal("DOMAIN_RULE", body.GetProperty("code").GetString());
            Assert.Equal(exception.Code, body.GetProperty("details").GetProperty("domainCode").GetString());
            Assert.Equal("The operation violates a tag rule.", body.GetProperty("message").GetString());
            Assert.DoesNotContain("lozinka-123", body.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Other_server_request_errors_keep_their_existing_mapping()
    {
        var (status, body) = Map(new BadHttpRequestException("Malformed.", StatusCodes.Status400BadRequest));

        Assert.Equal(400, status);
        Assert.Equal("VALIDATION_ERROR", body.GetProperty("code").GetString());
        Assert.False(body.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object
            && details.TryGetProperty("reasonCode", out _));
    }

    private static (int Status, JsonElement Body) Map(Exception exception)
    {
        var (status, response) = ApiExceptionMapper.Map(exception, CorrelationId);
        var json = JsonSerializer.SerializeToElement(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return (status, json.GetProperty("error"));
    }
}
