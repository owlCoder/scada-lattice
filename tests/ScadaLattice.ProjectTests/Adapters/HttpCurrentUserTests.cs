using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using ScadaLattice.Adapters.Rest.Authentication;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class HttpCurrentUserTests
{
    [Fact]
    public void Authenticated_identifier_is_returned_as_an_opaque_string()
    {
        var user = CreateUser(Authenticated("operator-2"));

        Assert.Equal("operator-2", user.UserId);
    }

    [Fact]
    public void Missing_http_request_has_no_current_user()
    {
        var user = new HttpCurrentUser(new ContextAccessorStub());

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Anonymous_request_has_no_current_user()
    {
        var user = CreateUser(new ClaimsIdentity());

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Identifier_on_an_unauthenticated_identity_is_ignored()
    {
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "untrusted-user") });
        var user = CreateUser(identity);

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Authenticated_identity_requires_the_agreed_identifier_claim()
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, "display-name"),
            new Claim("sub", "unmapped-subject")
        }, "test");
        var user = CreateUser(identity);

        Assert.Null(user.UserId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_authenticated_identifier_is_rejected(string identifier)
    {
        var user = CreateUser(Authenticated(identifier));

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Unauthenticated_claims_do_not_override_or_conflict_with_an_authenticated_identifier()
    {
        var unauthenticated = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "untrusted-user") });
        var user = CreateUser(unauthenticated, Authenticated("engineer-1"));

        Assert.Equal("engineer-1", user.UserId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Repeated_identical_identifiers_are_accepted(bool separateIdentities)
    {
        var user = separateIdentities
            ? CreateUser(Authenticated("engineer-1"), Authenticated("engineer-1"))
            : CreateUser(Authenticated("engineer-1", "engineer-1"));

        Assert.Equal("engineer-1", user.UserId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Conflicting_authenticated_identifiers_are_rejected(bool separateIdentities)
    {
        var user = separateIdentities
            ? CreateUser(Authenticated("engineer-1"), Authenticated("engineer-2"))
            : CreateUser(Authenticated("engineer-1", "engineer-2"));

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Identifiers_with_different_casing_are_not_treated_as_the_same_user()
    {
        var user = CreateUser(Authenticated("engineer-1", "Engineer-1"));

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Request_headers_query_and_body_do_not_supply_an_authenticated_identity()
    {
        using var body = new MemoryStream(Encoding.UTF8.GetBytes("{\"userId\":\"forged-user\"}"));
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-ID"] = "forged-user";
        context.Request.QueryString = new QueryString("?userId=forged-user");
        context.Request.Body = body;
        var user = new HttpCurrentUser(new ContextAccessorStub { HttpContext = context });

        Assert.Null(user.UserId);
    }

    [Fact]
    public void Switching_requests_does_not_reuse_the_previous_user_identifier()
    {
        var accessor = new ContextAccessorStub
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(Authenticated("engineer-1")) }
        };
        var user = new HttpCurrentUser(accessor);
        Assert.Equal("engineer-1", user.UserId);

        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(Authenticated("engineer-2"))
        };

        Assert.Equal("engineer-2", user.UserId);
        accessor.HttpContext = null;
        Assert.Null(user.UserId);
    }

    private static ClaimsIdentity Authenticated(params string[] identifiers) =>
        new(identifiers.Select(identifier => new Claim(ClaimTypes.NameIdentifier, identifier)), "test");

    private static HttpCurrentUser CreateUser(params ClaimsIdentity[] identities) =>
        new(new ContextAccessorStub
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identities) }
        });

    private sealed class ContextAccessorStub : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}
