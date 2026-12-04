using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Authentication;

public sealed record LoginCommand(string? UserId, string? Password);

public sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAt, string UserId);

/// <summary>
/// Verifies a user id and password and issues an access token.
/// An unknown account and a wrong password produce the same outcome.
/// </summary>
public sealed class LoginHandler(
    ICredentialStore credentials,
    IPasswordHashing hashing,
    ITokenIssuer tokens)
{
    public async Task<LoginResult> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrEmpty(command.Password))
        {
            throw new UnauthenticatedException();
        }

        // A malformed identifier is rejected by the shared rule (400), before any lookup.
        var userId = ExternalUserIdRules.Normalize(command.UserId);

        var hash = await credentials.GetPasswordHashAsync(userId, cancellationToken);

        // Verify is called even for an unknown account so timing does not reveal which ids exist.
        if (!hashing.Verify(hash, command.Password) || hash is null)
        {
            throw new UnauthenticatedException();
        }

        var token = tokens.Issue(userId);
        return new LoginResult(token.AccessToken, token.ExpiresAt, userId);
    }
}
