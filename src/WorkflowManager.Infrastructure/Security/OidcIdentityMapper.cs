using System.Security.Claims;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Infrastructure.Security;

/// <summary>
/// Maps the claims of a validated OIDC token onto the platform's identity records.
/// </summary>
public sealed class OidcIdentityMapper
{
    /// <summary>The claim that carries the user's stable identifier in the provider.</summary>
    public const string SubjectClaim = "sub";

    /// <summary>The claim that carries the user's login name.</summary>
    public const string UserNameClaim = "preferred_username";

    /// <summary>The claim that carries the user's display name.</summary>
    public const string NameClaim = "name";

    /// <summary>The claim that carries the user's email address.</summary>
    public const string EmailClaim = "email";

    /// <summary>The claim that carries the groups the user belongs to.</summary>
    public const string GroupsClaim = "groups";

    /// <summary>The claim that carries the roles the user holds.</summary>
    public const string RolesClaim = "roles";

    /// <summary>
    /// Builds the platform user of a token. The external subject id is the provider's
    /// subject claim, so the same user keeps its identity across providers.
    /// </summary>
    public User MapUser(ClaimsPrincipal principal, string tenantId)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        var subject = principal.FindFirst(SubjectClaim)?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? string.Empty;

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new UnauthorizedAccessException(
                $"The token carries no '{SubjectClaim}' claim, so the user cannot be identified.");
        }

        return User.Create(
            userId: subject,
            externalSubjectId: subject,
            username: principal.FindFirst(UserNameClaim)?.Value ?? principal.Identity?.Name ?? subject,
            email: principal.FindFirst(EmailClaim)?.Value ?? string.Empty,
            displayName: principal.FindFirst(NameClaim)?.Value ?? subject,
            tenantId: tenantId);
    }

    /// <summary>
    /// The groups the token says the user belongs to.
    /// </summary>
    public IReadOnlyList<string> MapGroupIds(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        return principal.FindAll(GroupsClaim)
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// The roles the token says the user holds.
    /// </summary>
    public IReadOnlyList<string> MapRoleIds(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        return principal.FindAll(RolesClaim)
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}
