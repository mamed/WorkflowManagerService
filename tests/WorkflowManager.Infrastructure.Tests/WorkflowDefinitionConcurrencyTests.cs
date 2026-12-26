using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// A definition of a custom workflow is written by the people who work on it, and two of
/// them may write it at the same time. The write that loses the race is refused: it does
/// not overwrite the change of the other one.
/// </summary>
public class WorkflowDefinitionConcurrencyTests
{
    private const string TenantId = "tenant-1";

    [PostgresFact]
    public async Task A_write_that_lost_the_race_against_another_request_is_refused()
    {
        using var host = new IntegrationTestHost();

        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Draft(
            "The definition",
            [WorkflowActivity.Create("Timer", "the wait")],
            "the-author",
            TenantId,
            DateTimeOffset.UtcNow);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // Two requests read the same draft.
        using var otherScope = host.CreateScope();

        var otherRepository = otherScope.ServiceProvider.GetRequiredService<IWorkflowRepository>();

        var mine = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);
        var theirs = await otherRepository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        Assert.NotNull(mine);
        Assert.NotNull(theirs);

        // Both of them change the draft.
        mine!.EditDraft(null, "The name of the first one");
        theirs!.EditDraft(null, "The name of the second one");

        await repository.SaveDefinitionAsync(mine, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        // The second write is refused: the row moved under it.
        await otherRepository.SaveDefinitionAsync(theirs, CancellationToken.None);

        await Assert.ThrowsAsync<WorkflowConcurrencyException>(async () =>
            await otherScope.ServiceProvider
                .GetRequiredService<IUnitOfWork>()
                .CommitAsync(CancellationToken.None));

        // The change of the first one is the one that is there.
        var stored = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        Assert.Equal("The name of the first one", stored!.Name);
    }

    [PostgresFact]
    public async Task The_token_of_the_row_advances_with_every_write()
    {
        using var host = new IntegrationTestHost();

        var repository = host.Get<IWorkflowRepository>();

        var definition = WorkflowDefinition.Draft(
            "The definition",
            [WorkflowActivity.Create("Timer", "the wait")],
            "the-author",
            TenantId,
            DateTimeOffset.UtcNow);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var first = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        // The token of the row before the write: the aggregate learns the new one.
        var before = first!.RowVersion;

        first.EditDraft(null, "Another name");

        await repository.SaveDefinitionAsync(first, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var second = await repository.GetDefinitionAsync(definition.Id, CancellationToken.None);

        // The token grows with every write, so a token names one write of the row.
        Assert.True(second!.RowVersion > before);
    }
}
