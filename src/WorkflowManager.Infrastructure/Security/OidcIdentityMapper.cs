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

    /// <summary>The claim that carries the groups the user belongs to, in the singular form.</summary>
    public const string GroupClaim = "group";

    /// <summary>
    /// The claim the bearer of the token renames the group claim into. The map of the
    /// inbound claims of the bearer sends <c>group</c> here.
    /// </summary>
    public const string GroupClaimType = "http://schemas.xmlsoap.org/claims/Group";

    /// <summary>The claim that carries the roles the user holds.</summary>
    public const string RolesClaim = "roles";

    /// <summary>The claim that carries the roles the user holds, in the singular form.</summary>
    public const string RoleClaim = "role";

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
            email: FirstValueOf(principal, EmailClaim, ClaimTypes.Email) ?? string.Empty,
            displayName: FirstValueOf(principal, NameClaim, ClaimTypes.Name) ?? subject,
            tenantId: tenantId);
    }

    /// <summary>
    /// The groups the token says the user belongs to.
    /// </summary>
    public IReadOnlyList<string> MapGroupIds(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        return ValuesOf(principal, GroupsClaim, GroupClaim, GroupClaimType);
    }

    /// <summary>
    /// The roles the token says the user holds.
    /// </summary>
    public IReadOnlyList<string> MapRoleIds(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        return ValuesOf(principal, RolesClaim, RoleClaim, ClaimTypes.Role);
    }

    /// <summary>
    /// The value of the first of the claims that carries one.
    /// </summary>
    /// <remarks>
    /// A provider writes a claim under a name of its own, and the bearer of the token may
    /// rename it: <c>email</c> arrives as the claim of the email address, <c>roles</c> as
    /// the claim of the role. A reader that knows one name only reads nothing at all.
    /// </remarks>
    private static string? FirstValueOf(ClaimsPrincipal principal, params string[] claimTypes)
    {
        foreach (var claimType in claimTypes)
        {
            var value = principal.FindFirst(claimType)?.Value;

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>
    /// The values of the claims of the given types, without a duplicate.
    /// </summary>
    private static IReadOnlyList<string> ValuesOf(ClaimsPrincipal principal, params string[] claimTypes)
    {
        var values = new List<string>();

        foreach (var claimType in claimTypes)
        {
            values.AddRange(principal.FindAll(claimType).Select(claim => claim.Value));
        }

        return values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}
