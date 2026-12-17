namespace ScadaLattice.Domain.HMI.Exceptions;

public sealed class UnsupportedSchemaVersionException : ScreenDomainException
{
    public UnsupportedSchemaVersionException(string? schemaVersion)
        : base(
            "UNSUPPORTED_SCHEMA_VERSION",
            $"Screen definition schema version '{schemaVersion ?? "<null>"}' is not supported.")
    {
        SchemaVersion = schemaVersion;
    }

    public string? SchemaVersion { get; }
}
