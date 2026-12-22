using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Authentication;

public sealed record LoginCommand(string? UserId, string? Password);

public sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAt, string UserId);

/// <summary>
/// Verifies a user id and password and issues an access token.
/// An unknown account and a wrong password produce the same outcome.
/// Every failed attempt is recorded as <c>auth.login</c>; successful sign-ins are not recorded.
/// </summary>
public sealed class LoginHandler(
    ICredentialStore credentials,
    IPasswordHashing hashing,
    ITokenIssuer tokens,
    IAccessControlAuditPort audit,
    ICorrelationContext correlation,
    TimeProvider timeProvider)
{
    public async Task<LoginResult> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrEmpty(command.Password))
        {
            await WriteFailedAttemptAsync(AccessControlAuditOutcomes.Denied,
                AccessControlAuditReasons.InvalidCredentials, cancellationToken);
            throw new UnauthenticatedException();
        }

        string userId;
        string? hash;
        try
        {
            // A malformed identifier is rejected by the shared rule (400), before any lookup.
            userId = ExternalUserIdRules.Normalize(command.UserId);
            hash = await credentials.GetPasswordHashAsync(userId, cancellationToken);
        }
        catch (InvalidExternalUserIdException invalidUser)
        {
            await WriteFailedAttemptAsync(AccessControlAuditOutcomes.Failed, invalidUser.Code, cancellationToken);
            throw;
        }
        catch (DependencyUnavailableException unavailable)
        {
            await WriteFailedAttemptAsync(AccessControlAuditOutcomes.Failed, unavailable.Code, cancellationToken);
            throw;
        }

        // Verify is called even for an unknown account so timing does not reveal which ids exist.
        if (!hashing.Verify(hash, command.Password) || hash is null)
        {
            await WriteFailedAttemptAsync(AccessControlAuditOutcomes.Denied,
                AccessControlAuditReasons.InvalidCredentials, cancellationToken);
            throw new UnauthenticatedException();
        }

        var token = tokens.Issue(userId);
        return new LoginResult(token.AccessToken, token.ExpiresAt, userId);
    }

    /// <summary>
    /// Nobody is signed in, so there is no actor. The typed user id is not recorded either,
    /// because people sometimes type their password into that field.
    /// </summary>
    private Task WriteFailedAttemptAsync(string outcome, string reason, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AccessControlAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: timeProvider.GetUtcNow(),
            ActorId: null,
            Action: AccessControlAuditActions.AuthLogin,
            ProjectId: null,
            ResourceId: null,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: correlation.CorrelationId), cancellationToken);
}
