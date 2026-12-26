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
    /// The roles of the administration. They are the four names of the baseline (D13)
    /// and the two names the platform uses itself, and every one of them lives in the
    /// domain: a name that is written here and nowhere else drifts from the name the
    /// evaluation knows.
    /// </summary>
    public static IReadOnlyList<string> RoleNames { get; } =
        RoleName.Names.OrderBy(name => name, StringComparer.Ordinal).ToArray();

    /// <summary>
    /// The scopes that open the door. A scope is not a role: it is not grantable, and it
    /// is checked for what it is.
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
