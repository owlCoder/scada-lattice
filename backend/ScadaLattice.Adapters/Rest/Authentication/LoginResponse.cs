namespace ScadaLattice.Adapters.Rest.Authentication;

/// <summary>
/// Successful login. Send the token as "Authorization: Bearer {accessToken}" on later requests.
/// The response carries no role: roles are per project.
/// </summary>
public sealed record LoginResponse(string TokenType, string AccessToken, DateTimeOffset ExpiresAt, string UserId);
