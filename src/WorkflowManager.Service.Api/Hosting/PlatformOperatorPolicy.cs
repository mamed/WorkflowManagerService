using System.Security.Claims;
using WorkflowManager.Client.Contracts.Security;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The privilege that guards the scheduler dashboard: a privilege of the platform and not
/// of a tenant.
/// </summary>
/// <remarks>
/// The dashboard shows the jobs of every tenant, so the administrator of a tenant may not
/// see it. The privilege is granted by the role of the platform operator or by the scope
/// that the identity provider writes for it.
/// </remarks>
public static class PlatformOperatorPolicy
{
    /// <summary>The name of the policy.</summary>
    public const string Name = "WorkflowPlatformOperator";

    /// <summary>The scope that grants the privilege.</summary>
    public const string Scope = "workflow.platform.admin";

    public static bool IsSatisfiedBy(ClaimsPrincipal? user) =>
        TokenClaims.HasRole(user, Roles.PlatformOperator)
        || TokenClaims.HasScope(user, Scope);
}
