using System.Text.Json;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Writes an export document in the layout <see cref="ProjectExportDocumentReader"/> accepts.
/// </summary>
public static class ProjectExportDocumentWriter
{
    public static byte[] Write(ProjectExportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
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
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }
}
