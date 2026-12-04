using System.Security.Cryptography;
using System.Text.Json;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Writes an export document in the layout <see cref="ProjectExportDocumentReader"/> accepts, including its checksum.
/// </summary>
public static class ProjectExportDocumentWriter
{
    public const string ChecksumPrefix = "sha256:";

    public static byte[] Write(ProjectExportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            WriteContent(writer, document);
            writer.WriteString("checksum", ComputeChecksum(document));
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>
    /// SHA-256 of the compact canonical form of every field except the checksum, so whitespace and
    /// equivalent UTC offsets do not change it, while any change of content does.
    /// </summary>
    public static string ComputeChecksum(ProjectExportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteContent(writer, document);
            writer.WriteEndObject();
        }

        return ChecksumPrefix + Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }

    private static void WriteContent(Utf8JsonWriter writer, ProjectExportDocument document)
    {
        writer.WriteString("format", document.Format);
        writer.WriteString("schemaVersion", document.SchemaVersion);
        writer.WriteString("exportedAt", document.ExportedAt.ToUniversalTime());

        writer.WriteStartObject("source");
        writer.WriteString("projectId", document.Source.ProjectId.ToString("D"));
        writer.WriteString("name", document.Source.Name);
        writer.WriteNumber("configVersion", document.Source.ConfigVersion);
        writer.WriteEndObject();

        writer.WriteStartArray("sections");
        foreach (var section in document.Sections)
        {
            writer.WriteStartObject();
            writer.WriteString("name", section.Name);
            writer.WriteString("version", section.Version);
            writer.WritePropertyName("data");
            section.Data.WriteTo(writer);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
