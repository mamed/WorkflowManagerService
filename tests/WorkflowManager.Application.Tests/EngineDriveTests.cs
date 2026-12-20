using WorkflowManager.Application.Approvals;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The platform commits its decision first and drives the engine afterwards.
/// </summary>
public class EngineDriveTests
{
    private static void Allow(TestHost host)
    {
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceAdvance);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowApprovalRequest);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowApprovalDecide);
    }

    private static WorkflowDefinition AddDefinition(TestHost host)
    {
        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            TestHost.Now);

        host.Workflows.Definitions[definition.Id] = definition;
        return definition;
    }

    private static async Task<Guid> StartInstanceAsync(TestHost host)
    {
        var definition = AddDefinition(host);
        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        return started.InstanceId;
    }

    private static async Task<Guid> GateAsync(TestHost host, Guid instanceId)
    {
        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        return requested.ApprovalTaskId;
    }

    private static IWorkflowJobHandler SyncJob(TestHost host) =>
        host.Get<IEnumerable<IWorkflowJobHandler>>()
            .Single(handler => handler.JobName == WorkflowJobNames.EngineSync);

    /// <summary>
    /// Makes the drive of the platform old enough for the job to repair it.
    /// </summary>
    /// <remarks>
    /// The job leaves a drive that was asked for a moment ago to the request that asked
    /// for it: the request may still be driving the engine, and a job that drives the
    /// engine again in the middle of that drive runs the step twice. A drive that is old
    /// enough belongs to a request that is gone.
    /// </remarks>
    private static void AgeTheDrive(TestHost host)
    {
        var clock = (FakeClock)host.Get<IClock>();

        clock.UtcNow += TimeSpan.FromMinutes(10);
    }

    [Fact]
    public async Task The_decision_of_the_platform_is_committed_before_the_engine_is_driven()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        host.Engine.CommitCount = () => host.UnitOfWork.Commits;

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        // The engine was driven after the platform had committed its decision: the count
        // of the commits is at least one when the engine was driven.
        Assert.NotEmpty(host.Engine.CommitsAtDrive);
        Assert.True(
            host.Engine.CommitsAtDrive[0] >= 1,
            "The engine was driven before the platform had committed its decision.");
    }

    [Fact]
    public async Task A_drive_that_fails_leaves_the_platform_committed_and_the_drive_open()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        // The engine does not do what the platform asks for.
        host.Engine.DriveFails = true;

        var approved = await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        // The decision of the platform is a fact: the request does not fail.
        Assert.Equal(ApprovalStatus.Approved, approved.Status);
        Assert.True(host.UnitOfWork.Commits >= 1);

        // The drive stays open: the workflow of the engine waits for a step that is not
        // coming, and the job of the platform drives it again.
        var drive = host.Workflows.Instances[instanceId].PendingDrive;
        Assert.NotNull(drive);
        Assert.Equal(EngineDriveAction.Resume, drive!.Action);
    }

    [Fact]
    public async Task The_job_drives_the_engine_again_when_the_drive_never_happened()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        host.Engine.DriveFails = true;

        await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        // The engine works again.
        host.Engine.DriveFails = false;
        host.Engine.Calls.Clear();

        AgeTheDrive(host);

        await SyncJob(host).ExecuteAsync(
            new Dictionary<string, string?> { ["batchSize"] = "10" },
            CancellationToken.None);

        Assert.Contains($"resume:{instanceId}:approved", host.Engine.Calls);
        Assert.Null(host.Workflows.Instances[instanceId].PendingDrive);
    }

    [Fact]
    public async Task The_job_writes_the_outcome_when_the_drive_happened_and_was_not_written()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        host.Engine.DriveFails = true;

        await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        // The engine did what the platform asked for, but the outcome was never written:
        // the engine's workflow was written since the drive was asked for.
        host.Engine.DriveFails = false;
        host.Engine.Outcome = EngineOutcome.Completed;
        host.Engine.State = host.Engine.State! with
        {
            Status = EngineExecutionStatus.Completed,
            UpdatedAtUtc = host.Engine.State!.UpdatedAtUtc?.AddMinutes(5),
        };
        host.Engine.Calls.Clear();

        AgeTheDrive(host);

        await SyncJob(host).ExecuteAsync(
            new Dictionary<string, string?> { ["batchSize"] = "10" },
            CancellationToken.None);

        // The engine is not driven again - it would run the step twice - and the platform
        // follows the engine.
        Assert.DoesNotContain($"resume:{instanceId}:approved", host.Engine.Calls);
        Assert.Equal(WorkflowStatus.Completed, host.Workflows.Instances[instanceId].Status);
        Assert.Null(host.Workflows.Instances[instanceId].PendingDrive);
    }

    [Fact]
    public async Task The_job_closes_the_drive_of_an_engine_that_has_no_workflow()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        host.Engine.DriveFails = true;

        await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        // The engine has no workflow for the instance: there is nothing to drive.
        host.Engine.DriveFails = false;
        host.Engine.State = null;
        host.Engine.Calls.Clear();

        AgeTheDrive(host);

        await SyncJob(host).ExecuteAsync(
            new Dictionary<string, string?> { ["batchSize"] = "10" },
            CancellationToken.None);

        Assert.Null(host.Workflows.Instances[instanceId].PendingDrive);
        Assert.Equal(WorkflowStatus.Running, host.Workflows.Instances[instanceId].Status);
    }

    [Fact]
    public async Task The_job_leaves_a_drive_that_was_asked_for_moments_ago_to_the_request_that_asked_for_it()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        host.Engine.DriveFails = true;

        await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        // The engine works again, but the request that asked for the drive may still be
        // working on it.
        host.Engine.DriveFails = false;
        host.Engine.Calls.Clear();

        await SyncJob(host).ExecuteAsync(
            new Dictionary<string, string?> { ["batchSize"] = "10" },
            CancellationToken.None);

        // The engine is not driven again: the step would run twice, and the row of the
        // workflow would be taken away from the request that owns it.
        Assert.DoesNotContain($"resume:{instanceId}:approved", host.Engine.Calls);
        Assert.NotNull(host.Workflows.Instances[instanceId].PendingDrive);
    }

    [Fact]
    public async Task The_window_of_the_job_can_be_set_by_the_deployment()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);

        var instanceId = await StartInstanceAsync(host);
        var gateId = await GateAsync(host, instanceId);

        host.Engine.DriveFails = true;

        await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = gateId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        host.Engine.DriveFails = false;
        host.Engine.Calls.Clear();

        // A deployment that waits no time at all repairs a drive at once - the window is
        // the deployment's business.
        await SyncJob(host).ExecuteAsync(
            new Dictionary<string, string?>
            {
                ["batchSize"] = "10",
                ["minimumDriveAgeSeconds"] = "0",
            },
            CancellationToken.None);

        Assert.Contains($"resume:{instanceId}:approved", host.Engine.Calls);
        Assert.Null(host.Workflows.Instances[instanceId].PendingDrive);
    }
}
