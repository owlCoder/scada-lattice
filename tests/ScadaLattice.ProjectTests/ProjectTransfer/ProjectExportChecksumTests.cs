using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ProjectExportChecksumTests
{
    [Fact]
    public void A_written_file_carries_a_checksum_that_the_reader_accepts()
    {
        var bytes = ProjectExportDocumentWriter.Write(Document("Pumpa"));

        var checksum = JsonNode.Parse(bytes)!["checksum"]!.GetValue<string>();
        Assert.Matches("^sha256:[0-9a-f]{64}$", checksum);
        Assert.Equal("Pumpa", Label(ProjectExportDocumentReader.Read(bytes)));
    }

    [Fact]
    public void Changed_section_data_is_rejected_by_the_checksum()
    {
        var text = Encoding.UTF8.GetString(ProjectExportDocumentWriter.Write(Document("Pumpa")))
            .Replace("\"Pumpa\"", "\"Ventil\"", StringComparison.Ordinal);

        var error = Assert.Throws<ChecksumMismatchException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Equal("CHECKSUM_MISMATCH", error.Code);
        Assert.DoesNotContain("Ventil", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("configVersion")]
    public void Changed_source_fields_are_rejected_by_the_checksum(string field)
    {
        var json = JsonNode.Parse(ProjectExportDocumentWriter.Write(Document("Pumpa")))!.AsObject();
        json["source"]![field] = field == "name" ? "Drugi naziv" : 8;

        Assert.Throws<ChecksumMismatchException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(json.ToJsonString())));
    }

    [Fact]
    public void Reformatting_the_file_does_not_change_its_checksum()
    {
        var compact = JsonNode.Parse(ProjectExportDocumentWriter.Write(Document("Pumpa")))!.ToJsonString();

        var document = ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(compact));

        Assert.Equal("Pumpa", Label(document));
    }

    [Fact]
    public void An_equivalent_utc_offset_does_not_change_the_checksum()
    {
        var json = JsonNode.Parse(ProjectExportDocumentWriter.Write(Document("Pumpa")))!.AsObject();
        json["exportedAt"] = "2026-12-01T12:00:00Z";

        var document = ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(json.ToJsonString()));

        Assert.Equal(TimeSpan.Zero, document.ExportedAt.Offset);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("919c4f1a9f465c36d6efb27b0a2caf8815799e4773e196240edd6dae44e078a5")]
    [InlineData("md5:919c4f1a9f465c36d6efb27b0a2caf88")]
    [InlineData("sha256:919C4F1A9F465C36D6EFB27B0A2CAF8815799E4773E196240EDD6DAE44E078A5")]
    [InlineData("sha256:919c4f1a")]
    public void A_missing_or_malformed_checksum_is_a_format_error(string? checksum)
    {
        var json = JsonNode.Parse(ProjectExportDocumentWriter.Write(Document("Pumpa")))!.AsObject();
        if (checksum is null)
        {
            json.Remove("checksum");
        }
        else
        {
            json["checksum"] = checksum;
        }

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(json.ToJsonString())));

        Assert.Equal("$.checksum", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void Format_errors_are_reported_before_the_checksum_is_compared()
    {
        var json = JsonNode.Parse(ProjectExportDocumentWriter.Write(Document("Pumpa")))!.AsObject();
        json["source"]!["configVersion"] = 0;

        var error = Assert.Throws<ImportFormatException>(() => ProjectExportDocumentReader.Read(Encoding.UTF8.GetBytes(json.ToJsonString())));

        Assert.Equal("$.source.configVersion", Assert.Single(error.Errors).Path);
    }

    [Fact]
    public void The_checksum_does_not_depend_on_the_written_layout()
    {
        var document = Document("Pumpa");

        var fromFile = JsonNode.Parse(ProjectExportDocumentWriter.Write(document))!["checksum"]!.GetValue<string>();

        Assert.Equal(ProjectExportDocumentWriter.ComputeChecksum(document), fromFile);
    }

    private static ProjectExportDocument Document(string label) => new(
        ProjectExportFormat.Name,
        ProjectExportFormat.CurrentSchemaVersion,
        new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
        new ProjectExportSource(Guid.Parse("6f1c2b7e-1d2a-4c3b-9e8f-0a1b2c3d4e5f"), "Postrojenje A", 7),
        new[]
        {
            new ProjectExportSection("items", "1.0", JsonSerializer.SerializeToElement(new JsonObject
            {
                ["items"] = new JsonArray { new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["label"] = label } }
            }))
        });

    private static string? Label(ProjectExportDocument document) =>
        document.Sections[0].Data.GetProperty("items")[0].GetProperty("label").GetString();
}
