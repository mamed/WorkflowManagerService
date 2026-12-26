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
    bool Enabled);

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
        var items = new List<AdminSubjectView>();

        if (request.Kind is null or AdminSubjectKind.User)
        {
            var users = await userGroupRepository.ListUsersPageAsync(request.TenantId, page, cancellationToken);

            foreach (var user in users)
            {
                var roles = await userGroupRepository.ListUserRolesAsync(request.TenantId, user.UserId, cancellationToken);

                items.Add(new AdminSubjectView(
                    user.UserId,
                    AdminSubjectKind.User,
                    user.DisplayName,
                    roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
                    [],
                    user.IsActive));
            }
        }

        if (request.Kind is null or AdminSubjectKind.Group)
        {
            var groups = await userGroupRepository.ListGroupsPageAsync(request.TenantId, page, cancellationToken);

            foreach (var group in groups)
            {
                var members = await userGroupRepository.ListGroupMembersAsync(request.TenantId, group.GroupId, cancellationToken);

                items.Add(new AdminSubjectView(
                    group.GroupId,
                    AdminSubjectKind.Group,
                    group.Name,
                    [],
                    members.OrderBy(member => member, StringComparer.Ordinal).ToArray(),
                    true));
            }
        }

        // The count is the count of the records that were asked for: a caller that asks
        // for the users only is told about the users, and a caller that asks for both is
        // told about both.
        var total = 0;

        if (request.Kind is null or AdminSubjectKind.User)
        {
            total += await userGroupRepository.CountUsersAsync(request.TenantId, cancellationToken);
        }

        if (request.Kind is null or AdminSubjectKind.Group)
        {
            total += await userGroupRepository.CountGroupsAsync(request.TenantId, cancellationToken);
        }

        return new ListAdminSubjectsResponse(items, page.PageNumber, page.PageSize, total);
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
            var groupId = Guid.NewGuid().ToString("N");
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
                true));
        }

        var userId = Guid.NewGuid().ToString("N");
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
        var user = await userGroupRepository.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken);

        if (user is not null)
        {
            var roles = await userGroupRepository.ListUserRolesAsync(request.TenantId, request.SubjectId, cancellationToken);

            return new GetAdminSubjectResponse(new AdminSubjectView(
                user.UserId,
                AdminSubjectKind.User,
                user.DisplayName,
                roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
                [],
                user.IsActive));
        }

        var group = await userGroupRepository.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken);

        if (group is null)
        {
            throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");
        }

        var members = await userGroupRepository.ListGroupMembersAsync(request.TenantId, group.GroupId, cancellationToken);

        return new GetAdminSubjectResponse(new AdminSubjectView(
            group.GroupId,
            AdminSubjectKind.Group,
            group.Name,
            [],
            members.OrderBy(member => member, StringComparer.Ordinal).ToArray(),
            true));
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
        var user = await userGroupRepository.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken);

        if (user is not null)
        {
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

            var roles = await userGroupRepository.ListUserRolesAsync(request.TenantId, request.SubjectId, cancellationToken);

            return new UpdateAdminSubjectResponse(new AdminSubjectView(
                request.SubjectId,
                AdminSubjectKind.User,
                user.DisplayName,
                roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
                [],
                request.Enabled ?? user.IsActive));
        }

        var group = await userGroupRepository.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        if (request.Members is not null)
        {
            await userGroupRepository.ReplaceGroupMembersAsync(
                request.TenantId,
                request.SubjectId,
                request.Members,
                now,
                cancellationToken);
        }

        var members = await userGroupRepository.ListGroupMembersAsync(request.TenantId, request.SubjectId, cancellationToken);

        return new UpdateAdminSubjectResponse(new AdminSubjectView(
            group.GroupId,
            AdminSubjectKind.Group,
            group.Name,
            [],
            members.OrderBy(member => member, StringComparer.Ordinal).ToArray(),
            true));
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
        var user = await userGroupRepository.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken);

        if (user is not null)
        {
            await userGroupRepository.SetUserEnabledAsync(request.TenantId, request.SubjectId, false, cancellationToken);

            return new DeleteAdminSubjectResponse(request.SubjectId, true);
        }

        var group = await userGroupRepository.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        await userGroupRepository.RemoveGroupAsync(request.TenantId, group.GroupId, cancellationToken);

        return new DeleteAdminSubjectResponse(request.SubjectId, false);
    }
}
