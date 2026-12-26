using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The envelope of a definition of a custom workflow, against the real PostgreSQL: the
/// row carries the activities, the state, the hash and the publication of the
/// definition, and it carries them back unchanged.
/// </summary>
public class WorkflowDefinitionEnvelopeTests : IAsyncLifetime
{
    private const string TenantId = "tenant-envelope";

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_row_carries_the_envelope_of_the_definition()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Create(
            "the-key",
            1,
            "The definition",
            "The description",
            "{}",
            TenantId,
            DateTimeOffset.UtcNow);

        definition.Draft(
            [WorkflowActivity.Create("FlowDecision", "the branch")],
            "the-author",
            DateTimeOffset.UtcNow);

        definition.SubmitForApproval(DateTimeOffset.UtcNow);
        definition.Approve("the-approver", DateTimeOffset.UtcNow);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(WorkflowDefinitionStatus.Active, loaded!.Status);
        Assert.Single(loaded.Activities);
        Assert.Equal("FlowDecision", loaded.Activities[0].Type);
        Assert.Equal("the-author", loaded.Author);
        Assert.Equal("the-approver", loaded.Publication.ApprovedBy);
        Assert.Equal(definition.ContentSha256, loaded.ContentSha256);
    }

    [PostgresFact]
    public async Task A_definition_that_carries_no_envelope_is_read_as_it_was_written()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IWorkflowRepository>();

        // The definitions that were written before the envelope existed carry no
        // activities and no publication, and they are active.
        var definition = WorkflowDefinition.Create(
            "the-old-key",
            1,
            "The old definition",
            "The description",
            "{}",
            TenantId,
            DateTimeOffset.UtcNow);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(WorkflowDefinitionStatus.Active, loaded!.Status);
        Assert.Empty(loaded.Activities);
        Assert.True(loaded.IsActive);
    }
}
