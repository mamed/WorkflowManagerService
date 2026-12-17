using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The job that checks the service level of the workflows, against the real database.
/// </summary>
public class SlaCheckJobIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task A_workflow_that_is_late_is_reported_and_the_report_is_written()
    {
        using var host = new IntegrationTestHost();

        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create(
            "sla-definition",
            1,
            "SLA",
            "A workflow that runs late.",
            "{}",
            "tenant-sla",
            Now,
            serviceLevel: TimeSpan.FromMinutes(30));

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);

        var instance = WorkflowInstance.Create(definition, "user-1", "corr-sla", null, null, Now);
        instance.Start(Now);

        await repository.SaveInstanceAsync(instance, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var handler = new SlaCheckJobHandler(
            repository,
            host.Get<IUnitOfWork>(),
            new DomainEventOutbox(host.Get<IOutboxWriter>()),
            new LateClock());

        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        // The instance carries the report.
        await using var verification = await host
            .Get<IDbContextFactory<WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        var stored = await verification.WorkflowInstances.SingleAsync();

        Assert.NotNull(stored.OverdueReportedAtUtc);

        // And the report is an event of its own.
        var message = await verification.OutboxMessages
            .SingleAsync(message => message.MessageType == nameof(WorkflowOverdueEvent));

        Assert.Equal("Pending", message.Status);
        Assert.Contains("corr-sla", message.Payload, StringComparison.Ordinal);
    }

    /// <summary>The clock of the test is an hour after the start of the workflow.</summary>
    private sealed class LateClock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddHours(1);
    }
}
