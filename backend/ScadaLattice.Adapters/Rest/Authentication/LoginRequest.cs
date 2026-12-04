using System.ComponentModel.DataAnnotations;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Adapters.Rest.Authentication;

/// <summary>Request body for POST /api/v1/auth/login.</summary>
public sealed record LoginRequest
{
    /// <summary>Account identifier, for example sc12-operator.</summary>
    [MaxLength(ExternalUserIdRules.MaxLength)]
    public string? UserId { get; init; }

    /// <summary>Password. The limit keeps one request from forcing very long hashing work.</summary>
    [MaxLength(256)]
    public string? Password { get; init; }
}
