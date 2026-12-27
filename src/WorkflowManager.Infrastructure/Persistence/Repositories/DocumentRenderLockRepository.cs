using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Holds the lock of a document that is rendered (A-18).
/// </summary>
/// <remarks>
/// The claim of the lock is **one statement**: the row is written only when nobody holds
/// the lock, when the officer that holds it claims it again, or when the lock that is
/// held is over. A claim that is refused writes no row, and the caller is told that the
/// document is held by another officer.
/// <para>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the lock and the record of the rendering land together — a rendering
/// that was refused leaves no lock behind.
/// </para>
/// </remarks>
public sealed class DocumentRenderLockRepository(WorkflowManagerDbContext context) : IDocumentRenderLockRepository
{
    public async Task<DocumentRenderLock?> TryClaimAsync(
        DocumentRenderLockClaim claim,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claim);

        // The name of the table is read from the model of the context: the configuration
        // of the table is the one place that names it, and a second place that named it
        // would be a second place that drifts.
        var entityType = context.Model.FindEntityType(typeof(RenderedDocumentLockEntity))
            ?? throw new InvalidOperationException("The table of the locks of the documents is not in the model of the context.");

        var table = entityType.GetTableName()
            ?? throw new InvalidOperationException("The table of the locks of the documents is not in the model of the context.");

        var schema = entityType.GetSchema();

        // The statement writes the row and takes the lock in one go: the conflict is
        // resolved by the database, so two officers that render the same document at the
        // same moment never both believe that they hold the lock. The condition of the
        // update is the rule of the lock: the officer that holds it may take it again,
        // and a lock that is over is no lock.
        var statement =
            $"INSERT INTO \"{schema}\".\"{table}\"" +
            " (\"TenantId\", \"DocumentId\", \"HolderUserId\", \"ExpiresAtUtc\", \"Version\")" +
            " VALUES ({0}, {1}, {2}, {3}, 1)" +
            " ON CONFLICT (\"TenantId\", \"DocumentId\") DO UPDATE" +
            " SET \"HolderUserId\" = EXCLUDED.\"HolderUserId\"," +
            " \"ExpiresAtUtc\" = EXCLUDED.\"ExpiresAtUtc\"," +
            $" \"Version\" = \"{table}\".\"Version\" + 1" +
            $" WHERE \"{table}\".\"HolderUserId\" = EXCLUDED.\"HolderUserId\"" +
            $" OR \"{table}\".\"ExpiresAtUtc\" <= {{4}}";

        var affected = await context.Database.ExecuteSqlRawAsync(
            statement,
            [
                claim.TenantId,
                claim.DocumentId,
                claim.HolderUserId,
                claim.ExpiresAtUtc,
                claim.Now,
            ],
            cancellationToken);

        if (affected != 1)
        {
            // The row was not written: another officer holds the lock of the document.
            return null;
        }

        return new DocumentRenderLock(
            claim.TenantId,
            claim.DocumentId,
            claim.HolderUserId,
            claim.ExpiresAtUtc);
    }

    public async Task<DocumentRenderLock?> FindAsync(
        string tenantId,
        string documentId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);

        var held = await context.RenderedDocumentLocks
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.TenantId == tenantId && candidate.DocumentId == documentId,
                cancellationToken);

        if (held is null)
        {
            return null;
        }

        return new DocumentRenderLock(held.TenantId, held.DocumentId, held.HolderUserId, held.ExpiresAtUtc);
    }
}
