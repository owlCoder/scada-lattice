using System.Security.Claims;
using ScadaLattice.Application.Abstractions;

namespace ScadaLattice.Adapters.Rest.Authentication;

/// <summary>
/// Reads the caller identifier from authenticated HTTP identities.
/// The SC-12 authentication integration must provide ClaimTypes.NameIdentifier.
/// </summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor
            ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public string? UserId
    {
        get
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            if (principal is null)
            {
                return null;
            }

            var identifiers = principal.Identities
                .Where(identity => identity.IsAuthenticated)
                .SelectMany(identity => identity.Claims)
                .Where(claim => claim.Type == ClaimTypes.NameIdentifier)
                .Select(claim => claim.Value)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            // Missing or conflicting identifiers must not be interpreted as a valid caller.
            return identifiers.Length == 1 && !string.IsNullOrWhiteSpace(identifiers[0])
                ? identifiers[0]
                : null;
        }
    }
}
