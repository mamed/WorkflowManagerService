using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Creates a user or a group of the tenant.
/// </summary>
public sealed record CreateAdminSubjectRequest
    : IRequest<CreateAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public SubjectType Kind { get; init; }

    public string DisplayName { get; init; } = string.Empty;

    /// <summary>
    /// The mail of the person, when the administration knows it. A user of the
    /// administration carries it, so the record of the person is not empty.
    /// </summary>
    public string Email { get; init; } = string.Empty;

    public IReadOnlyList<string> Roles { get; init; } = [];

    public IReadOnlyList<string> Members { get; init; } = [];

    /// <summary>
    /// What the group is for, in the words of the administration. A user has no
    /// description: the description belongs to the group.
    /// </summary>
    public string? Description { get; init; }

    public string Action => "Workflow.Admin.Subject.Create";

    public string ResourceType => "AdminSubject";

    public string ResourceId => "subject";

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// The record says what was created and how many roles and members it was given. The
    /// name of the record is not in it: the name is what the caller of the administration
    /// typed, and the trail of the tenant is not a place for the text of a caller.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["kind"] = Kind.ToString(),
            ["roleCount"] = Roles.Count.ToString(CultureInfo.InvariantCulture),
            ["memberCount"] = Members.Count.ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (!SubjectRecord.IsSubjectKind(Kind))
        {
            yield return new ValidationFailure(nameof(Kind), "A record of the administration is a user or a group.");
        }

        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            yield return new ValidationFailure(nameof(DisplayName), "A name is required.");
        }

        if (Kind == SubjectType.Group && Roles.Count > 0)
        {
            yield return new ValidationFailure(nameof(Roles), "A group holds no roles of its own.");
        }

        if (Kind == SubjectType.User && Members.Count > 0)
        {
            yield return new ValidationFailure(nameof(Members), "A user holds no members of its own.");
        }

        if (Kind == SubjectType.User && Description is not null)
        {
            yield return new ValidationFailure(nameof(Description), "A user has no description: the description belongs to the group.");
        }
    }
}

public sealed record CreateAdminSubjectResponse(AdminSubjectView Subject);

public sealed class CreateAdminSubjectHandler(
    IAdminSubjectRepository subjects,
    IAdminRecordRepository records,
    IAdminGrantRepository grants,
    IClock clock)
    : IRequestHandler<CreateAdminSubjectRequest, CreateAdminSubjectResponse>
{
    public async Task<CreateAdminSubjectResponse> HandleAsync(
        CreateAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        if (request.Kind == SubjectType.Group)
        {
            await AdminGrants.EnsureMembersAreUsersAsync(
                subjects,
                request.TenantId,
                request.Members,
                cancellationToken);

            var groupId = Guid.NewGuid().ToString("D");
            var group = Group.Create(
                groupId,
                request.TenantId,
                request.DisplayName,
                description: request.Description);

            await records.SaveGroupAsync(group, cancellationToken);
            await records.ReplaceGroupMembersAsync(
                request.TenantId,
                groupId,
                request.Members,
                now,
                cancellationToken);

            var members = await grants.ListGroupMembersAsync(request.TenantId, [groupId], cancellationToken);

            return new CreateAdminSubjectResponse(AdminSubjectMapper.From(
                group,
                members
                .Select(member => member.UserId)
                .OrderBy(member => member, StringComparer.Ordinal)
                .ToArray()));
        }

        AdminGrants.EnsureRolesAreKnown(request.Roles);

        var userId = Guid.NewGuid().ToString("D");

        // The record of a person the administration creates carries no identity of the
        // provider: the person signs in through the provider, and the provider writes the
        // identity of its own. Until then, this row is the placeholder the administration
        // manages — the roles and the state of the person live here, and the person
        // itself is known by the mail the administration gave.
        // The name of a user is a name and not the id of the record: a name that carries
        // no letter and no digit is no name at all, and the write of it would fail in the
        // database instead of being refused here.
        var username = User.DeriveUsername(request.Email, request.DisplayName);

        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "DisplayName",
                    "The name of the user carries no letter and no digit: give the user a mail or a name."),
            ]);
        }

        var user = User.Create(
            userId,
            externalSubjectId: string.Empty,
            username: username,
            email: request.Email,
            displayName: request.DisplayName,
            tenantId: request.TenantId);

        await records.SaveUserAsync(user, cancellationToken);
        await records.ReplaceUserRolesAsync(
            request.TenantId,
            userId,
            request.Roles,
            now,
            cancellationToken);

        var roles = await subjects.ListUserRolesAsync(request.TenantId, [userId], cancellationToken);

        return new CreateAdminSubjectResponse(AdminSubjectMapper.From(
            user,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
            // The projection of the identity provider knows nothing of the person yet:
            // the units the person manages come with the projection.
            []));
    }
}
