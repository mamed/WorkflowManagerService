using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;

namespace WorkflowManager.UI.Web.Services;

/// <summary>
/// Puts the bearer token of the caller on every request to the platform. The token comes
/// from the session of the signed-in user.
/// </summary>
public sealed class BearerTokenHandler(IHttpContextAccessor httpContextAccessor, IConfiguration configuration)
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

    private string? ReadToken()
    {
        // A development token makes the portal usable without an identity provider; it is
        // only ever set in the local configuration.
        var developmentToken = configuration["Authentication:DevelopmentToken"];
        if (!string.IsNullOrWhiteSpace(developmentToken))
        {
            return developmentToken;
        }

        var user = httpContextAccessor.HttpContext?.User;

        return user?.FindFirst(AccessTokenClaim)?.Value
            ?? user?.FindFirst("token")?.Value;
    }
}
