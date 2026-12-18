using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;

namespace WorkflowManager.UI.Web.Services;

/// <summary>
/// Puts the bearer token of the caller on every request to the platform. The token comes
/// from the session of the signed-in user.
/// </summary>
public sealed class BearerTokenHandler(
    CircuitTokenProvider tokenProvider,
    IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration,
    IHostEnvironment environment)
    : DelegatingHandler
{
    /// <summary>
    /// The claim the access token is read from.
    /// </summary>
    public const string AccessTokenClaim = "access_token";

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = ReadToken();

        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// The token of the caller: the one of the signed-in user first, and the development
    /// token only when the portal runs in development.
    /// </summary>
    /// <remarks>
    /// The credentials of the user come first: a development token must never take the
    /// place of the token of the person who is signed in, and outside development it is
    /// not a credential at all.
    /// </remarks>
    private string? ReadToken()
    {
        var circuitToken = tokenProvider.AccessToken;

        if (!string.IsNullOrWhiteSpace(circuitToken))
        {
            return circuitToken;
        }

        // The claims of the request, for the calls that are made outside a circuit.
        var user = httpContextAccessor.HttpContext?.User;

        var claimToken = user?.FindFirst(AccessTokenClaim)?.Value
            ?? user?.FindFirst("token")?.Value;

        if (!string.IsNullOrWhiteSpace(claimToken))
        {
            return claimToken;
        }

        // A development token makes the portal usable without an identity provider; it is
        // only ever set in the local configuration, and it is only ever used there.
        if (!environment.IsDevelopment())
        {
            return null;
        }

        var developmentToken = configuration["Authentication:DevelopmentToken"];

        return string.IsNullOrWhiteSpace(developmentToken) ? null : developmentToken;
    }
}
