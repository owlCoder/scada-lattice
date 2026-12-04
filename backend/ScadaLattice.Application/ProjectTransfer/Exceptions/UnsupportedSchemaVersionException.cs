namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// The import file has a schema version this platform does not support. Nothing was written.
/// </summary>
public sealed class UnsupportedSchemaVersionException : ProjectTransferException
{
    public const string ErrorCode = "UNSUPPORTED_SCHEMA_VERSION";

    public UnsupportedSchemaVersionException(IReadOnlyList<string> supportedVersions)
        : base(ErrorCode, "Project export schema version is not supported.")
    {
        SupportedVersions = supportedVersions ?? throw new ArgumentNullException(nameof(supportedVersions));
    }

    public IReadOnlyList<string> SupportedVersions { get; }
}
