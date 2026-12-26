using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ScadaLattice.Application.Authentication;

namespace ScadaLattice.Adapters.Rest.Authentication;

/// <summary>
/// Issues signed JWTs that carry the user id in "sub". The bearer handler maps "sub" to
/// ClaimTypes.NameIdentifier, which <see cref="HttpCurrentUser"/> reads.
/// </summary>
public sealed class JwtTokenIssuer(JwtSettings settings, TimeProvider timeProvider) : ITokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    public IssuedToken Issue(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var now = timeProvider.GetUtcNow();
        var expiresAt = now.Add(settings.Lifetime);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            // Identity only: no role, because roles are per project and checked on every request.
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
            ]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256)
        };

        return new IssuedToken(_handler.CreateToken(descriptor), expiresAt);
    }
}
