using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Appends audit records.
/// </summary>
/// <remarks>
/// Audit records are written on their own connection, not in the transaction of the request
/// they describe. A request that is rolled back — a denied authorization, a failed
/// validation — must still leave an audit trail, and an audit record that is lost with the
/// request it describes is worth nothing.
/// </remarks>
public sealed class AuditWriter(IDbContextFactory<WorkflowManagerDbContext> contextFactory) : IAuditWriter
{
    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.AuditEvents.Add(auditEvent.ToEntity());
        await context.SaveChangesAsync(cancellationToken);
    }
}
