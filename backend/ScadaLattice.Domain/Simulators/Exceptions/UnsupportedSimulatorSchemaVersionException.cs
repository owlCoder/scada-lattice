namespace ScadaLattice.Domain.Simulators;

/// <summary>The request names a schema version the platform does not support (ARH-06). Nothing was written.</summary>
public sealed class UnsupportedSimulatorSchemaVersionException : SimulatorException
{
    public const string ErrorCode = "UNSUPPORTED_SCHEMA_VERSION";

    public UnsupportedSimulatorSchemaVersionException(string supportedVersion)
        : base(ErrorCode, $"Only schema version {supportedVersion} is supported.")
    {
        SupportedVersion = supportedVersion;
    }

    public string SupportedVersion { get; }
}
