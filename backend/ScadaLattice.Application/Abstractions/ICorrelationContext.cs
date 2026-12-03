namespace ScadaLattice.Application.Abstractions;

/// <summary>
/// Provides request correlation without exposing transport details.
/// </summary>
public interface ICorrelationContext
{
    /// <summary>
    /// Non-empty identifier shared by the request, response, and related audit events.
    /// Must remain unchanged throughout the current request.
    /// </summary>
    string CorrelationId { get; }
}
