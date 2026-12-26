using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>
/// Stable codes of <see cref="TelemetryRejection.Code"/>. A rule that already has a tag exception keeps its code.
/// </summary>
public static class TelemetryRejectionCodes
{
    /// <summary>The message is not valid JSON, or a field is missing, unknown, repeated or malformed.</summary>
    public const string MessageInvalid = "TELEMETRY_MESSAGE_INVALID";

    /// <summary>The message has a schema version other than <see cref="TelemetryMessageFormat.SchemaVersion"/>.</summary>
    public const string SchemaVersionUnsupported = "TELEMETRY_SCHEMA_VERSION_UNSUPPORTED";

    /// <summary>The text tag id breaks <see cref="TagKeyRules"/>.</summary>
    public const string TagKeyInvalid = InvalidTagKeyException.ErrorCode;

    /// <summary>The source has no such tag in this project. A tag of another project gives the same answer.</summary>
    public const string TagNotFound = TagNotFoundException.ErrorCode;

    /// <summary>The value cannot be read as the type of the tag. There is no conversion between types.</summary>
    public const string ValueTypeMismatch = TagValueTypeMismatchException.ErrorCode;

    /// <summary>The value is missing although the quality is not BAD.</summary>
    public const string ValueRequired = "TELEMETRY_VALUE_REQUIRED";

    /// <summary>The unit differs from the unit of the tag.</summary>
    public const string UnitMismatch = "TELEMETRY_UNIT_MISMATCH";

    /// <summary>The quality is unknown, or is STALE, which only the platform decides.</summary>
    public const string QualityInvalid = "TELEMETRY_QUALITY_INVALID";
}
