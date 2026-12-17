using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The job that checks the service level of the workflows: a workflow that passed its
/// service level and nobody moved it on is reported to the clients of its tenant.
/// </summary>
public class SlaCheckJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static WorkflowDefinition DefinitionWithServiceLevel() =>
        WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            Now,
            serviceLevel: TimeSpan.FromMinutes(30));

    private static WorkflowInstance OverdueInstance(TestHost host)
    {
        var definition = DefinitionWithServiceLevel();
        host.Workflows.Definitions[definition.Id] = definition;

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: "corr-sla",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: Now);

        instance.Start(Now);

        host.Workflows.Instances[instance.Id] = instance;

        return instance;
    }

    [Fact]
    public async Task A_workflow_that_passed_its_service_level_is_reported()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var instance = OverdueInstance(host);

        // The clock of the test is an hour after the start: the workflow was due half an
        // hour after it began.
        var handler = new SlaCheckJobHandler(
            host.Workflows,
            host.Get<IUnitOfWork>(),
            host.Get<DomainEventOutbox>(),
            new LateClock());

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.NotNull(instance.OverdueReportedAtUtc);

        var raised = Assert.Single(
            host.Outbox.Messages,
            message => message.MessageType == nameof(WorkflowOverdueEvent));

        Assert.Contains("\"instanceId\"", raised.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_workflow_is_reported_once()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var instance = OverdueInstance(host);

        var handler = new SlaCheckJobHandler(
            host.Workflows,
            host.Get<IUnitOfWork>(),
            host.Get<DomainEventOutbox>(),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);
        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        // The check runs again and again, and nobody wants the same alert twice.
        Assert.Single(
            host.Outbox.Messages,
            message => message.MessageType == nameof(WorkflowOverdueEvent));
        Assert.NotNull(instance.OverdueReportedAtUtc);
    }

    [Fact]
    public async Task A_workflow_that_is_not_due_is_not_reported()
    {
        using var host = new TestHost();
        _ = host.Actor;

        OverdueInstance(host);

        // The clock of the test is the moment the workflow began: it is not due yet.
        var handler = new SlaCheckJobHandler(
            host.Workflows,
            host.Get<IUnitOfWork>(),
            host.Get<DomainEventOutbox>(),
            new FakeClock(Now));

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        Assert.DoesNotContain(
            host.Outbox.Messages,
            message => message.MessageType == nameof(WorkflowOverdueEvent));
    }

    private sealed class LateClock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddHours(1);
    }
}
