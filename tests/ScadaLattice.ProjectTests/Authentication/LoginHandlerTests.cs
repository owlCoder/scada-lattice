using ScadaLattice.Application.Authentication;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Authentication;

namespace ScadaLattice.ProjectTests.Authentication;

public sealed class LoginHandlerTests
{
    private const string Password = "correct horse battery staple";

    private readonly InMemoryCredentialStore _store = new();
    private readonly RecordingHashing _hashing = new();
    private readonly RecordingIssuer _issuer = new();

    private LoginHandler Handler => new(_store, _hashing, _issuer);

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
