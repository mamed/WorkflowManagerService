using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The kind of a record of the administration: a user or a group.
/// </summary>
public enum AdminSubjectKind
{
    User = 0,
    Group = 1,
}

/// <summary>
/// One record of the administration: a user or a group of the tenant.
/// </summary>
public sealed record AdminSubjectView(
    string Id,
    AdminSubjectKind Kind,
    string DisplayName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Members,
    bool? Enabled);

/// <summary>
/// Lists the users and the groups of the tenant, one page at a time.
/// </summary>
/// <remarks>
/// The list is the administration's: it is a page of the tenant, and a caller may ask for
/// the users only or for the groups only. The tenant is the tenant of the caller, so the
/// list never crosses the boundary of a tenant.
/// </remarks>
public sealed record ListAdminSubjectsRequest
    : IRequest<ListAdminSubjectsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    /// <summary>
    /// The kind the caller asks for; null asks for both, and the two are paged together.
    /// </summary>
    public AdminSubjectKind? Kind { get; init; }

    public string Action => "Workflow.Admin.Subjects.List";

    public string ResourceType => "AdminSubject";

    public string ResourceId => "subjects";

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record ListAdminSubjectsResponse(
    IReadOnlyList<AdminSubjectView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListAdminSubjectsHandler(IUserGroupRepository userGroupRepository)
    : IRequestHandler<ListAdminSubjectsRequest, ListAdminSubjectsResponse>
{
    public async Task<ListAdminSubjectsResponse> HandleAsync(
        ListAdminSubjectsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        if (request.Kind is null)
        {
            // The list of the users and of the groups is **one** list: the two are read,
            // put in one order, and the page is a slice of it. Two lists with two offsets
            // would be a page that is neither the third page of the users nor the third
            // page of the groups, and the count of the total would say something else
            // than the list holds.
            var everyUser = await userGroupRepository.ListUsersAsync(request.TenantId, cancellationToken);
            var everyGroup = await userGroupRepository.ListGroupsAsync(request.TenantId, cancellationToken);

            var subjects = everyUser
                .Select(user => new AdminSubjectView(
                    user.UserId,
                    AdminSubjectKind.User,
                    user.DisplayName,
                    [],
                    [],
                    user.IsActive))
                .Concat(everyGroup
                    .Select(group => new AdminSubjectView(
                        group.GroupId,
                        AdminSubjectKind.Group,
                        group.Name,
                        [],
                        [],
                        null)))
                .OrderBy(subject => subject.Kind)
                .ThenBy(subject => subject.DisplayName, StringComparer.Ordinal)
                .ToArray();

            var window = subjects.Skip(page.Offset).Take(page.PageSize).ToArray();

            return new ListAdminSubjectsResponse(
                await WithTheRolesAndTheMembersAsync(request.TenantId, window, cancellationToken),
                page.PageNumber,
                page.PageSize,
                subjects.Length);
        }

        if (request.Kind == AdminSubjectKind.User)
        {
            var users = await userGroupRepository.ListUsersPageAsync(request.TenantId, page, cancellationToken);

            var window = users
                .Select(user => new AdminSubjectView(
                    user.UserId,
                    AdminSubjectKind.User,
                    user.DisplayName,
                    [],
                    [],
                    user.IsActive))
                .ToArray();

            return new ListAdminSubjectsResponse(
                await WithTheRolesAndTheMembersAsync(request.TenantId, window, cancellationToken),
                page.PageNumber,
                page.PageSize,
                await userGroupRepository.CountUsersAsync(request.TenantId, cancellationToken));
        }

        var groups = await userGroupRepository.ListGroupsPageAsync(request.TenantId, page, cancellationToken);

        var pageOfGroups = groups
            .Select(group => new AdminSubjectView(
                group.GroupId,
                AdminSubjectKind.Group,
                group.Name,
                [],
                [],
                null))
            .ToArray();

        return new ListAdminSubjectsResponse(
            await WithTheRolesAndTheMembersAsync(request.TenantId, pageOfGroups, cancellationToken),
            page.PageNumber,
            page.PageSize,
            await userGroupRepository.CountGroupsAsync(request.TenantId, cancellationToken));
    }

    /// <summary>
    /// The roles of the users and the members of the groups of the page, in two reads
    /// and not in one read per record of the page.
    /// </summary>
    private async Task<IReadOnlyList<AdminSubjectView>> WithTheRolesAndTheMembersAsync(
        string tenantId,
        IReadOnlyList<AdminSubjectView> subjects,
        CancellationToken cancellationToken)
    {
        var userIds = subjects
            .Where(subject => subject.Kind == AdminSubjectKind.User)
            .Select(subject => subject.Id)
            .ToArray();

        var groupIds = subjects
            .Where(subject => subject.Kind == AdminSubjectKind.Group)
            .Select(subject => subject.Id)
            .ToArray();

        var roles = userIds.Length == 0
            ? []
            : await userGroupRepository.ListUserRolesAsync(tenantId, userIds, cancellationToken);

        var members = groupIds.Length == 0
            ? []
            : await userGroupRepository.ListGroupMembersAsync(tenantId, groupIds, cancellationToken);

        return subjects
            .Select(subject => subject.Kind == AdminSubjectKind.User
                ? subject with
                {
                    Roles = roles
                        .Where(role => role.UserId == subject.Id)
                        .Select(role => role.RoleId)
                        .OrderBy(role => role, StringComparer.Ordinal)
                        .ToArray(),
                }
                : subject with
                {
                    Members = members
                        .Where(member => member.GroupId == subject.Id)
                        .Select(member => member.UserId)
                        .OrderBy(member => member, StringComparer.Ordinal)
                        .ToArray(),
                })
            .ToArray();
    }
}

/// <summary>
/// Creates a user or a group of the tenant.
/// </summary>
public sealed record CreateAdminSubjectRequest
    : IRequest<CreateAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public AdminSubjectKind Kind { get; init; }

    public string DisplayName { get; init; } = string.Empty;

    public IReadOnlyList<string> Roles { get; init; } = [];

    public IReadOnlyList<string> Members { get; init; } = [];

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

        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            yield return new ValidationFailure(nameof(DisplayName), "A name is required.");
        }

        if (Kind == AdminSubjectKind.Group && Roles.Count > 0)
        {
            yield return new ValidationFailure(nameof(Roles), "A group holds no roles of its own.");
        }

        if (Kind == AdminSubjectKind.User && Members.Count > 0)
        {
            yield return new ValidationFailure(nameof(Members), "A user holds no members of its own.");
        }
    }
}

public sealed record CreateAdminSubjectResponse(AdminSubjectView Subject);

public sealed class CreateAdminSubjectHandler(
    IUserGroupRepository userGroupRepository,
    IClock clock)
    : IRequestHandler<CreateAdminSubjectRequest, CreateAdminSubjectResponse>
{
    public async Task<CreateAdminSubjectResponse> HandleAsync(
        CreateAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        if (request.Kind == AdminSubjectKind.Group)
        {
            var groupId = Guid.NewGuid().ToString("D");
            var group = Group.Create(groupId, request.TenantId, request.DisplayName);

            await userGroupRepository.SaveGroupAsync(group, cancellationToken);
            await userGroupRepository.ReplaceGroupMembersAsync(
                request.TenantId,
                groupId,
                request.Members,
                now,
                cancellationToken);

            var members = await userGroupRepository.ListGroupMembersAsync(request.TenantId, groupId, cancellationToken);

            return new CreateAdminSubjectResponse(new AdminSubjectView(
                groupId,
                AdminSubjectKind.Group,
                request.DisplayName,
                [],
                members.OrderBy(member => member, StringComparer.Ordinal).ToArray(),
                null));
        }

        var userId = Guid.NewGuid().ToString("D");
        var user = User.Create(
            userId,
            externalSubjectId: string.Empty,
            username: userId,
            email: string.Empty,
            displayName: request.DisplayName,
            tenantId: request.TenantId);

        await userGroupRepository.SaveUserAsync(user, cancellationToken);
        await userGroupRepository.ReplaceUserRolesAsync(
            request.TenantId,
            userId,
            request.Roles,
            now,
            cancellationToken);

        var roles = await userGroupRepository.ListUserRolesAsync(request.TenantId, userId, cancellationToken);

        return new CreateAdminSubjectResponse(new AdminSubjectView(
            userId,
            AdminSubjectKind.User,
            request.DisplayName,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
            [],
            true));
    }
}

/// <summary>
/// Reads one user or one group of the tenant.
/// </summary>
public sealed record GetAdminSubjectRequest
    : IRequest<GetAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public AdminSubjectKind? Kind { get; init; }

    public string Action => "Workflow.Admin.Subject.Read";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }
    }
}

public sealed record GetAdminSubjectResponse(AdminSubjectView Subject);

public sealed class GetAdminSubjectHandler(IUserGroupRepository userGroupRepository)
    : IRequestHandler<GetAdminSubjectRequest, GetAdminSubjectResponse>
{
    public async Task<GetAdminSubjectResponse> HandleAsync(
        GetAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var subject = await AdminSubjects.ReadAsync(
            userGroupRepository,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        return new GetAdminSubjectResponse(subject);
    }
}

/// <summary>
/// Reads a record of the administration, whatever kind it is.
/// </summary>
/// <remarks>
/// The id of a record carries its kind, so the two namespaces are apart by construction
/// and a record of one kind never hides a record of the other. An id that carries no
/// prefix is the id of a user the identity provider synced, and a group is never
/// addressed by such an id.
/// </remarks>
internal static class AdminSubjects
{
    /// <summary>
    /// The record the id names, and the kind it is.
    /// </summary>
    public static async Task<AdminSubjectView> ReadAsync(
        IUserGroupRepository repository,
        string tenantId,
        string subjectId,
        AdminSubjectKind? kind,
        CancellationToken cancellationToken)
    {
        // The kind the caller names is the kind that is read: a record of one kind never
        // hides a record of the other.
        if (kind == AdminSubjectKind.Group)
        {
            return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
        }

        if (kind == AdminSubjectKind.User)
        {
            return await ReadUserAsync(repository, tenantId, subjectId, cancellationToken);
        }

        // The caller named no kind: the user is looked for first, and the group is the
        // one that is left.
        var user = await repository.GetUserAsync(tenantId, subjectId, cancellationToken);

        if (user is not null)
        {
            var roles = await repository.ListUserRolesAsync(tenantId, subjectId, cancellationToken);

            return new AdminSubjectView(
                user.UserId,
                AdminSubjectKind.User,
                user.DisplayName,
                roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
                [],
                user.IsActive);
        }

        return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
    }

    /// <summary>
    /// The user the id names, with its roles.
    /// </summary>
    public static async Task<AdminSubjectView> ReadUserAsync(
        IUserGroupRepository repository,
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await repository.GetUserAsync(tenantId, userId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{userId}' does not exist.");

        var roles = await repository.ListUserRolesAsync(tenantId, userId, cancellationToken);

        return new AdminSubjectView(
            user.UserId,
            AdminSubjectKind.User,
            user.DisplayName,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
            [],
            user.IsActive);
    }

    /// <summary>
    /// The group the id names, with its members.
    /// </summary>
    public static async Task<AdminSubjectView> ReadGroupAsync(
        IUserGroupRepository repository,
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var group = await repository.GetGroupAsync(tenantId, groupId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{groupId}' does not exist.");

        var members = await repository.ListGroupMembersAsync(tenantId, groupId, cancellationToken);

        return new AdminSubjectView(
            group.GroupId,
            AdminSubjectKind.Group,
            group.Name,
            [],
            members.OrderBy(member => member, StringComparer.Ordinal).ToArray(),
            null);
    }
}

/// <summary>
/// Changes the roles, the members or the state of a user or a group of the tenant.
/// </summary>
/// <remarks>
/// The change is the whole truth of the record: the roles that are not sent are taken
/// away, and the ones that are sent are written. A field that is not sent at all leaves
/// the record as it was.
/// </remarks>
public sealed record UpdateAdminSubjectRequest
    : IRequest<UpdateAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public AdminSubjectKind? Kind { get; init; }

    /// <summary>The roles of a user; null leaves them as they are.</summary>
    public IReadOnlyList<string>? Roles { get; init; }

    /// <summary>The members of a group; null leaves them as they are.</summary>
    public IReadOnlyList<string>? Members { get; init; }

    /// <summary>Whether a user is enabled; null leaves it as it was.</summary>
    public bool? Enabled { get; init; }

    public string Action => "Workflow.Admin.Subject.Update";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rolesChanged"] = (Roles is null ? "no" : "yes"),
            ["membersChanged"] = (Members is null ? "no" : "yes"),
            ["enabledChanged"] = (Enabled is null ? "no" : "yes"),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }
    }
}

public sealed record UpdateAdminSubjectResponse(AdminSubjectView Subject);

public sealed class UpdateAdminSubjectHandler(
    IUserGroupRepository userGroupRepository,
    IClock clock)
    : IRequestHandler<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>
{
    public async Task<UpdateAdminSubjectResponse> HandleAsync(
        UpdateAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var subject = await AdminSubjects.ReadAsync(
            userGroupRepository,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        if (subject.Kind == AdminSubjectKind.User)
        {
            if (request.Members is not null)
            {
                // A user holds no members of its own: the members are the ones of a
                // group. The write is refused, and the record of the refusal says why —
                // a record that says a change that did not happen is a record that lies.
                throw new ValidationException(
                [
                    new ValidationFailure(nameof(request.Members), "A user holds no members of its own."),
                ]);
            }

            if (request.Roles is not null)
            {
                await userGroupRepository.ReplaceUserRolesAsync(
                    request.TenantId,
                    request.SubjectId,
                    request.Roles,
                    now,
                    cancellationToken);
            }

            if (request.Enabled is { } enabled)
            {
                await userGroupRepository.SetUserEnabledAsync(
                    request.TenantId,
                    request.SubjectId,
                    enabled,
                    cancellationToken);
            }

            var roles = await userGroupRepository.ListUserRolesAsync(
                request.TenantId,
                request.SubjectId,
                cancellationToken);

            return new UpdateAdminSubjectResponse(subject with
            {
                Roles = roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
                Enabled = request.Enabled ?? subject.Enabled,
            });
        }

        if (request.Roles is not null || request.Enabled is not null)
        {
            // A group holds no roles of its own and it is never disabled: it is removed
            // instead. The write is refused, and the record of the refusal says why.
            throw new ValidationException(
            [
                new ValidationFailure(
                    request.Roles is not null ? nameof(request.Roles) : nameof(request.Enabled),
                    "A group holds no roles of its own and it is never disabled."),
            ]);
        }

        if (request.Members is not null)
        {
            await userGroupRepository.ReplaceGroupMembersAsync(
                request.TenantId,
                request.SubjectId,
                request.Members,
                now,
                cancellationToken);
        }

        var members = await userGroupRepository.ListGroupMembersAsync(
            request.TenantId,
            request.SubjectId,
            cancellationToken);

        return new UpdateAdminSubjectResponse(subject with
        {
            Members = members.OrderBy(member => member, StringComparer.Ordinal).ToArray(),
        });
    }
}

/// <summary>
/// Disables a user or removes a group of the tenant.
/// </summary>
/// <remarks>
/// A user is disabled and not deleted: the trail of the tenant names the user, and a
/// deleted user would leave a hole in it. A group is removed, because a group of nobody
/// is not a group.
/// </remarks>
public sealed record DeleteAdminSubjectRequest
    : IRequest<DeleteAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public AdminSubjectKind? Kind { get; init; }

    public string Action => "Workflow.Admin.Subject.Delete";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["subjectId"] = SubjectId,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }
    }
}

public sealed record DeleteAdminSubjectResponse(string SubjectId, bool Disabled);

public sealed class DeleteAdminSubjectHandler(IUserGroupRepository userGroupRepository)
    : IRequestHandler<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>
{
    public async Task<DeleteAdminSubjectResponse> HandleAsync(
        DeleteAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var subject = await AdminSubjects.ReadAsync(
            userGroupRepository,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        if (subject.Kind == AdminSubjectKind.User)
        {
            await userGroupRepository.SetUserEnabledAsync(
                request.TenantId,
                request.SubjectId,
                false,
                cancellationToken);

            return new DeleteAdminSubjectResponse(request.SubjectId, true);
        }

        await userGroupRepository.RemoveGroupAsync(
            request.TenantId,
            request.SubjectId,
            cancellationToken);

        return new DeleteAdminSubjectResponse(request.SubjectId, false);
    }
}
