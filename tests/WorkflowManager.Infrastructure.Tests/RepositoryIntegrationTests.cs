using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

public class RepositoryIntegrationTests : IAsyncLifetime
{
    /// <summary>
    /// The database starts empty for every test. The reset happens here and not in the
    /// constructor: the instances of the test class are created before the tests run, so a
    /// reset in the constructor would empty the tables of a test that is still running.
    /// </summary>
    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task A_definition_survives_a_round_trip()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-definition",
            Now);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("invoice-approval", loaded!.Key);
        Assert.Equal(1, loaded.Version);
        Assert.True(loaded.IsActive);
    }

    [PostgresFact]
    public async Task The_latest_version_of_a_key_is_the_one_that_is_returned()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var first = WorkflowDefinition.Create("v2-definition", 1, "V2", "d", "{}", "tenant-versions", Now);
        var second = WorkflowDefinition.Create("v2-definition", 2, "V2", "d", "{}", "tenant-versions", Now);

        await repository.SaveDefinitionAsync(first, CancellationToken.None);
        await repository.SaveDefinitionAsync(second, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var latest = await repository.GetLatestDefinitionByKeyAsync("v2-definition", "tenant-versions", CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal(2, latest!.Version);
    }

    [PostgresFact]
    public async Task An_instance_and_its_checkpoints_are_persisted()
    {
        using var host = new IntegrationTestHost();
        var definitions = host.Get<IWorkflowRepository>();
        var checkpoints = host.Get<ICheckpointRepository>();

        var definition = WorkflowDefinition.Create("v3-definition", 1, "V3", "d", "{}", "tenant-instance", Now);
        await definitions.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-3", "Task", "1042", Now);
        instance.Start(Now);

        var checkpoint = Checkpoint.Create(instance.Id, "review", 1, "{}", "bookmark-1", true, Now);
        instance.RecordCheckpoint(checkpoint, Now);

        await definitions.SaveInstanceAsync(instance, CancellationToken.None);
        await checkpoints.AddAsync(checkpoint, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loadedInstance = await definitions.GetInstanceAsync(instance.Id, CancellationToken.None);
        var loadedCheckpoints = await checkpoints.ListAsync(instance.Id, new PageRequest(1, 50), CancellationToken.None);

        Assert.NotNull(loadedInstance);
        Assert.Equal(WorkflowStatus.Running, loadedInstance!.Status);
        Assert.Equal("review", loadedInstance.CurrentStepKey);
        Assert.Single(loadedCheckpoints);
        Assert.Equal("bookmark-1", loadedCheckpoints[0].EngineBookmark);
    }

    [PostgresFact]
    public async Task An_instance_can_be_saved_twice_in_the_same_unit_of_work()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create("v3-definition", 1, "V3", "d", "{}", "tenant-instance", Now);
        await repository.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-3", "Task", "1042", Now);
        instance.Start(Now);

        // The instance is saved twice before the unit of work commits: the row is not in
        // the database yet, so the second save has to find the tracked one.
        await repository.SaveInstanceAsync(instance, CancellationToken.None);
        await repository.SaveInstanceAsync(instance, CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetInstanceAsync(instance.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(WorkflowStatus.Running, loaded!.Status);
    }

    [PostgresFact]
    public async Task A_write_that_lost_the_race_against_another_request_is_refused()
    {
        using var host = new IntegrationTestHost();

        var definition = WorkflowDefinition.Create("v5-definition", 1, "V5", "d", "{}", "tenant-race", Now);
        await host.Get<IWorkflowRepository>().SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-race", null, null, Now);
        instance.Start(Now);
        await host.Get<IWorkflowRepository>().SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // Two requests read the same instance.
        using var first = host.CreateScope();
        using var second = host.CreateScope();

        var firstRepository = first.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var secondRepository = second.ServiceProvider.GetRequiredService<IWorkflowRepository>();

        var inFirst = await firstRepository.GetInstanceAsync(instance.Id, CancellationToken.None);
        var inSecond = await secondRepository.GetInstanceAsync(instance.Id, CancellationToken.None);

        // The first request writes and commits.
        inFirst!.AdvanceTo("review");
        await firstRepository.SaveInstanceAsync(inFirst, CancellationToken.None);
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The second request writes what it read before the first one committed: its
        // change is refused instead of overwriting the change of the first one.
        inSecond!.AdvanceTo("signoff");
        await secondRepository.SaveInstanceAsync(inSecond, CancellationToken.None);

        await Assert.ThrowsAsync<WorkflowConcurrencyException>(() =>
            second.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None));

        // The change of the first request is the one that stands.
        await using var verification = await host.Get<IDbContextFactory<Infrastructure.Persistence.WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        var stored = await verification.WorkflowInstances.SingleAsync();

        Assert.Equal("review", stored.CurrentStepKey);
    }

    [PostgresFact]
    public async Task Two_definitions_with_the_same_key_and_version_are_refused()
    {
        using var host = new IntegrationTestHost();

        // Two requests published the same key at the same time: the database refuses
        // the second one, and the refusal is a conflict and not a failure.
        var first = WorkflowDefinition.Create(
            "v19-definition",
            1,
            "V19",
            "d",
            "{}",
            "tenant-race",
            Now);

        var second = WorkflowDefinition.Create(
            "v19-definition",
            1,
            "V19",
            "d",
            "{}",
            "tenant-race",
            Now);

        await host.Get<IWorkflowRepository>().SaveDefinitionAsync(first, CancellationToken.None);
        await host.Get<IWorkflowRepository>().SaveDefinitionAsync(second, CancellationToken.None);

        await Assert.ThrowsAsync<WorkflowConcurrencyException>(() =>
            host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None));
    }

    [PostgresFact]
    public async Task An_instance_that_was_read_without_its_row_does_not_overwrite_a_newer_change()
    {
        using var host = new IntegrationTestHost();

        var definition = WorkflowDefinition.Create(
            "v7-definition",
            1,
            "V7",
            "d",
            "{}",
            "tenant-stale",
            Now,
            serviceLevel: TimeSpan.FromMinutes(30));

        await host.Get<IWorkflowRepository>().SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-stale", null, null, Now);
        instance.Start(Now);
        await host.Get<IWorkflowRepository>().SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The workflow is read without its row: the reader holds the token of the moment
        // it read it and nothing else.
        IReadOnlyList<WorkflowInstance> stale;

        using (var reader = host.CreateScope())
        {
            stale = await reader.ServiceProvider.GetRequiredService<IWorkflowRepository>()
                .ListOverdueAsync(Now.AddHours(1), 10, CancellationToken.None);
        }

        Assert.Single(stale);

        // Another request writes the same workflow in the meantime.
        using var other = host.CreateScope();

        var otherRepository = other.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var current = await otherRepository.GetInstanceAsync(instance.Id, CancellationToken.None);

        current!.AdvanceTo("review");
        await otherRepository.SaveInstanceAsync(current, CancellationToken.None);
        await other.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The reader writes what it read before the other request committed: its change is
        // refused instead of overwriting the change of the other one.
        using var writer = host.CreateScope();

        var writerRepository = writer.ServiceProvider.GetRequiredService<IWorkflowRepository>();

        stale[0].AdvanceTo("signoff");
        await writerRepository.SaveInstanceAsync(stale[0], CancellationToken.None);

        await Assert.ThrowsAsync<WorkflowConcurrencyException>(() =>
            writer.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None));

        await using var verification = await host.Get<IDbContextFactory<Infrastructure.Persistence.WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        var stored = await verification.WorkflowInstances.SingleAsync();

        Assert.Equal("review", stored.CurrentStepKey);
    }

    [PostgresFact]
    public async Task The_workflows_that_are_due_and_were_not_reported_are_found()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create(
            "v6-definition",
            1,
            "V6",
            "d",
            "{}",
            "tenant-due",
            Now,
            serviceLevel: TimeSpan.FromMinutes(30));

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-due", null, null, Now);
        instance.Start(Now);
        await repository.SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The workflow is due half an hour after it began.
        var overdue = await repository.ListOverdueAsync(
            Now.AddHours(1),
            10,
            CancellationToken.None);

        Assert.Single(overdue);
        Assert.Equal(instance.Id, overdue[0].Id);

        // A workflow that is not due yet is not found.
        var notYet = await repository.ListOverdueAsync(Now.AddMinutes(10), 10, CancellationToken.None);

        Assert.Empty(notYet);

        // A workflow that was reported is not reported again.
        instance.ReportOverdue(Now.AddHours(1));
        await repository.SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var reported = await repository.ListOverdueAsync(
            Now.AddHours(2),
            10,
            CancellationToken.None);

        Assert.Empty(reported);
    }

    [PostgresFact]
    public async Task The_open_drive_of_the_engine_survives_a_round_trip()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create(
            "v6-definition",
            1,
            "V6",
            "d",
            "{}",
            "tenant-drive",
            Now);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-drive", null, null, Now);
        instance.Start(Now);

        // The platform asked the engine to continue the workflow, and the drive is still
        // open: the engine did not do what it was asked for.
        var drive = PendingEngineDrive.Resume("approved", Now).WithEngineState(Now.AddMinutes(-3));
        instance.RecordPendingDrive(drive);

        await repository.SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetInstanceAsync(instance.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.NotNull(loaded!.PendingDrive);
        Assert.Equal(EngineDriveAction.Resume, loaded.PendingDrive!.Action);
        Assert.Equal("approved", loaded.PendingDrive.Signal);
        Assert.Equal(Now.AddMinutes(-3), loaded.PendingDrive.EngineUpdatedAtUtc);

        // The job of the platform finds the workflow whose drive is still open.
        var open = await repository.ListWithPendingDriveAsync(10, CancellationToken.None);

        Assert.Single(open);
        Assert.Equal(instance.Id, open[0].Id);

        // The drive is closed when the engine did what the platform asked for.
        instance.ClearPendingDrive();
        await repository.SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var closed = await repository.ListWithPendingDriveAsync(10, CancellationToken.None);

        Assert.Empty(closed);
    }

    [PostgresFact]
    public async Task An_approval_task_is_persisted_with_its_decision()
    {
        using var host = new IntegrationTestHost();
        var approvals = host.Get<IApprovalRepository>();

        var definitions = host.Get<IWorkflowRepository>();
        var definition = WorkflowDefinition.Create("v4-definition", 1, "V4", "d", "{}", "tenant-approval", Now);
        await definitions.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-approval", null, null, Now);
        instance.Start(Now);
        await definitions.SaveInstanceAsync(instance, CancellationToken.None);

        var task = ApprovalTask.Request(instance.Id, "signoff", "user-2", null, Now, null);
        task.Approve("user-2", "looks good", Now, instance.TenantId, instance.CorrelationId);

        await approvals.SaveAsync(task, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await approvals.GetAsync(task.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(ApprovalStatus.Approved, loaded!.Status);
        Assert.Equal("looks good", loaded.DecisionNotes);
    }

    [PostgresFact]
    public async Task The_scope_chain_of_a_resource_is_returned_from_the_widest_to_the_narrowest()
    {
        using var host = new IntegrationTestHost();
        var acls = host.Get<IAclRepository>();

        var tenantList = AccessControlList.Create(
            AclResourceTypes.Tenant,
            "tenant-chain",
            "tenant-chain",
            ResourceScope.Tenant,
            InheritanceMode.Explicit);
        tenantList.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            "user-1",
            PermissionKey.WorkflowInstanceRead,
            AclEffect.Allow));

        var instanceList = AccessControlList.Create(
            "WorkflowInstance",
            "instance-9",
            "tenant-chain",
            ResourceScope.WorkflowInstance,
            InheritanceMode.Hierarchical);
        instanceList.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            "user-2",
            PermissionKey.WorkflowInstanceRead,
            AclEffect.Deny));

        await acls.SaveAsync(tenantList, CancellationToken.None);
        await acls.SaveAsync(instanceList, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var chain = await acls.GetScopeChainAsync(
            ResourceScope.WorkflowInstance,
            "WorkflowInstance",
            "instance-9",
            "tenant-chain",
            CancellationToken.None);

        Assert.Equal(2, chain.Count);
        Assert.Equal(ResourceScope.WorkflowInstance, chain[0].Scope);
        Assert.Equal(ResourceScope.Tenant, chain[1].Scope);
        Assert.Single(chain[0].Entries);
    }

    [PostgresFact]
    public async Task The_scope_chain_resolves_the_scopes_between_the_gate_and_the_tenant()
    {
        using var host = new IntegrationTestHost();
        var acls = host.Get<IAclRepository>();
        var workflows = host.Get<IWorkflowRepository>();
        var approvals = host.Get<IApprovalRepository>();

        var definition = WorkflowDefinition.Create(
            "chain-definition",
            1,
            "Chain",
            "The scopes between the gate and the tenant",
            "{}",
            "tenant-chain",
            Now);

        await workflows.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(
            definition,
            "user-1",
            "corr-chain",
            null,
            null,
            Now);

        await workflows.SaveInstanceAsync(instance, CancellationToken.None);

        var task = ApprovalTask.Request(
            instance.Id,
            "gate",
            "user-1",
            null,
            Now,
            null);

        await approvals.SaveAsync(task, CancellationToken.None);

        await acls.SaveAsync(
            List(ResourceScope.Tenant, AclResourceTypes.Tenant, "tenant-chain", "tenant-chain"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.WorkflowDefinition, "WorkflowDefinition", definition.Id.ToString(), "tenant-chain"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.WorkflowInstance, "WorkflowInstance", instance.Id.ToString(), "tenant-chain"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.ApprovalTask, "ApprovalTask", task.Id.ToString(), "tenant-chain"),
            CancellationToken.None);

        // The list of another tenant is not part of the chain.
        await acls.SaveAsync(
            List(ResourceScope.WorkflowInstance, "WorkflowInstance", instance.Id.ToString(), "tenant-other"),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var chain = await acls.GetScopeChainAsync(
            ResourceScope.ApprovalTask,
            "ApprovalTask",
            task.Id.ToString(),
            "tenant-chain",
            CancellationToken.None);

        Assert.Equal(4, chain.Count);
        Assert.Equal(ResourceScope.ApprovalTask, chain[0].Scope);
        Assert.Equal(ResourceScope.WorkflowInstance, chain[1].Scope);
        Assert.Equal(ResourceScope.WorkflowDefinition, chain[2].Scope);
        Assert.Equal(ResourceScope.Tenant, chain[3].Scope);
    }

    [PostgresFact]
    public async Task The_scope_chain_of_a_caller_never_walks_into_the_resources_of_another_tenant()
    {
        using var host = new IntegrationTestHost();
        var acls = host.Get<IAclRepository>();
        var workflows = host.Get<IWorkflowRepository>();
        var approvals = host.Get<IApprovalRepository>();

        // The workflow of another tenant: the definition, the instance and the gate.
        var definition = WorkflowDefinition.Create(
            "other-definition",
            1,
            "Other",
            "The workflow of another tenant",
            "{}",
            "tenant-other",
            Now);

        await workflows.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(
            definition,
            "user-9",
            "corr-other",
            null,
            null,
            Now);

        await workflows.SaveInstanceAsync(instance, CancellationToken.None);

        var task = ApprovalTask.Request(
            instance.Id,
            "gate",
            "user-9",
            null,
            Now,
            null);

        await approvals.SaveAsync(task, CancellationToken.None);

        // The lists of the other tenant.
        await acls.SaveAsync(
            List(ResourceScope.Tenant, AclResourceTypes.Tenant, "tenant-other", "tenant-other"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.WorkflowDefinition, "WorkflowDefinition", definition.Id.ToString(), "tenant-other"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.WorkflowInstance, "WorkflowInstance", instance.Id.ToString(), "tenant-other"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.ApprovalTask, "ApprovalTask", task.Id.ToString(), "tenant-other"),
            CancellationToken.None);

        // The list of the tenant of the caller that names a resource of the other tenant:
        // the row that a stale write, a restored backup or a hand-made id leaves behind.
        await acls.SaveAsync(
            List(ResourceScope.WorkflowInstance, "WorkflowInstance", instance.Id.ToString(), "tenant-chain"),
            CancellationToken.None);
        await acls.SaveAsync(
            List(ResourceScope.WorkflowDefinition, "WorkflowDefinition", definition.Id.ToString(), "tenant-chain"),
            CancellationToken.None);

        // The list of the tenant of the caller.
        await acls.SaveAsync(
            List(ResourceScope.Tenant, AclResourceTypes.Tenant, "tenant-chain", "tenant-chain"),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The chain of the caller holds the tenant of the caller and nothing else: the
        // gate of the other tenant is not walked into the instance and the definition of
        // that tenant, so the list that names them is never consulted.
        var chain = await acls.GetScopeChainAsync(
            ResourceScope.ApprovalTask,
            "ApprovalTask",
            task.Id.ToString(),
            "tenant-chain",
            CancellationToken.None);

        Assert.Single(chain);
        Assert.Equal(ResourceScope.Tenant, chain[0].Scope);
        Assert.DoesNotContain(chain, list => list.ResourceId == instance.Id.ToString());
        Assert.DoesNotContain(chain, list => list.ResourceId == definition.Id.ToString());

        // The same for the instance itself: the definition of the other tenant is not
        // resolved either, so the list that names it is never consulted. The list of the
        // caller for the instance it named itself is still there — the walk stops at the
        // border of the tenant and not before it.
        var instanceChain = await acls.GetScopeChainAsync(
            ResourceScope.WorkflowInstance,
            "WorkflowInstance",
            instance.Id.ToString(),
            "tenant-chain",
            CancellationToken.None);

        Assert.Equal(2, instanceChain.Count);
        Assert.Equal(ResourceScope.WorkflowInstance, instanceChain[0].Scope);
        Assert.Equal(ResourceScope.Tenant, instanceChain[1].Scope);
        Assert.DoesNotContain(instanceChain, list => list.ResourceId == definition.Id.ToString());

        // The chain of the tenant that owns the gate still walks: the walk stops at the
        // border of the tenant and not before it.
        var ownChain = await acls.GetScopeChainAsync(
            ResourceScope.ApprovalTask,
            "ApprovalTask",
            task.Id.ToString(),
            "tenant-other",
            CancellationToken.None);

        Assert.Equal(4, ownChain.Count);
        Assert.Equal(ResourceScope.ApprovalTask, ownChain[0].Scope);
        Assert.Equal(ResourceScope.WorkflowInstance, ownChain[1].Scope);
        Assert.Equal(ResourceScope.WorkflowDefinition, ownChain[2].Scope);
        Assert.Equal(ResourceScope.Tenant, ownChain[3].Scope);
    }

    private static AccessControlList List(
        ResourceScope scope,
        string resourceType,
        string resourceId,
        string tenantId)
    {
        var list = AccessControlList.Create(
            resourceType,
            resourceId,
            tenantId,
            scope,
            InheritanceMode.Explicit);

        list.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            "user-1",
            PermissionKey.WorkflowInstanceRead,
            AclEffect.Allow,
            0));

        return list;
    }

    [PostgresFact]
    public async Task The_membership_of_a_user_expands_to_the_ancestor_groups()
    {
        using var host = new IntegrationTestHost();
        var users = host.Get<IUserGroupRepository>();

        var junior = Group.Create("junior-devs", "tenant-groups", "Junior Devs", parentGroupId: "devs");
        var devs = Group.Create("devs", "tenant-groups", "Devs", parentGroupId: "engineering");
        var engineering = Group.Create("engineering", "tenant-groups", "Engineering");

        await users.SaveGroupAsync(junior, CancellationToken.None);
        await users.SaveGroupAsync(devs, CancellationToken.None);
        await users.SaveGroupAsync(engineering, CancellationToken.None);
        await users.SaveUserAsync(
            User.Create("user-1", "sub-1", "user-1", "user@example.test", "User One", "tenant-groups"),
            CancellationToken.None);
        await users.SaveGroupMemberAsync(
            GroupMember.Create("tenant-groups", "junior-devs", "user-1", Now),
            CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var memberships = await users.GetEffectiveGroupMembershipsAsync(
            "tenant-groups",
            "user-1",
            CancellationToken.None);

        Assert.Contains("junior-devs", memberships);
        Assert.Contains("devs", memberships);
        Assert.Contains("engineering", memberships);
    }

    [PostgresFact]
    public async Task The_memberships_of_another_tenant_are_not_returned()
    {
        using var host = new IntegrationTestHost();
        var users = host.Get<IUserGroupRepository>();

        // The group of the other tenant, and a parent that belongs to this tenant: the
        // parent chain must not cross the boundary.
        await users.SaveGroupAsync(
            Group.Create("shared-group", "tenant-groups-b", "Shared", parentGroupId: "tenant-a-parent"),
            CancellationToken.None);
        await users.SaveGroupAsync(
            Group.Create("tenant-a-parent", "tenant-groups-a", "Parent"),
            CancellationToken.None);
        await users.SaveUserAsync(
            User.Create("shared-user", "sub-1", "shared-user", "shared@example.test", "Shared User", "tenant-groups-b"),
            CancellationToken.None);
        await users.SaveGroupMemberAsync(
            GroupMember.Create("tenant-groups-b", "shared-group", "shared-user", Now),
            CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The membership belongs to the group of the other tenant.
        var memberships = await users.ListMembershipsAsync("tenant-groups-b", CancellationToken.None);

        Assert.Single(memberships);

        var notMine = await users.ListMembershipsAsync("tenant-groups-a", CancellationToken.None);

        Assert.Empty(notMine);

        // The effective membership of the tenant of the user does not include the group of
        // the other tenant.
        var effective = await users.GetEffectiveGroupMembershipsAsync(
            "tenant-groups-a",
            "shared-user",
            CancellationToken.None);

        Assert.Empty(effective);

        var own = await users.GetEffectiveGroupMembershipsAsync(
            "tenant-groups-b",
            "shared-user",
            CancellationToken.None);

        Assert.Contains("shared-group", own);

        // The parent chain does not leave the tenant.
        Assert.DoesNotContain("tenant-a-parent", own);
    }

    [PostgresFact]
    public async Task An_outbox_message_is_written_with_the_state_change()
    {
        using var host = new IntegrationTestHost();
        var outbox = host.Get<IOutboxWriter>();
        var context = host.Context;

        var message = OutboxMessage.Create(
            "WorkflowStartedEvent",
            "{\"instanceId\":\"42\"}",
            Now,
            "corr-4",
            "tenant-1");

        await outbox.EnqueueAsync(message, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var stored = await context.OutboxMessages.SingleAsync();

        Assert.Equal("WorkflowStartedEvent", stored.MessageType);
        Assert.Equal("Pending", stored.Status);
        Assert.Equal("corr-4", stored.CorrelationId);
    }

    [PostgresFact]
    public async Task An_audit_record_is_written_on_its_own_connection()
    {
        using var host = new IntegrationTestHost();
        var factory = host.Get<IDbContextFactory<Infrastructure.Persistence.WorkflowManagerDbContext>>();
        var writer = new AuditWriter(factory);

        await writer.WriteAsync(
            AuditEvent.Create(
                "tenant-1",
                "corr-5",
                "Workflow.Approval.Decide",
                "ApprovalTask",
                "task-1",
                AuditOutcome.Succeeded,
                Now,
                "user-1"),
            CancellationToken.None);

        await using var verification = await factory.CreateDbContextAsync(CancellationToken.None);
        var stored = await verification.AuditEvents.SingleAsync();

        Assert.Equal("Workflow.Approval.Decide", stored.Action);
        Assert.Equal("Succeeded", stored.Outcome);
    }

    [PostgresFact]
    public async Task The_definitions_of_the_tenant_are_read_a_page_at_a_time()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        foreach (var key in new[] { "alpha", "beta", "gamma", "delta", "epsilon" })
        {
            await repository.SaveDefinitionAsync(
                WorkflowDefinition.Create(key, 1, key, "d", "{}", "tenant-page", Now),
                CancellationToken.None);
        }

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var page = await repository.ListDefinitionsAsync(
            "tenant-page",
            new PageRequest(2, 2),
            CancellationToken.None);

        // The second page of two rows: the third and the fourth definition.
        Assert.Equal(2, page.Count);
        Assert.Equal("delta", page[0].Key);
        Assert.Equal("epsilon", page[1].Key);

        // The store knows how many there are, so the caller knows how many pages there are.
        Assert.Equal(5, await repository.CountDefinitionsAsync("tenant-page", CancellationToken.None));
    }

    [PostgresFact]
    public async Task A_page_beyond_the_last_one_is_empty()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        await repository.SaveDefinitionAsync(
            WorkflowDefinition.Create("only-one", 1, "Only one", "d", "{}", "tenant-page", Now),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var page = await repository.ListDefinitionsAsync(
            "tenant-page",
            new PageRequest(100, 50),
            CancellationToken.None);

        Assert.Empty(page);
        Assert.Equal(1, await repository.CountDefinitionsAsync("tenant-page", CancellationToken.None));
    }

    [PostgresFact]
    public async Task The_gates_of_the_user_and_of_the_groups_are_read_with_one_query()
    {
        var interceptor = new CountingCommandInterceptor();

        using var host = new IntegrationTestHost(interceptor);

        var definitions = host.Get<IWorkflowRepository>();
        var approvals = host.Get<IApprovalRepository>();

        var definition = WorkflowDefinition.Create("gate-definition", 1, "G", "d", "{}", "tenant-gate", Now);
        await definitions.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-gate", null, null, Now);
        instance.Start(Now);
        await definitions.SaveInstanceAsync(instance, CancellationToken.None);

        // One gate for the user and one for a group the user belongs to.
        await approvals.SaveAsync(
            ApprovalTask.Request(instance.Id, "own", "user-1", null, Now, null),
            CancellationToken.None);
        await approvals.SaveAsync(
            ApprovalTask.Request(instance.Id, "group", null, "devs", Now, null),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        interceptor.Reset();

        var pending = await approvals.ListPendingForUserAndGroupsAsync(
            "tenant-gate",
            "user-1",
            ["devs", "seniors"],
            new PageRequest(1, 50),
            CancellationToken.None);

        Assert.Equal(2, pending.Count);

        // The groups are part of the question: one query, and not one query per group.
        Assert.Equal(1, interceptor.Commands);
    }

    [PostgresFact]
    public async Task The_gates_of_another_tenant_are_not_read()
    {
        using var host = new IntegrationTestHost();
        var approvals = host.Get<IApprovalRepository>();
        var definitions = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create("other-tenant", 1, "O", "d", "{}", "tenant-other", Now);
        await definitions.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-other", null, null, Now);
        instance.Start(Now);
        await definitions.SaveInstanceAsync(instance, CancellationToken.None);

        await approvals.SaveAsync(
            ApprovalTask.Request(instance.Id, "own", "user-1", null, Now, null),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var pending = await approvals.ListPendingForUserAndGroupsAsync(
            "tenant-gate",
            "user-1",
            ["devs"],
            new PageRequest(1, 50),
            CancellationToken.None);

        Assert.Empty(pending);
    }

    public async Task A_write_that_is_flushed_but_not_committed_leaves_no_row()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create(
            "v-rollback-definition",
            1,
            "V",
            "d",
            "{}",
            "tenant-rollback",
            Now);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-rollback", null, null, Now);
        instance.Start(Now);

        await repository.SaveInstanceAsync(instance, CancellationToken.None);

        // The row is written, but the request does not go through.
        await host.Get<IUnitOfWork>().FlushAsync(CancellationToken.None);

        // The scope ends without a commit: the unit of work undoes the write.
        await ((IAsyncDisposable)host.Get<IUnitOfWork>()).DisposeAsync();

        await using var verification = await host.Get<IDbContextFactory<Infrastructure.Persistence.WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        Assert.Empty(await verification.WorkflowInstances.ToListAsync());
    }

    [PostgresFact]
    public async Task A_gate_that_was_decided_by_another_request_is_not_decided_again()
    {
        using var host = new IntegrationTestHost();
        var definitions = host.Get<IWorkflowRepository>();
        var approvals = host.Get<IApprovalRepository>();

        var definition = WorkflowDefinition.Create("v-gate-definition", 1, "V", "d", "{}", "tenant-gate", Now);
        await definitions.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-gate", null, null, Now);
        instance.Start(Now);
        await definitions.SaveInstanceAsync(instance, CancellationToken.None);

        var task = ApprovalTask.Request(instance.Id, "review", "user-1", null, Now, null);
        await approvals.SaveAsync(task, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // Two requests read the same gate.
        using var first = host.CreateScope();
        using var second = host.CreateScope();

        var firstApprovals = first.ServiceProvider.GetRequiredService<IApprovalRepository>();
        var secondApprovals = second.ServiceProvider.GetRequiredService<IApprovalRepository>();

        var inFirst = await firstApprovals.GetAsync(task.Id, CancellationToken.None);
        var inSecond = await secondApprovals.GetAsync(task.Id, CancellationToken.None);

        // The first request decides the gate and commits.
        inFirst!.Approve("user-1", "looks right", Now, instance.TenantId, instance.CorrelationId);
        await firstApprovals.SaveAsync(inFirst, CancellationToken.None);
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The second request decides what it read before the first one committed: the
        // decision is refused instead of overwriting the decision of the first one.
        inSecond!.Approve("user-2", "looks wrong", Now, instance.TenantId, instance.CorrelationId);
        await secondApprovals.SaveAsync(inSecond, CancellationToken.None);

        await Assert.ThrowsAsync<WorkflowConcurrencyException>(() =>
            second.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None));

        await using var verification = await host.Get<IDbContextFactory<Infrastructure.Persistence.WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        var stored = await verification.ApprovalTasks.SingleAsync();

        Assert.Equal("Approved", stored.Status);
        Assert.Equal("user-1", stored.DecidedByUserId);
    }

    [PostgresFact]
    public async Task The_id_of_an_audit_record_survives_a_round_trip()
    {
        using var host = new IntegrationTestHost();

        var record = AuditEvent.Create(
            "tenant-1",
            "corr-1",
            "Workflow.Instance.Start",
            "WorkflowInstance",
            "instance-1",
            AuditOutcome.Succeeded,
            Now,
            "user-1");

        await host.Get<IAuditWriter>().WriteAsync(record, CancellationToken.None);

        var read = await host.Get<IAuditReader>().ListAsync(
            "tenant-1",
            new PageRequest(1, 10),
            CancellationToken.None);

        var stored = Assert.Single(read);
        Assert.Equal(record.EventId, stored.EventId);
        Assert.Equal("corr-1", stored.CorrelationId);
        Assert.Equal("user-1", stored.ActorUserId);
    }

    [PostgresFact]
    public async Task A_group_the_user_was_taken_out_of_is_pruned()
    {
        using var host = new IntegrationTestHost();
        var users = host.Get<IUserGroupRepository>();

        await users.SaveUserAsync(
            User.Create("user-1", "subject-1", "fekry", "fekry@example.test", "Fekry", "tenant-1"),
            CancellationToken.None);
        await users.SaveGroupAsync(Group.Create("group-1", "tenant-1", "One"), CancellationToken.None);
        await users.SaveGroupAsync(Group.Create("group-2", "tenant-1", "Two"), CancellationToken.None);

        await users.ReplaceUserMembershipsAsync(
            "tenant-1",
            "user-1",
            ["group-1", "group-2"],
            Now,
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        await users.ReplaceUserMembershipsAsync(
            "tenant-1",
            "user-1",
            ["group-1"],
            Now,
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var memberships = await users.ListMembershipsAsync("tenant-1", CancellationToken.None);

        var membership = Assert.Single(memberships);
        Assert.Equal("group-1", membership.GroupId);
    }

    [PostgresFact]
    public async Task A_role_that_was_taken_away_is_pruned()
    {
        using var host = new IntegrationTestHost();
        var users = host.Get<IUserGroupRepository>();

        await users.SaveUserAsync(
            User.Create("user-1", "subject-1", "fekry", "fekry@example.test", "Fekry", "tenant-1"),
            CancellationToken.None);

        await users.ReplaceUserRolesAsync(
            "tenant-1",
            "user-1",
            ["Workflow.Admin", "Workflow.Auditor"],
            Now,
            CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        await users.ReplaceUserRolesAsync(
            "tenant-1",
            "user-1",
            ["Workflow.Admin"],
            Now,
            CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var roles = await users.ListUserRolesAsync("tenant-1", ["user-1"], CancellationToken.None);

        var role = Assert.Single(roles);
        Assert.Equal("Workflow.Admin", role.RoleId);
    }
}
