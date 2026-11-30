namespace ScadaLattice.Application.Abstractions;

/// <summary>
/// Provides the current caller's identity without exposing transport or authentication details.
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// Opaque user identifier from the authenticated context, or null when unauthenticated.
    /// Must not be taken from the project request body.
    /// </summary>
    string? UserId { get; }
}
