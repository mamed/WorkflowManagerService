using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the records of the signatures (D18, D51).
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the record of the signature and the record of the request land
/// together.
/// </remarks>
public sealed class SignatureRecordRepository(WorkflowManagerDbContext context) : ISignatureRecordRepository
{
    public async Task<SignatureRecord?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.SignatureRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                record => record.Id == id && record.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<SignatureRecordPage> ListByDocumentAsync(
        string tenantId,
        string documentId,
        IReadOnlyList<CorrespondenceClassification> levels,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(levels);

        var visible = levels.Select(level => level.ToWire()).ToArray();

        var query = context.SignatureRecords
            .AsNoTracking()
            .Where(record => record.TenantId == tenantId && record.DocumentId == documentId)
            .Where(record => visible.Contains(record.Classification));

        var total = await query.CountAsync(cancellationToken);

        var entities = await query
            .OrderByDescending(record => record.SignedAtUtc)
            .ThenByDescending(record => record.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new SignatureRecordPage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task<bool> ExistsAsync(
        string tenantId,
        string documentId,
        string renderedPdfSha256,
        SignatureMethod method,
        CancellationToken cancellationToken)
    {
        var wire = method.ToWire();

        return await context.SignatureRecords
            .AsNoTracking()
            .AnyAsync(
                record =>
                    record.TenantId == tenantId &&
                    record.DocumentId == documentId &&
                    record.RenderedPdfSha256 == renderedPdfSha256 &&
                    record.Method == wire,
                cancellationToken);
    }

    public async Task AddAsync(SignatureRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);

        await context.SignatureRecords.AddAsync(record.ToEntity(), cancellationToken);
    }
}
