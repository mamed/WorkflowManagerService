using System.Security.Claims;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The privilege that opens the administration of a tenant: the routes of the users, the
/// groups, the permissions and the settings.
/// </summary>
/// <remarks>
/// The service principal of the backend-for-frontend carries none of these roles, so the
/// backend-for-frontend reaches the administration only in the name of a caller whose
/// token carries one of them (D13). The role is read in every form it can arrive in — a
/// role claim, a list of roles, a scope — because the name of the claim that carries it
/// is owed by the owner of the identity provider.
/// </remarks>
public static class AdminPortalPolicy
{
    /// <summary>The name of the policy.</summary>
    public const string Name = "WorkflowAdminPortal";

    /// <summary>
    /// The roles of the administration. They are the two roles the domain names —
    /// <see cref="RoleName.Administrator"/> and <see cref="RoleName.PlatformOperator"/> —
    /// and the two names the frozen baseline names (D13) that resolve to them
    /// (<c>Administrator</c> and <c>PlatformOperator</c>). The list is exactly
    /// <see cref="RoleName.Names"/>: a name that is written here and nowhere else drifts
    /// from the name the evaluation knows, and the evaluation reads the catalogue of the
    /// domain and not a list of its own.
    /// </summary>
    public static IReadOnlyList<string> RoleNames { get; } =
        RoleName.Names.OrderBy(name => name, StringComparer.Ordinal).ToArray();

    /// <summary>
    /// The scopes that open the door. A scope is not a role: it is not grantable, and it
    /// is checked for what it is. The list is exactly the two scopes the domain names —
    /// <see cref="AdminScope.Administration"/> and <see cref="AdminScope.Deployment"/> —
    /// and the domain holds them in <see cref="AdminScope.All"/>.
    /// </summary>
    public static IReadOnlyList<string> ScopeNames { get; } =
        AdminScope.All.OrderBy(scope => scope, StringComparer.Ordinal).ToArray();

    public static bool IsSatisfiedBy(ClaimsPrincipal? user)
    {
        if (user is null)
        {
            return false;
        }

        // The role opens the door...
        if (RoleNames.Any(role => TokenClaims.HasRole(user, role)))
        {
            return true;
        }

        // ...and the scope opens it too.
        return ScopeNames.Any(scope => TokenClaims.HasScope(user, scope));
    }
}
