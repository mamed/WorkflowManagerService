using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.ReferenceNumbers;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// A clock that does not move. Tests must never depend on wall-clock time.
/// </summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; set; }
}

/// <summary>
/// The lease of the single active dispatcher, kept in memory. The tests of the
/// Application layer run on one worker, so the lease is always free: the round takes it
/// and the dispatch is not contended. The behaviour of the lease itself - the expiry, the
/// heartbeat, the failover - is proved against the real database in the tests of the
/// Infrastructure layer.
/// </summary>
public sealed class FakeDispatcherLease : IDispatcherLease
{
    /// <inheritdoc />
    public Task<bool> TryAcquireAsync(
        string leaseKey,
        string holder,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        Task.FromResult(true);

    /// <inheritdoc />
    public Task<bool> RenewAsync(
        string leaseKey,
        string holder,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        Task.FromResult(true);

    /// <inheritdoc />
    public Task ReleaseAsync(
        string leaseKey,
        string holder,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

public sealed class FakeWorkflowRepository : IWorkflowRepository
{
    public Dictionary<Guid, WorkflowDefinition> Definitions { get; } = [];

    public Dictionary<Guid, WorkflowInstance> Instances { get; } = [];

    public Task<WorkflowDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken cancellationToken) =>
        Task.FromResult(Definitions.GetValueOrDefault(definitionId));

    public Task<WorkflowDefinition?> GetLatestDefinitionByKeyAsync(
        string key,
        string tenantId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Definitions.Values
            .Where(definition =>
                string.Equals(definition.Key, key, StringComparison.Ordinal) &&
                string.Equals(definition.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(definition => definition.Version)
            .FirstOrDefault());

    public Task<IReadOnlyList<WorkflowInstance>> ListOverdueAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        LastBatchSize = batchSize;

        return Task.FromResult<IReadOnlyList<WorkflowInstance>>(Instances.Values
            .Where(instance =>
                instance.DueAtUtc is { } due
                && due <= now
                && instance.OverdueReportedAtUtc is null)
            .OrderBy(instance => instance.DueAtUtc)
            .Take(batchSize)
            .ToArray());
    }

    public Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        DefinitionPages.Add(page);

        return Task.FromResult<IReadOnlyList<WorkflowDefinition>>(Definitions.Values
            .Where(definition => string.Equals(definition.TenantId, tenantId, StringComparison.Ordinal))
            .OrderBy(definition => definition.Key, StringComparer.Ordinal)
            .ThenBy(definition => definition.Version)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());
    }

    /// <summary>
    /// The pages the caller asked for, so a test can see that the page was carried to the
    /// store and not cut afterwards.
    /// </summary>
    public List<PageRequest> DefinitionPages { get; } = [];

    public Task<int> CountDefinitionsAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(Definitions.Values
            .Count(definition => string.Equals(definition.TenantId, tenantId, StringComparison.Ordinal)));

    public Task SaveDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken)
    {
        Definitions[definition.Id] = definition;
        return Task.CompletedTask;
    }

    /// <summary>
    /// The failure the write of an instance reports: a request whose row could not be
    /// written, so the request does not go through.
    /// </summary>
    public Exception? SaveFailure { get; set; }

    public Task<WorkflowInstance?> GetInstanceAsync(Guid instanceId, CancellationToken cancellationToken) =>
        Task.FromResult(Instances.GetValueOrDefault(instanceId));

    public Task<IReadOnlyList<WorkflowInstance>> ListInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WorkflowInstance>>(Instances.Values
            .Where(instance =>
                string.Equals(instance.CorrelationId, correlationId, StringComparison.Ordinal) &&
                string.Equals(instance.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(instance => instance.CreatedAtUtc)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());

    public Task<int> CountInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Instances.Values
            .Count(instance =>
                string.Equals(instance.CorrelationId, correlationId, StringComparison.Ordinal) &&
                string.Equals(instance.TenantId, tenantId, StringComparison.Ordinal)));

    public Task<IReadOnlyList<WorkflowInstance>> ListInstancesByTenantAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WorkflowInstance>>(Instances.Values
            .Where(instance => string.Equals(instance.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(instance => instance.CreatedAtUtc)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());

    public Task<int> CountInstancesByTenantAsync(
        string tenantId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Instances.Values
            .Count(instance => string.Equals(instance.TenantId, tenantId, StringComparison.Ordinal)));

    /// <summary>
    /// The failure the write of one instance reports. The instances behind it are written
    /// all the same.
    /// </summary>
    public Dictionary<Guid, Exception> SaveFailures { get; } = [];

    /// <summary>The batch size the last list of the overdue workflows was read with.</summary>
    public int LastBatchSize { get; private set; }

    public Task SaveInstanceAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        if (SaveFailures.TryGetValue(instance.Id, out var failure))
        {
            throw failure;
        }

        Instances[instance.Id] = instance;
        return Task.CompletedTask;
    }

    /// <summary>
    /// The workflows whose drive of the engine is still open.
    /// </summary>
    public Task<IReadOnlyList<WorkflowInstance>> ListWithPendingDriveAsync(
        int batchSize,
        CancellationToken cancellationToken)
    {
        PendingDriveBatchSize = batchSize;

        return Task.FromResult<IReadOnlyList<WorkflowInstance>>(Instances.Values
            .Where(instance => instance.PendingDrive is not null)
            .Take(batchSize)
            .ToArray());
    }

    /// <summary>The batch size the last list of the open drives was read with.</summary>
    public int PendingDriveBatchSize { get; private set; }
}

public sealed class FakeCheckpointRepository : ICheckpointRepository
{
    public List<Checkpoint> Checkpoints { get; } = [];

    public Task<Checkpoint?> GetLatestAsync(Guid instanceId, CancellationToken cancellationToken) =>
        Task.FromResult(Checkpoints
            .Where(checkpoint => checkpoint.InstanceId == instanceId)
            .OrderByDescending(checkpoint => checkpoint.Sequence)
            .FirstOrDefault());

    public Task<IReadOnlyList<Checkpoint>> ListAsync(
        Guid instanceId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Checkpoint>>(Checkpoints
            .Where(checkpoint => checkpoint.InstanceId == instanceId)
            .OrderBy(checkpoint => checkpoint.Sequence)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());

    public Task<int> CountAsync(Guid instanceId, CancellationToken cancellationToken) =>
        Task.FromResult(Checkpoints.Count(checkpoint => checkpoint.InstanceId == instanceId));

    public Task AddAsync(Checkpoint checkpoint, CancellationToken cancellationToken)
    {
        Checkpoints.Add(checkpoint);
        return Task.CompletedTask;
    }
}

public sealed class FakeApprovalRepository : IApprovalRepository
{
    public Dictionary<Guid, ApprovalTask> Tasks { get; } = [];

    /// <summary>
    /// The tenant of the instance a gate waits on. A gate carries no tenant of its own,
    /// so the instance carries it - the same way the real repository joins the two.
    /// </summary>
    public Dictionary<Guid, string> InstanceTenants { get; } = [];

    public Task<ApprovalTask?> GetAsync(Guid approvalTaskId, CancellationToken cancellationToken) =>
        Task.FromResult(Tasks.GetValueOrDefault(approvalTaskId));

    public Task<IReadOnlyList<ApprovalTask>> ListPendingForUserAndGroupsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        PendingGroupQueries.Add(groupIds.ToArray());

        return Task.FromResult<IReadOnlyList<ApprovalTask>>(Tasks.Values
            .Where(task =>
                task.Status == ApprovalStatus.Pending &&
                (string.Equals(task.AssignedUserId, userId, StringComparison.Ordinal) ||
                 (task.AssignedGroupId is not null && groupIds.Contains(task.AssignedGroupId))) &&
                BelongsToTenant(task, tenantId))
            .OrderBy(task => task.CreatedAtUtc)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());
    }

    /// <summary>
    /// The groups of every query the caller made: one query for all of them, and not one
    /// query per group.
    /// </summary>
    public List<string[]> PendingGroupQueries { get; } = [];

    public Task<int> CountPendingForUserAndGroupsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken) =>
        Task.FromResult(Tasks.Values
            .Count(task =>
                task.Status == ApprovalStatus.Pending &&
                (string.Equals(task.AssignedUserId, userId, StringComparison.Ordinal) ||
                 (task.AssignedGroupId is not null && groupIds.Contains(task.AssignedGroupId))) &&
                BelongsToTenant(task, tenantId)));

    private bool BelongsToTenant(ApprovalTask task, string tenantId) =>
        InstanceTenants.TryGetValue(task.InstanceId, out var owner) &&
        string.Equals(owner, tenantId, StringComparison.Ordinal);

    public Task<IReadOnlyList<ApprovalTask>> ListPendingByInstanceAsync(
        string tenantId,
        Guid instanceId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ApprovalTask>>(Tasks.Values
            .Where(task => task.InstanceId == instanceId && task.Status == ApprovalStatus.Pending)
            .ToArray());

    public Task<IReadOnlyList<ApprovalTask>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        LastBatchSize = batchSize;

        return Task.FromResult<IReadOnlyList<ApprovalTask>>(Tasks.Values
            .Where(task =>
                task.Status == ApprovalStatus.Pending &&
                task.ExpiresAtUtc is { } expiry &&
                expiry <= now)
            .ToArray());
    }

    /// <summary>
    /// The failure the write of one gate reports. The gates behind it are written all the
    /// same.
    /// </summary>
    public Dictionary<Guid, Exception> SaveFailures { get; } = [];

    /// <summary>The batch size the last list of the expired gates was read with.</summary>
    public int LastBatchSize { get; private set; }

    public Task SaveAsync(ApprovalTask approvalTask, CancellationToken cancellationToken)
    {
        if (SaveFailures.TryGetValue(approvalTask.Id, out var failure))
        {
            throw failure;
        }

        Tasks[approvalTask.Id] = approvalTask;
        return Task.CompletedTask;
    }
}

/// <summary>
/// The state of a caller: the fake of the identity knows it.
/// </summary>
public sealed class FakeCallerStateReader(FakeUserGroupRepository users) : ICallerStateReader
{
    public Task<bool> IsActiveAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken) =>
        Task.FromResult(users.Users.GetValueOrDefault((tenantId, userId))?.IsActive ?? true);
}

public sealed class FakeAclRepository : IAclRepository, IAdminAclRepository
{
    public List<AccessControlList> Lists { get; } = [];

    /// <summary>
    /// The lists of the parents of the resource. They come after the lists of the
    /// resource itself, the way the chain of the repository is ordered.
    /// </summary>
    public List<AccessControlList> ParentLists { get; } = [];

    public Task<AccessControlList?> GetAsync(Guid aclId, CancellationToken cancellationToken) =>
        Task.FromResult(Lists.FirstOrDefault(list => list.Id == aclId));

    /// <summary>
    /// A resource has one list per scope.
    /// </summary>
    public Task<AccessControlList?> GetByScopeAsync(
        string resourceType,
        string resourceId,
        ResourceScope scope,
        string tenantId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Lists.FirstOrDefault(list =>
            string.Equals(list.ResourceType, resourceType, StringComparison.Ordinal) &&
            string.Equals(list.ResourceId, resourceId, StringComparison.Ordinal) &&
            list.Scope == scope &&
            string.Equals(list.TenantId, tenantId, StringComparison.Ordinal)));

    /// <summary>
    /// Returns the lists for the requested resource, most specific first, followed by the
    /// tenant scope. A tenant list applies to every resource of that tenant, so it is
    /// matched on tenant only.
    /// </summary>
    public Task<IReadOnlyList<AccessControlList>> GetScopeChainAsync(
        ResourceScope scope,
        string resourceType,
        string resourceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var chain = Lists
            .Where(list =>
                list.Scope != ResourceScope.Tenant &&
                string.Equals(list.ResourceType, resourceType, StringComparison.Ordinal) &&
                string.Equals(list.ResourceId, resourceId, StringComparison.Ordinal))
            .OrderByDescending(list => list.Scope)
            .ToList();

        chain.AddRange(ParentLists);

        chain.AddRange(Lists.Where(list =>
            list.Scope == ResourceScope.Tenant &&
            string.Equals(list.TenantId, tenantId, StringComparison.Ordinal)));

        return Task.FromResult<IReadOnlyList<AccessControlList>>(chain);
    }

    public Task SaveAsync(AccessControlList acl, CancellationToken cancellationToken)
    {
        // The list is stored under its own id: saving it again updates it.
        var index = Lists.FindIndex(list => list.Id == acl.Id);

        if (index >= 0)
        {
            Lists[index] = acl;
        }
        else
        {
            Lists.Add(acl);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The rules of the list of the tenant, one page at a time. The rules of the lists of
    /// the resources are not in it: they are edited by the editor of those lists.
    /// </summary>
    public Task<IReadOnlyList<TenantAclEntry>> ListTenantEntriesAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TenantAclEntry>>(TenantList(tenantId)?
            .Entries
            .OrderBy(entry => entry.PermissionKey.Value, StringComparer.Ordinal)
            .ThenBy(entry => entry.SubjectId, StringComparer.Ordinal)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .Select(entry => new TenantAclEntry(
                entry,
                TenantList(tenantId)!.Id,
                TenantList(tenantId)!.Scope,
                TenantList(tenantId)!.Inheritance))
            .ToArray() ?? []);

    public Task<int> CountTenantEntriesAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(TenantList(tenantId)?.Entries.Count ?? 0);

    /// <summary>
    /// The entry goes into the list of the tenant, and that list is created when the
    /// tenant has none.
    /// </summary>
    public Task<TenantAclEntry> AddTenantEntryAsync(
        string tenantId,
        AccessControlEntry entry,
        CancellationToken cancellationToken)
    {
        var list = TenantList(tenantId);

        if (list is null)
        {
            list = AccessControlList.Create("Tenant", tenantId, tenantId, ResourceScope.Tenant);
            Lists.Add(list);
        }

        list.AddEntry(entry);

        return Task.FromResult(new TenantAclEntry(entry, list.Id, list.Scope, list.Inheritance));
    }

    public Task<AclEntryRemoval> RemoveTenantEntryAsync(
        string tenantId,
        Guid entryId,
        CancellationToken cancellationToken)
    {
        var list = TenantList(tenantId);

        if (list is not null && list.RemoveEntry(entryId))
        {
            return Task.FromResult(AclEntryRemoval.Removed);
        }

        var foreign = Lists
            .Where(stored => string.Equals(stored.TenantId, tenantId, StringComparison.Ordinal))
            .SelectMany(stored => stored.Entries)
            .Any(entry => entry.Id == entryId);

        return Task.FromResult(foreign ? AclEntryRemoval.ForeignList : AclEntryRemoval.NotFound);
    }

    /// <summary>The list of the tenant, when the tenant has one.</summary>
    private AccessControlList? TenantList(string tenantId) =>
        Lists.FirstOrDefault(stored =>
            string.Equals(stored.TenantId, tenantId, StringComparison.Ordinal) &&
            stored.ResourceType == "Tenant" &&
            string.Equals(stored.ResourceId, tenantId, StringComparison.Ordinal));
}

public sealed class FakeUserGroupRepository(FakeAclRepository? acls = null)
    : IUserGroupRepository,
        IAdminSubjectRepository,
        IAdminGrantRepository,
        IAdminRecordRepository
{
    /// <summary>
    /// The users of the platform, keyed by the tenant and the user: the same user id may
    /// exist in more than one tenant, and the user of another tenant is not this one.
    /// </summary>
    public Dictionary<(string TenantId, string UserId), User> Users { get; } = [];

    public List<Group> Groups { get; } = [];

    public List<GroupMember> Memberships { get; } = [];

    public List<UserRole> UserRoles { get; } = [];

    public Task<User?> GetUserAsync(string tenantId, string userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.GetValueOrDefault((tenantId, userId)));

    public Task<IReadOnlyList<Group>> ListGroupsAsync(string tenantId, CancellationToken cancellationToken)
    {
        ListGroupsCalls++;

        return Task.FromResult<IReadOnlyList<Group>>(Groups
            .Where(group => string.Equals(group.TenantId, tenantId, StringComparison.Ordinal))
            .ToArray());
    }

    /// <summary>
    /// How many times the groups of a tenant were read: a sync reads them once.
    /// </summary>
    public int ListGroupsCalls { get; private set; }

    public Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Group>>(Groups
            .Where(group => string.Equals(group.TenantId, tenantId, StringComparison.Ordinal))
            .OrderBy(group => group.Name, StringComparer.Ordinal)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());

    public Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(Groups
            .Count(group => string.Equals(group.TenantId, tenantId, StringComparison.Ordinal)));

    /// <summary>
    /// The memberships of one tenant: the one of another tenant is not read here.
    /// </summary>
    public Task<IReadOnlyList<GroupMember>> ListMembershipsAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GroupMember>>(Memberships
            .Where(membership => string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal))
            .ToArray());

    public Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UserRole>>(UserRoles
            .Where(role =>
                string.Equals(role.TenantId, tenantId, StringComparison.Ordinal) &&
                userIds.Contains(role.UserId))
            .ToArray());

    public Task<IReadOnlySet<string>> GetEffectiveGroupMembershipsAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<string>>(
            GroupMembershipResolver.Expand(Groups, Memberships, userId, tenantId));

    public Task SaveUserAsync(User user, CancellationToken cancellationToken)
    {
        var key = (user.TenantId, user.UserId);

        // The version and the state of the record belong to the administration: the sync
        // of the identity provider does not lower the version and it does not enable a
        // user that the administration disabled.
        var version = Users.TryGetValue(key, out var stored) ? stored.Version : user.Version;
        var active = Users.TryGetValue(key, out var known) ? known.IsActive : user.IsActive;

        Users[key] = User.Restore(
            user.UserId,
            user.ExternalSubjectId,
            user.Username,
            user.Email,
            user.DisplayName,
            user.TenantId,
            active,
            version);

        return Task.CompletedTask;
    }

    public Task SaveGroupAsync(Group group, CancellationToken cancellationToken)
    {
        Groups.Add(group);
        return Task.CompletedTask;
    }

    public Task SaveGroupMemberAsync(GroupMember membership, CancellationToken cancellationToken)
    {
        Memberships.Add(membership);
        return Task.CompletedTask;
    }

    public Task ReplaceUserMembershipsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken)
    {
        var wanted = new HashSet<string>(groupIds, StringComparer.Ordinal);

        Memberships.RemoveAll(membership =>
            string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(membership.UserId, userId, StringComparison.Ordinal) &&
            !wanted.Contains(membership.GroupId));

        foreach (var groupId in wanted)
        {
            if (!Memberships.Any(membership =>
                    string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
                    string.Equals(membership.UserId, userId, StringComparison.Ordinal) &&
                    string.Equals(membership.GroupId, groupId, StringComparison.Ordinal)))
            {
                Memberships.Add(GroupMember.Create(tenantId, groupId, userId, joinedAtUtc));
            }
        }

        return Task.CompletedTask;
    }

    public Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken)
    {
        var wanted = new HashSet<string>(roleIds, StringComparer.Ordinal);

        UserRoles.RemoveAll(role =>
            string.Equals(role.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(role.UserId, userId, StringComparison.Ordinal) &&
            !wanted.Contains(role.RoleId));

        foreach (var roleId in wanted)
        {
            if (!UserRoles.Any(role =>
                    string.Equals(role.TenantId, tenantId, StringComparison.Ordinal) &&
                    string.Equals(role.UserId, userId, StringComparison.Ordinal) &&
                    string.Equals(role.RoleId, roleId, StringComparison.Ordinal)))
            {
                UserRoles.Add(UserRole.Create(tenantId, userId, roleId, grantedAtUtc));
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<User>> ListUsersAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<User>>(Users
            .Where(stored => string.Equals(stored.Key.TenantId, tenantId, StringComparison.Ordinal))
            .Select(stored => stored.Value)
            .OrderBy(user => user.DisplayName, StringComparer.Ordinal)
            .ToArray());

    /// <summary>
    /// The roles of several users of one tenant, in one read.
    /// </summary>
    /// <summary>
    /// The members of several groups of one tenant, in one read.
    /// </summary>
    public Task<IReadOnlyList<GroupMember>> ListGroupMembersAsync(
        string tenantId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GroupMember>>(Memberships
            .Where(membership =>
                string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
                groupIds.Contains(membership.GroupId))
            .ToArray());

    /// <summary>
    /// The users of the tenant that are in the given ids, in one read.
    /// </summary>
    public Task<IReadOnlyList<User>> ListUsersAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<User>>(Users
            .Where(stored =>
                string.Equals(stored.Key.TenantId, tenantId, StringComparison.Ordinal) &&
                userIds.Contains(stored.Key.UserId))
            .Select(stored => stored.Value)
            .ToArray());

    /// <summary>
    /// One page of the users and of the groups of the tenant: the users first, then the
    /// groups, and inside each of them by name and by id.
    /// </summary>
    public Task<IReadOnlyList<SubjectRecord>> ListSubjectsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var users = Users
            .Where(stored => string.Equals(stored.Key.TenantId, tenantId, StringComparison.Ordinal))
            .Select(stored => stored.Value)
            .OrderBy(user => user.DisplayName, StringComparer.Ordinal)
            .ThenBy(user => user.UserId, StringComparer.Ordinal)
            .ToArray();

        var groups = Groups
            .Where(group => string.Equals(group.TenantId, tenantId, StringComparison.Ordinal))
            .OrderBy(group => group.Name, StringComparer.Ordinal)
            .ThenBy(group => group.GroupId, StringComparer.Ordinal)
            .ToArray();

        var records = new List<SubjectRecord>();

        var offset = (int)page.Offset;

        foreach (var user in users.Skip(offset).Take(page.PageSize))
        {
            records.Add(new UserRecord(user.UserId, user.DisplayName, user.IsActive, user.Version));
        }

        if (records.Count < page.PageSize)
        {
            var taken = records.Count;
            var skipped = Math.Max(0, offset - users.Length);

            foreach (var group in groups.Skip(skipped).Take(page.PageSize - taken))
            {
                records.Add(new GroupRecord(group.GroupId, group.Name, group.Description, group.Version));
            }
        }

        return Task.FromResult<IReadOnlyList<SubjectRecord>>(records);
    }

    public Task<int> CountSubjectsAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(
            Users.Count(stored => string.Equals(stored.Key.TenantId, tenantId, StringComparison.Ordinal))
            + Groups.Count(group => string.Equals(group.TenantId, tenantId, StringComparison.Ordinal)));

    /// <summary>
    /// One page of the users of the tenant.
    /// </summary>
    public Task<IReadOnlyList<User>> ListUsersPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<User>>(Users
            .Where(stored => string.Equals(stored.Key.TenantId, tenantId, StringComparison.Ordinal))
            .Select(stored => stored.Value)
            .OrderBy(user => user.DisplayName, StringComparer.Ordinal)
            .Skip((int)page.Offset)
            .Take(page.PageSize)
            .ToArray());

    public Task<int> CountUsersAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(Users
            .Count(stored => string.Equals(stored.Key.TenantId, tenantId, StringComparison.Ordinal)));

    public Task<Group?> GetGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken) =>
        Task.FromResult(Groups.FirstOrDefault(group =>
            string.Equals(group.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(group.GroupId, groupId, StringComparison.Ordinal)));

    /// <summary>
    /// A user is disabled and not deleted: the row stays and says it is not active.
    /// </summary>
    public Task DisableUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        var key = (tenantId, userId);

        if (!Users.TryGetValue(key, out var user))
        {
            throw new KeyNotFoundException($"The subject '{userId}' does not exist.");
        }

        Users[key] = User.Restore(
            user.UserId,
            user.ExternalSubjectId,
            user.Username,
            user.Email,
            user.DisplayName,
            user.TenantId,
            false,
            user.Version + 1);

        return Task.CompletedTask;
    }

    /// <summary>
    /// The write carries the version of the row in its own condition: a write of a
    /// version that is not the one of the row changes nothing.
    /// </summary>
    public Task<bool> TryUpdateUserAsync(
        string tenantId,
        string userId,
        int expectedVersion,
        string displayName,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var key = (tenantId, userId);

        if (!Users.TryGetValue(key, out var user) || user.Version != expectedVersion)
        {
            return Task.FromResult(false);
        }

        Users[key] = User.Restore(
            user.UserId,
            user.ExternalSubjectId,
            user.Username,
            user.Email,
            displayName,
            user.TenantId,
            isActive,
            user.Version + 1);

        return Task.FromResult(true);
    }

    /// <summary>The write of a group carries the version of the row in its condition.</summary>
    public Task<bool> TryUpdateGroupAsync(
        string tenantId,
        string groupId,
        int expectedVersion,
        string name,
        string description,
        CancellationToken cancellationToken)
    {
        var index = Groups.FindIndex(group =>
            string.Equals(group.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(group.GroupId, groupId, StringComparison.Ordinal));

        if (index < 0 || Groups[index].Version != expectedVersion)
        {
            return Task.FromResult(false);
        }

        Groups[index] = Group.Restore(
            Groups[index].GroupId,
            Groups[index].TenantId,
            name,
            Groups[index].ParentGroupId,
            Groups[index].Version + 1,
            description);

        return Task.FromResult(true);
    }

    public Task RemoveGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken)
    {
        Groups.RemoveAll(group =>
            string.Equals(group.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(group.GroupId, groupId, StringComparison.Ordinal));

        Memberships.RemoveAll(membership =>
            string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(membership.GroupId, groupId, StringComparison.Ordinal));

        // The rules that name the group go with it.
        foreach (var list in (acls?.Lists ?? []).Where(stored =>
            string.Equals(stored.TenantId, tenantId, StringComparison.Ordinal)))
        {
            var rules = list.Entries
                .Where(entry =>
                    entry.SubjectType == SubjectType.Group
                    && string.Equals(entry.SubjectId, groupId, StringComparison.Ordinal))
                .Select(entry => entry.Id)
                .ToArray();

            foreach (var rule in rules)
            {
                list.RemoveEntry(rule);
            }
        }

        return Task.CompletedTask;
    }

    public Task ReplaceGroupMembersAsync(
        string tenantId,
        string groupId,
        IReadOnlyCollection<string> userIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken)
    {
        var wanted = new HashSet<string>(userIds, StringComparer.Ordinal);

        Memberships.RemoveAll(membership =>
            string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(membership.GroupId, groupId, StringComparison.Ordinal) &&
            !wanted.Contains(membership.UserId));

        foreach (var userId in wanted)
        {
            var exists = Memberships.Any(membership =>
                string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(membership.GroupId, groupId, StringComparison.Ordinal) &&
                string.Equals(membership.UserId, userId, StringComparison.Ordinal));

            if (!exists)
            {
                Memberships.Add(GroupMember.Create(tenantId, groupId, userId, joinedAtUtc));
            }
        }

        return Task.CompletedTask;
    }
}

public sealed class FakeWorkflowEngineAdapter : IWorkflowEngineAdapter
{
    public List<string> Calls { get; } = [];

    /// <summary>The outcome the engine reports when the platform drives it.</summary>
    public EngineOutcome Outcome { get; set; } = EngineOutcome.Running;

    /// <summary>The outcome of a resume. It differs from the outcome of an advance when
    /// the engine faults on one of them and not on the other.</summary>
    public EngineOutcome? ResumeOutcome { get; set; }

    /// <summary>
    /// The state of the engine's workflow, as the platform reads it.
    /// </summary>
    public EngineState? State { get; set; } = new(
        EngineExecutionStatus.Running,
        new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    /// <summary>The engine does not run what the platform asks for when this is set.</summary>
    public bool DriveFails { get; set; }

    /// <summary>
    /// How many commits the platform had made when it drove the engine.
    /// </summary>
    /// <remarks>
    /// The platform commits its decision first and drives the engine afterwards, so the
    /// count tells the order of the two apart.
    /// </remarks>
    public Func<int>? CommitCount { get; set; }

    /// <summary>The commits the platform had made at every drive of the engine.</summary>
    public List<int> CommitsAtDrive { get; } = [];

    /// <summary>Records the commits the platform had made when it drove the engine.</summary>
    private void Note()
    {
        if (CommitCount is not null)
        {
            CommitsAtDrive.Add(CommitCount());
        }
    }

    public Task<string> StartAsync(
        WorkflowDefinition definition,
        WorkflowInstance instance,
        CancellationToken cancellationToken)
    {
        Calls.Add($"start:{instance.Id}");
        return Task.FromResult($"engine-{instance.Id}");
    }

    /// <summary>The context every step was advanced with.</summary>
    public List<IReadOnlyDictionary<string, string?>> Contexts { get; } = [];

    public Task<EngineOutcome> AdvanceAsync(
        WorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        Calls.Add($"advance:{instance.Id}:{stepKey}");
        Contexts.Add(context);
        Note();

        if (DriveFails)
        {
            throw new InvalidOperationException("The engine refused to run the step.");
        }

        Move();

        return Task.FromResult(Outcome);
    }

    public Task<EngineOutcome> ResumeAsync(WorkflowInstance instance, string signal, CancellationToken cancellationToken)
    {
        Calls.Add($"resume:{instance.Id}:{signal}");
        Note();

        if (DriveFails)
        {
            throw new InvalidOperationException("The engine refused to continue the workflow.");
        }

        Move();

        return Task.FromResult(ResumeOutcome ?? Outcome);
    }

    /// <summary>The engine cannot stop its workflow when this is set.</summary>
    public bool CancelFails { get; set; }

    public Task<bool> CancelAsync(
        WorkflowInstance instance,
        string? reason,
        CancellationToken cancellationToken)
    {
        // The port promises that the call reports what it could not do and does not
        // throw, so the fake does the same.
        Calls.Add(CancelFails
            ? $"cancel-failed:{instance.Id}:{reason}"
            : $"cancel:{instance.Id}:{reason}");
        Note();

        if (!CancelFails)
        {
            Move();
        }

        return Task.FromResult(!CancelFails);
    }

    public Task<EngineState?> GetStateAsync(
        WorkflowInstance instance,
        CancellationToken cancellationToken) =>
        Task.FromResult(State);

    /// <summary>
    /// The engine's workflow was written: its moment moves on, so the platform tells a
    /// drive that never happened from a drive whose outcome was never written.
    /// </summary>
    private void Move()
    {
        if (State is null)
        {
            return;
        }

        State = State with { UpdatedAtUtc = State.UpdatedAtUtc?.AddMinutes(1) };
    }
}

/// <summary>
/// The validator of the payload of a definition. The Application layer does not know what
/// the engine can read - that is the engine's own business - so the test host answers that
/// every payload is readable.
/// </summary>
public sealed class FakeWorkflowPayloadValidator : IWorkflowPayloadValidator
{
    /// <summary>The reason the validator refuses a payload, when it refuses one.</summary>
    public string? RefusalReason { get; set; }

    public Task<WorkflowPayloadValidation> ValidateAsync(string payload, CancellationToken cancellationToken) =>
        Task.FromResult(
            RefusalReason is null
                ? WorkflowPayloadValidation.Valid
                : WorkflowPayloadValidation.Invalid(RefusalReason));
}

/// <summary>
/// The scheduler of the platform. It remembers the tenant of every job it schedules, so
/// a test can see that the tenant of the request reaches the scheduler, and it answers
/// the way the real one does: the job of another tenant is unknown.
/// </summary>
public sealed class FakeBackgroundJobScheduler : IBackgroundJobScheduler
{
    private int _counter;

    /// <summary>The calls the scheduler was asked for, in the order they came.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The tenant that owns every job the fake scheduled.</summary>
    private Dictionary<string, string> Owners { get; } = new(StringComparer.Ordinal);

    public Task<string> EnqueueAsync(
        string tenantId,
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken) =>
        Task.FromResult(Remember($"enqueue:{tenantId}:{jobName}", tenantId));

    public Task<string> ScheduleAsync(
        string tenantId,
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        TimeSpan delay,
        CancellationToken cancellationToken) =>
        Task.FromResult(Remember($"schedule:{tenantId}:{jobName}", tenantId));

    public Task<string> ScheduleRecurringAsync(
        string tenantId,
        string jobName,
        string cronExpression,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        // The real scheduler knows the cron expressions it can run, and it refuses the
        // others. The fake refuses them as well, so a test can prove that the refusal
        // is answered as a fact about the request.
        if (!IsCronExpression(cronExpression))
        {
            throw new InvalidCronExpressionException(cronExpression);
        }

        return Task.FromResult(Remember($"recurring:{tenantId}:{jobName}", tenantId));
    }

    /// <summary>
    /// Whether the expression is a cron expression: every field of it is a number, a
    /// step, a range or a list of them.
    /// </summary>
    private static bool IsCronExpression(string cronExpression) =>
        cronExpression.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } fields
        && fields.All(field => field.All(character =>
            char.IsAsciiDigit(character) || character is '*' or '/' or ',' or '-'));

    public Task<bool> CancelAsync(string tenantId, string jobId, CancellationToken cancellationToken)
    {
        Calls.Add($"cancel:{tenantId}:{jobId}");

        return Task.FromResult(Owns(tenantId, jobId));
    }

    public Task<BackgroundJobStatus> GetStatusAsync(string tenantId, string jobId, CancellationToken cancellationToken)
    {
        Calls.Add($"status:{tenantId}:{jobId}");

        return Task.FromResult(Owns(tenantId, jobId)
            ? BackgroundJobStatus.Enqueued
            : BackgroundJobStatus.Unknown);
    }

    public Task<int> RemoveUnownedRecurringJobsAsync(CancellationToken cancellationToken)
    {
        Calls.Add("remove-unowned");

        return Task.FromResult(0);
    }

    /// <summary>Records the call and remembers the tenant that owns the job.</summary>
    private string Remember(string call, string tenantId)
    {
        Calls.Add(call);

        var jobId = $"job-{++_counter}";

        Owners[jobId] = tenantId;

        return jobId;
    }

    /// <summary>Whether the tenant owns the job.</summary>
    private bool Owns(string tenantId, string jobId) =>
        Owners.TryGetValue(jobId, out var owner) && string.Equals(owner, tenantId, StringComparison.Ordinal);
}

public sealed class FakeAuditWriter : IAuditWriter
{
    public List<AuditEvent> Events { get; } = [];

    /// <summary>
    /// The failure the writer runs into, when the trail cannot be written.
    /// </summary>
    public Exception? Failure { get; set; }

    public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Events.Add(auditEvent);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The projection of the directory, in memory: what the platform refreshed and what a
/// caller may read.
/// </summary>
public sealed class FakeDirectoryWriter : IDirectoryWriter
{
    public List<DirectoryUser> Users { get; } = [];

    public List<DirectoryOrgUnit> OrgUnits { get; } = [];

    public Task RefreshUserAsync(DirectoryUser user, CancellationToken cancellationToken)
    {
        Users.RemoveAll(stored => stored.Id == user.Id && stored.TenantId == user.TenantId);
        Users.Add(user);

        return Task.CompletedTask;
    }

    public Task RefreshOrgUnitAsync(DirectoryOrgUnit orgUnit, CancellationToken cancellationToken)
    {
        OrgUnits.RemoveAll(stored => stored.Id == orgUnit.Id && stored.TenantId == orgUnit.TenantId);
        OrgUnits.Add(orgUnit);

        return Task.CompletedTask;
    }
}

public sealed class FakeDirectoryReader(FakeDirectoryWriter writer) : IDirectoryReader
{
    public Task<IReadOnlyList<DirectoryUser>> ListUsersAsync(
        DirectoryUserQuery query,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DirectoryUser>>(
            writer.Users
                .Where(user => user.TenantId == query.TenantId)
                .Where(user => query.IncludeInactive || user.IsActive)
                .ToArray());

    public Task<DirectoryUser?> FindUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken) =>
        Task.FromResult(writer.Users.FirstOrDefault(user =>
            user.TenantId == tenantId && user.Id == userId));

    /// <summary>
    /// The units the people manage: the fake of the projection knows the manager of every
    /// person, and the units of the people they manage are read the other way round.
    /// </summary>
    public Task<IReadOnlyDictionary<string, IReadOnlyList<Guid>>> ListManagedOrgUnitsAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        var managed = new Dictionary<string, IReadOnlyList<Guid>>(StringComparer.Ordinal);

        foreach (var user in writer.Users.Where(user => user.TenantId == tenantId))
        {
            if (user.ManagerOf is null || !userIds.Contains(user.ManagerOf))
            {
                continue;
            }

            if (user.OrgUnitId is not { } unit)
            {
                continue;
            }

            var units = managed.TryGetValue(user.ManagerOf, out var known)
                ? known.Append(unit).Distinct().ToArray()
                : [unit];

            managed[user.ManagerOf] = units;
        }

        return Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<Guid>>>(managed);
    }

    public Task<int> CountUsersAsync(DirectoryUserQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(writer.Users.Count(user => user.TenantId == query.TenantId));

    public Task<IReadOnlyList<DirectoryOrgUnit>> ListOrgUnitsAsync(
        DirectoryOrgUnitQuery query,
        PageRequest page,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DirectoryOrgUnit>>(
            writer.OrgUnits
                .Where(unit => unit.TenantId == query.TenantId)
                .ToArray());

    public Task<int> CountOrgUnitsAsync(DirectoryOrgUnitQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(writer.OrgUnits.Count(unit => unit.TenantId == query.TenantId));
}

public sealed class FakeAiManagerClient : IAiManagerClient
{
    public List<AiEvaluationRequest> Requests { get; } = [];

    /// <summary>The answer the AI Manager gives. A failure is reported in the answer.</summary>
    public AiEvaluationResult Answer { get; set; } = new() { Succeeded = true, Output = "ok", ModelId = "a-small-model" };

    public Task<AiEvaluationResult> EvaluateAsync(AiEvaluationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Answer);
    }
}

/// <summary>
/// Records the outbox messages the domain events produced.
/// </summary>
public sealed class FakeOutboxWriter : IOutboxWriter
{
    public List<OutboxMessage> Messages { get; } = [];

    public Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        Messages.Add(message);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The unit of work of a test does not have to commit anything.
/// </summary>
/// <summary>
/// The state the commit of a round shares.
/// </summary>
/// <remarks>
/// The seed is shared by every scope of the round: the failure belongs to the round and
/// not to a scope. The scope of a commit keeps the failure of a write that failed: a store
/// that is left in a broken state fails every write behind it, and that is the failure the
/// seed lets a test reproduce.
/// </remarks>
public sealed class FakeCommitSeed
{
    private Exception? _nextFailure;
    private int _commits;
    private int _failedCommits;

    /// <summary>The failure the next commit of the round reports.</summary>
    public void Seed(Exception failure) => _nextFailure = failure;

    /// <summary>The failure of the next commit, if there is one.</summary>
    public Exception? Take() => Interlocked.Exchange(ref _nextFailure, null);

    /// <summary>The commits of the round that went through.</summary>
    public int Commits => Volatile.Read(ref _commits);

    /// <summary>The commits of the round that failed.</summary>
    public int FailedCommits => Volatile.Read(ref _failedCommits);

    /// <summary>Records a commit of the round.</summary>
    public void Record(bool failed)
    {
        if (failed)
        {
            Interlocked.Increment(ref _failedCommits);
        }
        else
        {
            Interlocked.Increment(ref _commits);
        }
    }
}

public sealed class FakeUnitOfWork : IUnitOfWork
{
    private readonly FakeCommitSeed _seed;
    private readonly FakeCmsTaskRepository? _tasks;
    private readonly FakeApprovalStepRepository? _stages;
    private Exception? _poison;

    public FakeUnitOfWork(
        FakeCommitSeed? seed = null,
        FakeCmsTaskRepository? tasks = null,
        FakeApprovalStepRepository? stages = null)
    {
        _seed = seed ?? new FakeCommitSeed();
        _tasks = tasks;
        _stages = stages;
    }

    public int Commits { get; private set; }

    public int Flushes { get; private set; }

    /// <summary>
    /// The failure the flush reports: a request that lost the race against another one.
    /// </summary>
    public Exception? FlushFailure { get; set; }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Commits++;

        // The commit writes the rows the scope holds: a read that is made before the
        // commit reads the rows as they were.
        _tasks?.Commit();
        _stages?.Commit();

        // The store of this scope is in a broken state: every write behind the one that
        // failed fails with it.
        var failure = _poison ?? _seed.Take();

        if (failure is not null)
        {
            _poison = failure;
            _seed.Record(failed: true);

            throw failure;
        }

        _seed.Record(failed: false);

        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken cancellationToken)
    {
        Flushes++;

        if (FlushFailure is not null)
        {
            throw FlushFailure;
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// A job of an upper system: it carries no marker of the platform, so a tenant may
/// schedule it.
/// </summary>
public sealed class FakeUpperSystemJobHandler : IWorkflowJobHandler
{
    /// <summary>The name of the job of the test.</summary>
    public const string Name = "upper.job";

    public string JobName => Name;

    public Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

/// <summary>
/// The allocator of the reference numbers, in memory: the same placeholder always yields
/// the same number, and a placeholder that belongs to another correspondence is a
/// conflict.
/// </summary>
public sealed class FakeReferenceNumberAllocator : IReferenceNumberAllocator
{
    private readonly Dictionary<(string TenantId, Guid Placeholder), ReferenceNumberAllocation> _allocations = [];

    private long _nextValue;

    public List<ReferenceNumberAllocationCommand> Commands { get; } = [];

    public Task<ReferenceNumberAllocation> AllocateAsync(
        ReferenceNumberAllocationCommand command,
        CancellationToken cancellationToken)
    {
        Commands.Add(command);

        var key = (command.TenantId, command.DraftPlaceholder);

        if (_allocations.TryGetValue(key, out var stored))
        {
            if (stored.CorrespondenceId != command.CorrespondenceId)
            {
                throw new ReferenceNumberConflictException(
                    "The placeholder of the draft is already spent by another correspondence.");
            }

            return Task.FromResult(stored);
        }

        var allocation = new ReferenceNumberAllocation
        {
            TenantId = command.TenantId,
            CorrespondenceId = command.CorrespondenceId,
            DraftPlaceholder = command.DraftPlaceholder,
            RefNumber = ReferenceNumberFormat.Render(
                ReferenceNumberFormat.DefaultPrefix,
                ++_nextValue,
                ReferenceNumberFormat.DefaultWidth),
            SequenceName = command.SequenceName,
            AllocatedAtUtc = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
        };

        _allocations[key] = allocation;

        return Task.FromResult(allocation);
    }
}

/// <summary>
/// The request-level idempotency of the reference-number allocations, kept in memory.
/// The tests of the Application layer run on one clock that does not move, so the
/// retention window never expires and a key that was recorded is always replayed. The
/// retention window itself - the seven days of the specification - is proved against the
/// real database in the tests of the Infrastructure layer.
/// </summary>
public sealed class FakeRefNumberIdempotencyStore : IRefNumberIdempotencyStore
{
    private readonly Dictionary<(string TenantId, string RequestKey), ReferenceNumberAllocation> _recorded = [];

    public Task<ReferenceNumberAllocation?> TryReplayAsync(
        string tenantId,
        string requestKey,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        Task.FromResult(
            _recorded.TryGetValue((tenantId, requestKey), out var allocation) ? allocation : null);

    public Task RecordAsync(
        string tenantId,
        string requestKey,
        ReferenceNumberAllocation allocation,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        _recorded[(tenantId, requestKey)] = allocation;

        return Task.CompletedTask;
    }
}
