using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WorkflowManager.Application.Jobs;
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
            host.Get<IServiceScopeFactory>(),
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

    [PostgresFact]
    public async Task A_workflow_whose_write_loses_the_race_does_not_stop_the_workflows_behind_it()
    {
        // The row of the first workflow is changed behind the back of the writer, so its
        // write loses the race against another request.
        var conflict = new ConcurrencyConflictInterceptor();

        using var host = new IntegrationTestHost(conflict);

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

        // The first workflow is due before the second one, so it is reported first.
        var first = WorkflowInstance.Create(definition, "user-1", "corr-first", null, null, Now.AddMinutes(-10));
        first.Start(Now.AddMinutes(-10));

        var second = WorkflowInstance.Create(definition, "user-1", "corr-second", null, null, Now);
        second.Start(Now);

        await repository.SaveInstanceAsync(first, CancellationToken.None);
        await repository.SaveInstanceAsync(second, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        conflict.Target(first.Id);

        var handler = new SlaCheckJobHandler(
            repository,
            host.Get<IServiceScopeFactory>(),
            new LateClock());

        // The round reports the failure of the first workflow...
        var failure = await Assert.ThrowsAsync<AggregateException>(() =>
            handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None));

        Assert.Single(failure.InnerExceptions);
        Assert.IsType<WorkflowConcurrencyException>(failure.InnerExceptions[0]);

        // ...and the workflow behind it is written all the same: the write of one workflow
        // does not leave the store behind it in a broken state.
        await using var verification = await host
            .Get<IDbContextFactory<WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        var stored = await verification.WorkflowInstances.SingleAsync(instance => instance.Id == second.Id);

        Assert.NotNull(stored.OverdueReportedAtUtc);

        var message = await verification.OutboxMessages
            .SingleAsync(message => message.MessageType == nameof(WorkflowOverdueEvent));

        Assert.Contains("corr-second", message.Payload, StringComparison.Ordinal);
    }

    /// <summary>The clock of the test is an hour after the start of the workflow.</summary>
    private sealed class LateClock : IClock
    {
        public DateTimeOffset UtcNow => Now.AddHours(1);
    }

    /// <summary>
    /// Changes the row of a workflow behind the back of the writer: the write of that
    /// workflow loses the race against another request.
    /// </summary>
    /// <remarks>
    /// The row is changed while the write is on its way: the token of the row has moved
    /// on, so the write finds no row of its own and the database refuses it.
    /// </remarks>
    private sealed class ConcurrencyConflictInterceptor : SaveChangesInterceptor
    {
        private Guid _target;
        private bool _bumped;

        /// <summary>The workflow whose row is changed.</summary>
        public void Target(Guid instanceId) => _target = instanceId;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!_bumped && _target != Guid.Empty)
            {
                _bumped = true;

                await BumpAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private async Task BumpAsync(CancellationToken cancellationToken)
        {
            await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE workflow_mgr.workflow_instances
                SET "RowVersion" = "RowVersion" + 1
                WHERE "Id" = @id
                """;
            command.Parameters.AddWithValue("id", _target);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
