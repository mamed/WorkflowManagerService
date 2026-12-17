using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Commits the changes tracked by the repositories of the current request.
/// </summary>
public sealed class UnitOfWork(WorkflowManagerDbContext context) : IUnitOfWork
{
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await context.SaveChangesAsync(cancellationToken);
    }
}
