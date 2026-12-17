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
            host.Workflows,
            host.Engine,
            host.Get<IUnitOfWork>(),
            host.Get<DomainEventOutbox>(),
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
            host.Workflows,
            host.Engine,
            host.Get<IUnitOfWork>(),
            host.Get<DomainEventOutbox>(),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        Assert.Equal(ApprovalStatus.Pending, host.Approvals.Tasks[task.Id].Status);
        Assert.Equal(WorkflowStatus.WaitingForApproval, host.Workflows.Instances[instance.Id].Status);
    }

    /// <summary>The clock of the test is an hour after the start of the workflow.</summary>
    private sealed class LateClock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddHours(1);
    }
}
