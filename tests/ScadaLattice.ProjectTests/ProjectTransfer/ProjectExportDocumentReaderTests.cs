using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ProjectExportDocumentReaderTests
{
    private static readonly Guid SourceProjectId = Guid.Parse("6f1c2b7e-1d2a-4c3b-9e8f-0a1b2c3d4e5f");

    [Fact]
    public void Valid_document_is_read_with_its_source_and_sections()
    {
        var document = ProjectExportDocumentReader.Read(Bytes(ValidDocument()));

        Assert.Equal(ProjectExportFormat.Name, document.Format);
        Assert.Equal("1.0", document.SchemaVersion);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), document.ExportedAt);
        Assert.Equal(new ProjectExportSource(SourceProjectId, "Postrojenje A", 7), document.Source);
        Assert.Equal(new[] { "items", "links" }, document.Sections.Select(section => section.Name));
        Assert.Equal("1.0", document.Sections[0].Version);
        Assert.Equal("Pumpa", document.Sections[0].Data.GetProperty("items")[0].GetProperty("label").GetString());
    }

    [Fact]
    public void Section_data_stays_readable_after_the_source_bytes_are_released()
    {
        var bytes = Bytes(ValidDocument());

        var document = ProjectExportDocumentReader.Read(bytes);
        Array.Clear(bytes);

        Assert.Equal(JsonValueKind.Object, document.Sections[1].Data.ValueKind);
        Assert.Equal(1, document.Sections[1].Data.GetProperty("links").GetArrayLength());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"format\": ")]
    [InlineData("{\"format\": \"scadalattice-project\",}")]
    public void Text_that_is_not_valid_json_is_a_format_error_at_the_root(string text)
    {
        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Equal("IMPORT_FORMAT_INVALID", error.Code);
        Assert.Equal("$", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void Invalid_utf8_is_a_format_error()
    {
        var bytes = new byte[] { 0x7B, 0x22, 0xFF, 0xFE, 0x22, 0x7D };

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(bytes));

        Assert.Equal("$", Assert.Single(error.Errors).Path);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    public void A_root_that_is_not_an_object_is_a_format_error(string text)
    {
        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Equal("$", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void Nesting_deeper_than_the_limit_is_a_format_error()
    {
        var depth = ProjectExportDocumentReader.MaxDepth + 1;
        var text = string.Concat(Enumerable.Repeat("{\"a\":", depth)) + "1" + new string('}', depth);

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Equal("$", Assert.Single(error.Errors).Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("scadalattice-projects")]
    [InlineData("SCADALATTICE-PROJECT")]
    public void A_missing_or_wrong_format_name_is_a_format_error(string? format)
    {
        var json = ValidDocument();
        if (format is null)
        {
            json.Remove("format");
        }
        else
        {
            json["format"] = format;
        }

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal("$.format", Assert.Single(error.Errors).Path);
    }

    [Theory]
    [InlineData("9.9")]
    [InlineData("1.1")]
    [InlineData("2.0")]
    [InlineData("1")]
    public void An_unsupported_schema_version_is_reported_as_unsupported_with_the_supported_versions(string version)
    {
        var json = ValidDocument();
        json["schemaVersion"] = version;

        var error = Assert.Throws<UnsupportedSchemaVersionException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal("UNSUPPORTED_SCHEMA_VERSION", error.Code);
        Assert.Equal(new[] { "1.0" }, error.SupportedVersions);
        Assert.DoesNotContain(version, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_of_another_version_is_unsupported_even_when_the_rest_does_not_match_version_one()
    {
        var text = """
            { "format": "scadalattice-project", "schemaVersion": "9.9", "payload": [1, 2, 3] }
            """;

        Assert.Throws<UnsupportedSchemaVersionException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void A_schema_version_that_is_not_a_string_is_a_format_error()
    {
        var json = ValidDocument();
        json["schemaVersion"] = 1.0;

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal("$.schemaVersion", Assert.Single(error.Errors).Path);
    }

    [Theory]
    [InlineData("$", "extra")]
    [InlineData("$.source", "ownerId")]
    [InlineData("$.sections[0]", "owner")]
    public void An_unknown_property_is_reported_with_its_path(string parentPath, string property)
    {
        var json = ValidDocument();
        var parent = parentPath switch
        {
            "$" => json,
            "$.source" => json["source"]!.AsObject(),
            _ => json["sections"]![0]!.AsObject()
        };
        parent[property] = "value";

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal($"{parentPath}.{property}", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void Every_missing_required_field_is_reported()
    {
        var json = ValidDocument();
        json.Remove("exportedAt");
        json["source"]!.AsObject().Remove("projectId");
        json["sections"]![1]!.AsObject().Remove("version");

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal(
            new[] { "$.exportedAt", "$.source.projectId", "$.sections[1].version" },
            error.Errors.Select(item => item.Path));
    }

    [Theory]
    [InlineData("projectId", "\"not-a-guid\"")]
    [InlineData("projectId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("name", "\"   \"")]
    [InlineData("name", "7")]
    [InlineData("configVersion", "0")]
    [InlineData("configVersion", "\"7\"")]
    [InlineData("configVersion", "1.5")]
    public void An_invalid_source_value_is_reported_on_its_field(string field, string rawValue)
    {
        var json = ValidDocument();
        json["source"]![field] = JsonNode.Parse(rawValue);

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal($"$.source.{field}", Assert.Single(error.Errors).Path);
    }

    [Theory]
    [InlineData("2026-12-01T12:00:00")]
    [InlineData("2026-12-01T13:00:00+01:00")]
    [InlineData("1. 12. 2026.")]
    public void An_export_time_that_is_not_utc_is_a_format_error(string exportedAt)
    {
        var json = ValidDocument();
        json["exportedAt"] = exportedAt;

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal("$.exportedAt", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void An_explicit_zero_offset_is_accepted_as_utc()
    {
        var json = ValidDocument();
        json["exportedAt"] = "2026-12-01T12:00:00+00:00";

        var document = ProjectExportDocumentReader.Read(Bytes(json));

        Assert.Equal(TimeSpan.Zero, document.ExportedAt.Offset);
    }

    [Fact]
    public void Sections_must_be_an_array_of_objects_with_object_data()
    {
        var json = ValidDocument();
        var sections = json["sections"]!.AsArray();
        sections.Add("tags");
        sections[0]!["data"] = new JsonArray();

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal(new[] { "$.sections[0].data", "$.sections[2]" }, error.Errors.Select(item => item.Path));
    }

    [Fact]
    public void A_repeated_section_name_is_a_format_error()
    {
        var json = ValidDocument();
        json["sections"]![1]!["name"] = "items";

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal("$.sections[1].name", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void An_empty_section_list_is_valid()
    {
        var json = ValidDocument();
        json["sections"] = new JsonArray();

        var document = ProjectExportDocumentReader.Read(Bytes(json));

        Assert.Empty(document.Sections);
    }

    [Theory]
    [InlineData("""{ "format": "scadalattice-project", "format": "other", "schemaVersion": "1.0" }""", "$.format")]
    [InlineData("""{ "format": "scadalattice-project", "schemaVersion": "9.9", "schemaVersion": "1.0" }""", "$.schemaVersion")]
    public void A_repeated_root_property_is_rejected_before_it_is_interpreted(string text, string path)
    {
        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Equal(path, Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void A_repeated_property_inside_the_source_is_a_format_error()
    {
        var text = ValidDocument().ToJsonString().Replace(
            "\"name\":\"Postrojenje A\"",
            "\"name\":\"Postrojenje A\",\"name\":\"Postrojenje B\"",
            StringComparison.Ordinal);

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Equal("$.source.name", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void Error_messages_do_not_contain_submitted_values()
    {
        const string secret = "lozinka-123";
        var json = ValidDocument();
        json["exportedAt"] = secret;
        json["source"]!["configVersion"] = secret;
        json["sections"]![0]!["version"] = new JsonObject { ["value"] = secret };

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Bytes(json)));

        Assert.Equal(3, error.Errors.Count);
        Assert.All(error.Errors, item => Assert.DoesNotContain(secret, item.Message, StringComparison.Ordinal));
        Assert.DoesNotContain(secret, error.Message, StringComparison.Ordinal);
    }

    private static JsonObject ValidDocument() => new()
    {
        ["format"] = "scadalattice-project",
        ["schemaVersion"] = "1.0",
        ["exportedAt"] = "2026-12-01T12:00:00Z",
        ["source"] = new JsonObject
        {
            ["projectId"] = SourceProjectId.ToString(),
            ["name"] = "Postrojenje A",
            ["configVersion"] = 7
        },
        ["sections"] = new JsonArray
        {
            new JsonObject
            {
                ["name"] = "items",
                ["version"] = "1.0",
                ["data"] = new JsonObject
                {
                    ["items"] = new JsonArray { new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["label"] = "Pumpa" } }
                }
            },
            new JsonObject
            {
                ["name"] = "links",
                ["version"] = "1.0",
                ["data"] = new JsonObject
                {
                    ["links"] = new JsonArray { new JsonObject { ["itemId"] = Guid.NewGuid().ToString() } }
                }
            }
        }
    };

    private static byte[] Bytes(JsonObject json) => Encoding.UTF8.GetBytes(json.ToJsonString());
}
