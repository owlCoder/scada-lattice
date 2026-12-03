namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Input to the export-project use case, independent of the transport.
/// </summary>
public sealed record ExportProjectQuery(Guid ProjectId);

/// <summary>
/// Export file of a project: UTF-8 JSON content and a suggested file name.
/// </summary>
public sealed record ExportProjectResult(byte[] Content, string FileName);
