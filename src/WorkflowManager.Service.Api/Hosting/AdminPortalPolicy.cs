using System.Security.Claims;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Service.Api.Hosting;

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
    /// The roles of the administration. They are the four names of the baseline (D13),
    /// and the two names the platform uses itself.
    /// </summary>
    public static IReadOnlyList<string> RoleNames { get; } =
    [
        "Administrator",
        "PlatformOperator",
        "workflow.admin",
        "workflow.platform.admin",
        Client.Contracts.Security.Roles.Administrator,
        Client.Contracts.Security.Roles.PlatformOperator,
    ];

    public static bool IsSatisfiedBy(ClaimsPrincipal? user)
    {
        if (user is null)
        {
            return false;
        }

        return RoleNames.Any(role =>
            TokenClaims.HasRole(user, role) || TokenClaims.HasScope(user, role));
    }
}
