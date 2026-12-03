using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

/// <summary>
/// Builds export files for tests. A file whose fields cannot be read gets a well-formed placeholder checksum,
/// because format errors are reported before the checksum is compared.
/// </summary>
internal static class ExportFiles
{
    public const string PlaceholderChecksum = "sha256:0000000000000000000000000000000000000000000000000000000000000000";

    public static byte[] Signed(JsonObject json)
    {
        var copy = json.DeepClone().AsObject();
        copy["checksum"] = Checksum(copy);
        return Encoding.UTF8.GetBytes(copy.ToJsonString());
    }

    public static string Checksum(JsonObject json)
    {
        try
        {
            var source = json["source"]!.AsObject();
            var document = new ProjectExportDocument(
                json["format"]!.GetValue<string>(),
                json["schemaVersion"]!.GetValue<string>(),
                DateTimeOffset.Parse(json["exportedAt"]!.GetValue<string>(), CultureInfo.InvariantCulture),
                new ProjectExportSource(
                    Guid.Parse(source["projectId"]!.GetValue<string>()),
                    source["name"]!.GetValue<string>(),
                    source["configVersion"]!.GetValue<int>()),
                json["sections"]!.AsArray()
                    .Select(section => new ProjectExportSection(
                        section!["name"]!.GetValue<string>(),
                        section["version"]!.GetValue<string>(),
                        JsonSerializer.SerializeToElement(section["data"])))
                    .ToList());
            return ProjectExportDocumentWriter.ComputeChecksum(document);
        }
        catch (Exception)
        {
            return PlaceholderChecksum;
        }
    }
}
