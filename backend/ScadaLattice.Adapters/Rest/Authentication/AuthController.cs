using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Authentication;

namespace ScadaLattice.Adapters.Rest.Authentication;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly LoginHandler _login;

    public AuthController(LoginHandler login)
    {
        _login = login ?? throw new ArgumentNullException(nameof(login));
    }

    /// <summary>Checks a user id and password and returns an access token.</summary>
    /// <remarks>An unknown account and a wrong password return the same 401 response.</remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<LoginResponse>> LoginAsync(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _login.HandleAsync(new LoginCommand(request.UserId, request.Password), cancellationToken);

        // A token must not be kept by browser or proxy caches.
        Response.Headers.CacheControl = "no-store";
        return Ok(new LoginResponse("Bearer", result.AccessToken, result.ExpiresAt, result.UserId));
    }
}
