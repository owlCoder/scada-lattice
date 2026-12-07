using Microsoft.IdentityModel.JsonWebTokens;
using ScadaLattice.Adapters.Rest.Authentication;

namespace ScadaLattice.ProjectTests.Authentication;

public sealed class JwtTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static JwtSettings Settings(string? key = null, int minutes = 60) =>
        JwtSettings.Create(new JwtOptions { Key = key, ExpiresMinutes = minutes }, isDevelopment: true);

    [Fact]
    public async Task Token_validates_and_carries_only_identity()
    {
        var settings = Settings();
        var issued = new JwtTokenIssuer(settings, new FixedTime(DateTimeOffset.UtcNow)).Issue("sc12-viewer");

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(
            issued.AccessToken, settings.CreateValidationParameters());

        Assert.True(result.IsValid);
        var token = new JsonWebToken(issued.AccessToken);
        Assert.Equal("sc12-viewer", token.Subject);
        // Roles are per project and must never be in the token.
        Assert.DoesNotContain(token.Claims, claim => claim.Type.Contains("role", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Token_expires_after_the_configured_lifetime()
    {
        var issued = new JwtTokenIssuer(Settings(minutes: 15), new FixedTime(Now)).Issue("sc12-viewer");

        Assert.Equal(Now.AddMinutes(15), issued.ExpiresAt);
        Assert.Equal(Now.AddMinutes(15).UtcDateTime, new JsonWebToken(issued.AccessToken).ValidTo);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var issued = new JwtTokenIssuer(Settings(), new FixedTime(DateTimeOffset.UtcNow)).Issue("sc12-admin");

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(
            issued.AccessToken, Settings().CreateValidationParameters());

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Key_is_required_outside_development_and_must_be_long_enough()
    {
        Assert.Throws<InvalidOperationException>(() =>
            JwtSettings.Create(new JwtOptions(), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() =>
            JwtSettings.Create(new JwtOptions { Key = "too-short" }, isDevelopment: false));

        var settings = JwtSettings.Create(
            new JwtOptions { Key = new string('k', JwtSettings.MinimumKeyBytes) }, isDevelopment: false);
        Assert.Equal(JwtSettings.MinimumKeyBytes, settings.SigningKey.Key.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(JwtSettings.MaximumLifetimeMinutes + 1)]
    public void Lifetime_outside_the_allowed_range_is_rejected(int minutes)
    {
        Assert.Throws<InvalidOperationException>(() => Settings(minutes: minutes));
    }

    internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
