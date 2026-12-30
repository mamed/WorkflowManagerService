using System.Security.Claims;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Security;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The claims of the token that say who the caller is.
/// </summary>
/// <remarks>
/// The hub reads the claims of its connection and the requests read them of their own
/// request, so both have to agree on where the tenant and the user are written.
///
/// A claim that the token does not carry stays <c>null</c>: the endpoints refuse a caller
/// without a tenant, and an empty string would slip past that refusal.
/// </remarks>
public static class ActorClaims
{
    /// <summary>The claim that carries the tenant of the caller.</summary>
    public const string Tenant = "tenant_id";

    /// <summary>The claim that carries the tenant of the caller, in the OIDC form.</summary>
    public const string TenantFallback = "tid";

    /// <summary>
    /// The tenant of the caller, or <c>null</c> when the token carries none. It comes
    /// from the token and never from the request body: a client cannot ask for another
    /// tenant's data.
    /// </summary>
    /// <remarks>
    /// The tenant of the jobs of the platform is reserved: no caller holds it, and a
    /// token that claims it is a token that says nothing about a tenant of the
    /// platform. It is read as a caller without a tenant, and it is refused like one.
    /// </remarks>
    public static string? TenantOf(ClaimsPrincipal? user)
    {
        var tenant = user?.FindFirst(Tenant)?.Value
            ?? user?.FindFirst(TenantFallback)?.Value;

        if (tenant is not null &&
            string.Equals(tenant, BackgroundJobTenants.Platform, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return tenant;
    }

    /// <summary>
    /// The user of the caller, or <c>null</c> when the token carries none.
    /// </summary>
    public static string? UserOf(ClaimsPrincipal? user) =>
        user?.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? user?.FindFirst(OidcIdentityMapper.SubjectClaim)?.Value;

    /// <summary>
    /// Whether the token carries a tenant claim, read as it is written. The tenant of the
    /// platform is a claim that is present: it is read as a caller without a tenant by
    /// <see cref="TenantOf"/>, and it is refused where the tenant of a caller is resolved.
    /// This helper answers the narrower question - does the token say which tenant it is
    /// for at all - so a token that carries no tenant claim can be told apart from one
    /// that claims the tenant of the platform.
    /// </summary>
    public static bool HasTenantClaim(ClaimsPrincipal? user) =>
        user?.FindFirst(Tenant) is not null || user?.FindFirst(TenantFallback) is not null;
}
