using ScadaLattice.Application.Authentication;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Infrastructure.Authentication;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Authentication;

public sealed class LoginHandlerTests
{
    private const string Password = "correct horse battery staple";

    private readonly InMemoryCredentialStore _store = new();
    private readonly RecordingHashing _hashing = new();
    private readonly RecordingIssuer _issuer = new();
    private readonly DevelopmentAccessControlAuditPort _audit = new();

    private LoginHandler Handler => new(_store, _hashing, _issuer,
        _audit, new FixedCorrelation("sc12-login-test"), TimeProvider.System);

    private AccessControlAuditEvent SingleFailedAttempt()
    {
        var attempt = Assert.Single(_audit.Events);
        AccessControlAuditRules.AssertValid(attempt);
        Assert.Equal(AccessControlAuditActions.AuthLogin, attempt.Action);
        Assert.Equal("sc12-login-test", attempt.CorrelationId);
        Assert.Null(attempt.ActorId);
        Assert.Null(attempt.ProjectId);
        Assert.Null(attempt.ResourceId);
        Assert.Null(attempt.PreviousState);
        Assert.Null(attempt.NewState);
        return attempt;
    }

    [Fact]
    public async Task Successful_login_is_not_audited()
    {
        await GivenAccountAsync("sc12-operator");

        await Handler.HandleAsync(new LoginCommand("sc12-operator", Password));

        Assert.Empty(_audit.Events);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_account_are_audited_identically()
    {
        await GivenAccountAsync("sc12-operator");

        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => Handler.HandleAsync(new LoginCommand("sc12-operator", "wrong-password")));
        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => Handler.HandleAsync(new LoginCommand("nobody", Password)));

        AccessControlAuditRules.AssertAllValid(_audit.Events);
        Assert.All(_audit.Events, attempt =>
        {
            Assert.Equal(AccessControlAuditOutcomes.Denied, attempt.Outcome);
            Assert.Equal("INVALID_CREDENTIALS", attempt.Reason);
            Assert.Null(attempt.ActorId);
            Assert.Null(attempt.ResourceId);
        });
        var (first, second) = (_audit.Events[0], _audit.Events[1]);
        Assert.Equal(first with { EventId = second.EventId, OccurredAt = second.OccurredAt }, second);

        // Neither the typed user id nor any password reaches the audit.
        AccessControlAuditRules.AssertContainsNone(_audit.Events, "sc12-operator", "nobody", "wrong-password", Password);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Missing_password_is_audited_as_invalid_credentials(string? password)
    {
        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => Handler.HandleAsync(new LoginCommand("sc12-operator", password)));

        var attempt = SingleFailedAttempt();
        Assert.Equal(AccessControlAuditOutcomes.Denied, attempt.Outcome);
        Assert.Equal("INVALID_CREDENTIALS", attempt.Reason);
    }

    [Fact]
    public async Task Malformed_user_id_is_audited_as_failed()
    {
        await Assert.ThrowsAsync<InvalidExternalUserIdException>(
            () => Handler.HandleAsync(new LoginCommand("bad\u0001id", Password)));

        var attempt = SingleFailedAttempt();
        Assert.Equal(AccessControlAuditOutcomes.Failed, attempt.Outcome);
        Assert.Equal("INVALID_USER_ID", attempt.Reason);
    }

    [Fact]
    public async Task Unavailable_credential_store_is_audited_as_failed()
    {
        var handler = new LoginHandler(new UnavailableStore(), _hashing, _issuer,
            _audit, new FixedCorrelation("sc12-login-test"), TimeProvider.System);

        await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => handler.HandleAsync(new LoginCommand("sc12-operator", Password)));

        var attempt = SingleFailedAttempt();
        Assert.Equal(AccessControlAuditOutcomes.Failed, attempt.Outcome);
        Assert.Equal("DEPENDENCY_UNAVAILABLE", attempt.Reason);
    }

    private sealed class UnavailableStore : ICredentialStore
    {
        public Task<string?> GetPasswordHashAsync(string userId, CancellationToken cancellationToken = default) =>
            throw new DependencyUnavailableException();

        public Task<bool> SetPasswordHashAsync(string userId, string passwordHash, CancellationToken cancellationToken = default) =>
            throw new DependencyUnavailableException();
    }

    private async Task GivenAccountAsync(string userId) =>
        await _store.SetPasswordHashAsync(userId, _hashing.Hash(Password));

    [Fact]
    public async Task Correct_password_returns_a_token_for_the_normalized_user_id()
    {
        await GivenAccountAsync("sc12-operator");

        var result = await Handler.HandleAsync(new LoginCommand("  sc12-operator ", Password));

        Assert.Equal("sc12-operator", result.UserId);
        Assert.Equal("token-for-sc12-operator", result.AccessToken);
        Assert.Equal(["sc12-operator"], _issuer.IssuedFor);
    }

    [Fact]
    public async Task Wrong_password_is_unauthenticated_and_issues_no_token()
    {
        await GivenAccountAsync("sc12-operator");

        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => Handler.HandleAsync(new LoginCommand("sc12-operator", "wrong")));
        Assert.Empty(_issuer.IssuedFor);
    }

    [Fact]
    public async Task Unknown_account_is_unauthenticated_and_still_does_the_hash_work()
    {
        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => Handler.HandleAsync(new LoginCommand("nobody", Password)));

        // The check ran against no stored hash, so timing matches a wrong password.
        Assert.Equal([null], _hashing.VerifiedHashes);
        Assert.Empty(_issuer.IssuedFor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Missing_password_is_unauthenticated(string? password)
    {
        await GivenAccountAsync("sc12-operator");

        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => Handler.HandleAsync(new LoginCommand("sc12-operator", password)));
    }

    [Fact]
    public async Task Malformed_user_id_is_a_validation_error()
    {
        await Assert.ThrowsAsync<InvalidExternalUserIdException>(
            () => Handler.HandleAsync(new LoginCommand("   ", Password)));
    }

    private sealed class RecordingHashing : IPasswordHashing
    {
        private readonly IdentityPasswordHashing _real = new();

        public List<string?> VerifiedHashes { get; } = [];

        public string Hash(string password) => _real.Hash(password);

        public bool Verify(string? passwordHash, string password)
        {
            VerifiedHashes.Add(passwordHash);
            return _real.Verify(passwordHash, password);
        }
    }

    private sealed class RecordingIssuer : ITokenIssuer
    {
        public List<string> IssuedFor { get; } = [];

        public IssuedToken Issue(string userId)
        {
            IssuedFor.Add(userId);
            return new IssuedToken("token-for-" + userId, DateTimeOffset.UnixEpoch);
        }
    }
}
