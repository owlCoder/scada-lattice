using ScadaLattice.Infrastructure.Authentication;

namespace ScadaLattice.ProjectTests.Authentication;

public sealed class PasswordHashingTests
{
    private readonly IdentityPasswordHashing _hashing = new();

    [Fact]
    public void Hash_is_not_the_password_and_is_salted()
    {
        var first = _hashing.Hash("same password");
        var second = _hashing.Hash("same password");

        Assert.DoesNotContain("same password", first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Verify_accepts_only_the_original_password()
    {
        var hash = _hashing.Hash("s3cret-value");

        Assert.True(_hashing.Verify(hash, "s3cret-value"));
        Assert.False(_hashing.Verify(hash, "s3cret-valuE"));
        Assert.False(_hashing.Verify(hash, ""));
    }

    [Fact]
    public void Missing_or_corrupted_hash_never_verifies()
    {
        Assert.False(_hashing.Verify(null, "anything"));
        Assert.False(_hashing.Verify("not base64 at all!", "anything"));
        Assert.False(_hashing.Verify("AAAA", "anything"));
    }
}
