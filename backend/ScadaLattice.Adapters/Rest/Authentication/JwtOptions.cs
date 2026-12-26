namespace ScadaLattice.Adapters.Rest.Authentication;

/// <summary>
/// Raw "Jwt" configuration section. The signing key is a secret and must come from the environment
/// (Jwt__Key) or user-secrets, never from a file in the repository.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = "scadalattice";

    public string Audience { get; init; } = "scadalattice-api";

    public string? Key { get; init; }

    public int ExpiresMinutes { get; init; } = 60;
}
