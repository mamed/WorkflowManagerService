using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Commits the changes tracked by the repositories of the current request.
/// </summary>
public sealed class UnitOfWork(WorkflowManagerDbContext context) : IUnitOfWork
{
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException failure)
        {
            // The write lost the race against another request. It is refused instead of
            // overwriting the change of the other one.
            throw new WorkflowConcurrencyException(
                "The workflow was changed by another request while this one was working on it, " +
                "so the change was not written.",
                failure);
        }
    }
}
