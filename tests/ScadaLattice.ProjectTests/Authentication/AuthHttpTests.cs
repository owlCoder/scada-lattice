using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Infrastructure.Authentication;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Authentication;

/// <summary>
/// Login and bearer authentication through real HTTP, ending at HttpCurrentUser.
/// </summary>
public sealed class AuthHttpTests
{
    internal const string Password = "correct horse battery staple";

    [Fact]
    public async Task Login_returns_a_token_that_identifies_the_caller()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.LoginAsync("sc12-operator", Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Bearer", body.RootElement.GetProperty("tokenType").GetString());
        Assert.Equal("sc12-operator", body.RootElement.GetProperty("userId").GetString());
        Assert.False(body.RootElement.TryGetProperty("role", out _));

        var token = body.RootElement.GetProperty("accessToken").GetString()!;
        Assert.Equal("sc12-operator", await host.WhoAmIAsync(token));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_account_get_the_same_401()
    {
        await using var host = await TestHost.StartAsync();

        using var wrongPassword = await host.LoginAsync("sc12-operator", "wrong");
        using var unknownUser = await host.LoginAsync("nobody", Password);

        foreach (var response in new[] { wrongPassword, unknownUser })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            using var body = await ReadJsonAsync(response);
            var error = body.RootElement.GetProperty("error");
            Assert.Equal("UNAUTHENTICATED", error.GetProperty("code").GetString());
            Assert.Equal("Authentication is required.", error.GetProperty("message").GetString());
            Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("correlationId").GetString()));
        }
    }

    [Fact]
    public async Task Failed_login_audit_has_the_same_correlation_id_as_the_response()
    {
        await using var host = await TestHost.StartAsync();
        var audit = host.Services.GetRequiredService<DevelopmentAccessControlAuditPort>();
        const string typedPassword = "my-secret-attempt";

        using var response = await host.LoginAsync("sc12-operator", typedPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var headerId = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        using var body = await ReadJsonAsync(response);
        var bodyId = body.RootElement.GetProperty("error").GetProperty("correlationId").GetString();

        var attempt = Assert.Single(audit.Events);
        AccessControlAuditRules.AssertValid(attempt);
        Assert.False(string.IsNullOrWhiteSpace(attempt.CorrelationId));
        Assert.Equal(headerId, attempt.CorrelationId);
        Assert.Equal(bodyId, attempt.CorrelationId);
        Assert.Equal(AccessControlAuditActions.AuthLogin, attempt.Action);
        Assert.Equal(AccessControlAuditOutcomes.Denied, attempt.Outcome);
        Assert.Equal("INVALID_CREDENTIALS", attempt.Reason);
        AccessControlAuditRules.AssertContainsNone(audit.Events, typedPassword, "sc12-operator");
        Assert.DoesNotContain(typedPassword, body.RootElement.GetRawText());
    }

    [Fact]
    public async Task Successful_login_writes_no_audit_event_and_its_token_is_never_audited()
    {
        await using var host = await TestHost.StartAsync();
        var audit = host.Services.GetRequiredService<DevelopmentAccessControlAuditPort>();

        var token = await host.LoginForTokenAsync("sc12-operator", Password);
        using var _ = await host.LoginAsync("sc12-operator", "wrong");

        var attempt = Assert.Single(audit.Events);
        AccessControlAuditRules.AssertContainsNone([attempt], token, Password);
    }

    [Fact]
    public async Task Oversized_password_is_rejected_without_echoing_it()
    {
        await using var host = await TestHost.StartAsync();
        var longPassword = new string('p', 300);

        using var response = await host.LoginAsync("sc12-operator", longPassword);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("VALIDATION_ERROR", text);
        Assert.DoesNotContain(longPassword, text);
    }

    [Fact]
    public async Task Missing_forged_or_expired_token_gives_no_identity()
    {
        await using var host = await TestHost.StartAsync();
        var settings = host.Services.GetRequiredService<JwtSettings>();

        var forged = new JwtTokenIssuer(JwtSettings.Create(new JwtOptions(), isDevelopment: true), TimeProvider.System)
            .Issue("sc12-admin").AccessToken;
        var expired = new JwtTokenIssuer(settings, new JwtTokenTests.FixedTime(DateTimeOffset.UtcNow.AddHours(-3)))
            .Issue("sc12-admin").AccessToken;

        Assert.Equal("", await host.WhoAmIAsync(null));
        Assert.Equal("", await host.WhoAmIAsync(forged));
        Assert.Equal("", await host.WhoAmIAsync(expired));
        Assert.Equal("", await host.WhoAmIAsync("not-a-jwt"));
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    internal sealed class TestHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public IServiceProvider Services => app.Services;

        /// <param name="configure">Adds the services an extra endpoint under test needs.</param>
        /// <param name="seed">Runs before the host starts, for example to add memberships.</param>
        public static async Task<TestHost> StartAsync(
            Action<IServiceCollection>? configure = null,
            Func<IServiceProvider, Task>? seed = null)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(AuthController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
            builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
            builder.Services.AddSingleton<ICredentialStore, InMemoryCredentialStore>();
            builder.Services.AddSingleton<DevelopmentAccessControlAuditPort>();
            builder.Services.AddSingleton<IAccessControlAuditPort>(
                provider => provider.GetRequiredService<DevelopmentAccessControlAuditPort>());
            builder.Services.AddScadaAuthentication(builder.Configuration, builder.Environment);
            configure?.Invoke(builder.Services);

            var app = builder.Build();
            app.UseExceptionHandler();
            app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            // Test-only probe: shows what HttpCurrentUser sees for the request.
            app.MapGet("/test/whoami", (ICurrentUser user) => Results.Text(user.UserId ?? ""));

            var store = app.Services.GetRequiredService<ICredentialStore>();
            var hashing = app.Services.GetRequiredService<IPasswordHashing>();
            await store.SetPasswordHashAsync("sc12-operator", hashing.Hash(Password));

            try
            {
                if (seed is not null)
                {
                    await seed(app.Services);
                }

                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await app.StartAsync(timeout.Token);
                var address = app.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                return new TestHost(app, new HttpClient
                {
                    BaseAddress = new Uri(address),
                    Timeout = TimeSpan.FromSeconds(10)
                });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public Task<HttpResponseMessage> LoginAsync(string userId, string password)
        {
            var json = JsonSerializer.Serialize(new { userId, password });
            return client.PostAsync("/api/v1/auth/login", new StringContent(json, Encoding.UTF8, "application/json"));
        }

        public async Task<string> LoginForTokenAsync(string userId, string password)
        {
            using var response = await LoginAsync(userId, password);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = await ReadJsonAsync(response);
            return body.RootElement.GetProperty("accessToken").GetString()!;
        }

        public Task<HttpResponseMessage> GetAsync(string path, string? token)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return client.SendAsync(request);
        }

        public async Task<string> WhoAmIAsync(string? token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/test/whoami");
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }
    }
}
