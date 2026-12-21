using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The job that ends the gates that waited for their deadline: the workflow that waits
/// for a decision that will never come has to end.
/// </summary>
public class ApprovalExpiryJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_gate_that_waited_for_its_deadline_is_expired_and_its_workflow_ends()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now);

        host.Workflows.Definitions[definition.Id] = definition;

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: "corr-expiry",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: Now);

        instance.Start(Now);

        var task = ApprovalTask.Request(
            instance.Id,
            "manager-signoff",
            "user-2",
            null,
            Now,
            expiresAtUtc: Now.AddMinutes(30));

        instance.RequestApproval(task, Now);

        host.Workflows.Instances[instance.Id] = instance;
        host.Approvals.Tasks[task.Id] = task;

        // The clock of the test is an hour after the deadline of the gate.
        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        // The gate is expired.
        Assert.Equal(ApprovalStatus.Expired, host.Approvals.Tasks[task.Id].Status);

        // The workflow it held has ended, with the reason.
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[instance.Id].Status);
        Assert.Contains("deadline", host.Workflows.Instances[instance.Id].FailureReason!, StringComparison.OrdinalIgnoreCase);

        // The workflow of the engine was stopped: it waits for a step that will never come.
        Assert.Contains(host.Engine.Calls, call => call.StartsWith($"cancel:{instance.Id}:"));

        // And the events of the platform carry it.
        Assert.Contains(
            host.Outbox.Messages,
            message => message.MessageType == nameof(WorkflowFailedEvent));
    }

    [Fact]
    public async Task A_gate_that_is_still_waiting_is_left_alone()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now);

        host.Workflows.Definitions[definition.Id] = definition;

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: "corr-expiry",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: Now);

        instance.Start(Now);

        var task = ApprovalTask.Request(
            instance.Id,
            "manager-signoff",
            "user-2",
            null,
            Now,
            expiresAtUtc: Now.AddHours(3));

        instance.RequestApproval(task, Now);

        host.Workflows.Instances[instance.Id] = instance;
        host.Approvals.Tasks[task.Id] = task;

        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        Assert.Equal(ApprovalStatus.Pending, host.Approvals.Tasks[task.Id].Status);
        Assert.Equal(WorkflowStatus.WaitingForApproval, host.Workflows.Instances[instance.Id].Status);
    }

    [Fact]
    public async Task Every_gate_of_the_batch_is_expired()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now);

        host.Workflows.Definitions[definition.Id] = definition;

        var first = Gate(definition, "first");
        var second = Gate(definition, "second");

        host.Workflows.Instances[first.Instance.Id] = first.Instance;
        host.Approvals.Tasks[first.Task.Id] = first.Task;

        host.Workflows.Instances[second.Instance.Id] = second.Instance;
        host.Approvals.Tasks[second.Task.Id] = second.Task;

        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        // Every gate of the batch is expired, and the workflow of every one of them ends.
        Assert.Equal(ApprovalStatus.Expired, host.Approvals.Tasks[first.Task.Id].Status);
        Assert.Equal(ApprovalStatus.Expired, host.Approvals.Tasks[second.Task.Id].Status);

        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[first.Instance.Id].Status);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[second.Instance.Id].Status);
    }

    /// <summary>The clock of the test is an hour after the start of the workflow.</summary>
    private sealed class LateClock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddHours(1);
    }

    [Fact]
    public async Task A_gate_that_cannot_be_expired_does_not_stop_the_gates_behind_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now);

        host.Workflows.Definitions[definition.Id] = definition;

        var first = Gate(definition, "first");
        var second = Gate(definition, "second");

        host.Workflows.Instances[first.Instance.Id] = first.Instance;
        host.Approvals.Tasks[first.Task.Id] = first.Task;

        host.Workflows.Instances[second.Instance.Id] = second.Instance;
        host.Approvals.Tasks[second.Task.Id] = second.Task;

        // The first gate cannot be written.
        host.Approvals.SaveFailures[first.Task.Id] = new InvalidOperationException("the row is locked");

        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        // The round reports the failure...
        var failure = await Assert.ThrowsAsync<AggregateException>(() =>
            handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None));

        Assert.Single(failure.InnerExceptions);

        // ...and the gate behind it is expired all the same.
        Assert.Equal(ApprovalStatus.Expired, host.Approvals.Tasks[second.Task.Id].Status);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[second.Instance.Id].Status);
    }

    [Fact]
    public async Task A_gate_whose_write_fails_does_not_stop_the_gates_behind_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now);

        host.Workflows.Definitions[definition.Id] = definition;

        var first = Gate(definition, "first");
        var second = Gate(definition, "second");

        host.Workflows.Instances[first.Instance.Id] = first.Instance;
        host.Approvals.Tasks[first.Task.Id] = first.Task;

        host.Workflows.Instances[second.Instance.Id] = second.Instance;
        host.Approvals.Tasks[second.Task.Id] = second.Task;

        // The write of the first gate loses the race against another request.
        host.Seed.Seed(new WorkflowConcurrencyException("the row was changed by another request"));

        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        // The round reports the failure of the first gate...
        var failure = await Assert.ThrowsAsync<AggregateException>(() =>
            handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None));

        Assert.Single(failure.InnerExceptions);
        Assert.IsType<WorkflowConcurrencyException>(failure.InnerExceptions[0]);

        // ...and the gate behind it is expired all the same: EngineDriveCoordinator commits
        // once with the open drive before cancelling the engine, and once after clearing it.
        Assert.Equal(1, host.Seed.FailedCommits);
        Assert.Equal(2, host.Seed.Commits);

        Assert.Equal(ApprovalStatus.Expired, host.Approvals.Tasks[second.Task.Id].Status);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[second.Instance.Id].Status);
    }

    [Fact]
    public async Task The_batch_of_the_gates_is_capped()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        await handler.ExecuteAsync(
            new Dictionary<string, string?> { ["batchSize"] = "100000" },
            CancellationToken.None);

        Assert.Equal(ApprovalExpiryJobHandler.MaxBatchSize, host.Approvals.LastBatchSize);
    }

    [Fact]
    public async Task A_cancel_failure_leaves_the_stop_drive_open_without_failing_the_round()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now);

        host.Workflows.Definitions[definition.Id] = definition;
        var (instance, task) = Gate(definition, "cancel-fails");
        host.Workflows.Instances[instance.Id] = instance;
        host.Approvals.Tasks[task.Id] = task;

        host.Engine.CancelFails = true;

        var handler = new ApprovalExpiryJobHandler(
            host.Approvals,
            host.Get<IJobItemScopeFactory>(),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        Assert.Equal(ApprovalStatus.Expired, host.Approvals.Tasks[task.Id].Status);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[instance.Id].Status);
        var drive = Assert.IsType<PendingEngineDrive>(host.Workflows.Instances[instance.Id].PendingDrive);
        Assert.Equal(EngineDriveAction.Stop, drive.Action);
    }

    private static (WorkflowInstance Instance, ApprovalTask Task) Gate(
        WorkflowDefinition definition,
        string name)
    {
        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: $"corr-{name}",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: Now);

        instance.Start(Now);

        var task = ApprovalTask.Request(
            instance.Id,
            "manager-signoff",
            "user-2",
            null,
            Now,
            expiresAtUtc: Now.AddMinutes(30));

        instance.RequestApproval(task, Now);

        return (instance, task);
    }
}
