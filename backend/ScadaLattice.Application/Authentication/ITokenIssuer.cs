namespace ScadaLattice.Application.Authentication;

/// <summary>Creates access tokens for an authenticated user.</summary>
public interface ITokenIssuer
{
    /// <summary>
    /// Issues a token that identifies the user only. Roles are per project and are
    /// read from memberships on every request, so they are never placed in the token.
    /// </summary>
    IssuedToken Issue(string userId);
}

public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt);
