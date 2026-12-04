namespace ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;

/// <summary>
/// Persisted receipt for a successfully completed project operation.
/// The project mutation and this receipt must commit in the same database transaction.
/// </summary>
public sealed class ProjectIdempotencyRecord
{
    /// <summary>Normalized opaque caller ID; part of the unique key scope.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>Stable operation token (CREATE or COPY); part of the unique key scope.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Caller-supplied case-sensitive key; part of the unique key scope.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>SHA-256 fingerprint of the normalized request, encoded as hexadecimal.</summary>
    public string RequestFingerprint { get; set; } = string.Empty;

    /// <summary>
    /// Stable versioned identifier of the saved result contract, independent of CLR assembly versions.
    /// </summary>
    public string ResultContract { get; set; } = string.Empty;

    /// <summary>
    /// Serialized successful use-case result. Contains no credentials or complete request body.
    /// </summary>
    public string ResultJson { get; set; } = string.Empty;

    /// <summary>Real UTC completion time with offset +00:00.</summary>
    public DateTimeOffset CompletedAt { get; set; }
}
