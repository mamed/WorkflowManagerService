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
    /// The claim that carries the organisational unit the user belongs to.
    /// </summary>
    /// <remarks>
    /// The projection of the directory is built from what the identity provider tells
    /// about a person, and this is the claim that carries the unit. A token without it
    /// leaves the person in the directory without a unit: the projection is filled in as
    /// far as the provider fills it in.
    /// </remarks>
    public const string OrgUnitIdClaim = "org_unit_id";

    /// <summary>The claim that carries the name of that unit.</summary>
    public const string OrgUnitNameClaim = "org_unit_name";

    /// <summary>The claim that carries the Arabic name of that unit.</summary>
    public const string OrgUnitNameArClaim = "org_unit_name_ar";

    /// <summary>The claim that carries the unit that the unit of the user reports to.</summary>
    public const string ParentOrgUnitIdClaim = "parent_org_unit_id";

    /// <summary>The claim that carries the manager of the user.</summary>
    public const string ManagerOfClaim = "manager_of";

    /// <summary>The claim that carries the job title of the user.</summary>
    public const string JobTitleClaim = "job_title";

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
    /// The organisational unit the token says the user belongs to.
    /// </summary>
    /// <remarks>
    /// A claim that does not hold a unit is no unit: the projection of the directory is
    /// filled in as far as the provider fills it in, and a person without a unit is a
    /// person the platform does not know the unit of.
    /// </remarks>
    public Guid? MapOrgUnitId(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        var value = FirstValueOf(principal, OrgUnitIdClaim);

        return Guid.TryParse(value, out var orgUnitId) ? orgUnitId : null;
    }

    /// <summary>The unit the unit of the user reports to, when the token says it.</summary>
    public Guid? MapParentOrgUnitId(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        var value = FirstValueOf(principal, ParentOrgUnitIdClaim);

        return Guid.TryParse(value, out var parentId) ? parentId : null;
    }

    /// <summary>The name of the unit of the user, when the token says it.</summary>
    public string? MapOrgUnitName(ClaimsPrincipal principal) =>
        FirstValueOf(principal, OrgUnitNameClaim);

    /// <summary>The Arabic name of the unit of the user, when the token says it.</summary>
    public string? MapOrgUnitNameAr(ClaimsPrincipal principal) =>
        FirstValueOf(principal, OrgUnitNameArClaim);

    /// <summary>
    /// The manager of the user, when the token says it.
    /// </summary>
    /// <remarks>
    /// The manager is optional. Its absence is the fact that blocks the operation that
    /// sends a correspondence to the manager of its recipient, and it is not a fault of
    /// the token.
    /// </remarks>
    public string? MapManagerOf(ClaimsPrincipal principal) =>
        FirstValueOf(principal, ManagerOfClaim);

    /// <summary>The job title of the user, when the token says it.</summary>
    public string? MapJobTitle(ClaimsPrincipal principal) =>
        FirstValueOf(principal, JobTitleClaim);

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
