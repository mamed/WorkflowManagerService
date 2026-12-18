using System.Security.Claims;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// Reads the claims of a token in the forms an identity provider writes them.
/// </summary>
/// <remarks>
/// The roles of a caller arrive as the claim <c>role</c>, as the claim <c>roles</c> or as
/// the scope claim, and the scope claim carries several scopes separated by spaces. A
/// reader that knows one form only refuses a caller that the provider did grant the
/// privilege to.
/// </remarks>
public static class TokenClaims
{
    private const string RoleClaim = "role";

    private const string RolesClaim = "roles";

    private const string ScopeClaim = "scope";

    /// <summary>
    /// Whether the caller holds the role, in any of the forms it can arrive in.
    /// </summary>
    public static bool HasRole(ClaimsPrincipal? user, string role)
    {
        if (user is null || string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        if (user.IsInRole(role)
            || user.FindAll(ClaimTypes.Role).Any(claim => string.Equals(claim.Value, role, StringComparison.Ordinal))
            || user.FindAll(RoleClaim).Any(claim => string.Equals(claim.Value, role, StringComparison.Ordinal)))
        {
            return true;
        }

        return user.FindAll(RolesClaim).Any(claim => claim.Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Contains(role, StringComparer.Ordinal));
    }

    /// <summary>
    /// Whether the caller holds the scope, in any of the forms it can arrive in. The scope
    /// claim carries several scopes separated by spaces.
    /// </summary>
    public static bool HasScope(ClaimsPrincipal? user, string scope)
    {
        if (user is null || string.IsNullOrWhiteSpace(scope))
        {
            return false;
        }

        return user.FindAll(ScopeClaim).Any(claim => claim.Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(scope, StringComparer.Ordinal));
    }
}
