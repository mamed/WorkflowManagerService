using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The store of the records of the signatures, against the real database: the list
/// holds the records of the levels the caller may see, and the same signature is not
/// written twice.
/// </summary>
public class SignatureRecordStoreTests
{
    private const string TenantId = "tenant-1";

    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task The_list_holds_the_records_of_the_levels_the_caller_may_see()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, "document-1", "a1b2c3", CorrespondenceClassification.Normal);
        await WriteAsync(host, "document-1", "d4e5f6", CorrespondenceClassification.Secret);
        await WriteAsync(host, "document-2", "a7b8c9", CorrespondenceClassification.Normal);

        using var scope = host.CreateScope();

        var repository = scope.ServiceProvider.GetRequiredService<ISignatureRecordRepository>();

        var page = new PageRequest(1, 50);

        // The count of the list is the count of the caller: a record of a level the
        // caller may not see is neither listed nor counted (§4.5).
        var visible = await repository.ListByDocumentAsync(
            TenantId,
            "document-1",
            [CorrespondenceClassification.Normal],
            page,
            CancellationToken.None);

        Assert.Single(visible.Items);
        Assert.Equal(1, visible.Total);

        var all = await repository.ListByDocumentAsync(
            TenantId,
            "document-1",
            SignaturePolicy.AllLevels,
            page,
            CancellationToken.None);

        Assert.Equal(2, all.Items.Count);
        Assert.Equal(2, all.Total);

        // The records of another document are not in the list of this one.
        var other = await repository.ListByDocumentAsync(
            TenantId,
            "document-2",
            SignaturePolicy.AllLevels,
            page,
            CancellationToken.None);

        Assert.Single(other.Items);
        Assert.Equal(1, other.Total);
    }

    [PostgresFact]
    public async Task The_same_signature_is_not_written_twice()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, "document-1", "a1b2c3", CorrespondenceClassification.Normal);

        // The same bytes of the same document, signed the same way, are one signature
        // and not two: the uniqueness rule of the table refuses the second write.
        var failure = await Assert.ThrowsAsync<WorkflowConcurrencyException>(
            () => WriteAsync(host, "document-1", "a1b2c3", CorrespondenceClassification.Normal));

        Assert.Contains("uniqueness rule", failure.Message, StringComparison.Ordinal);

        using var scope = host.CreateScope();

        var rows = await scope.ServiceProvider.GetRequiredService<WorkflowManagerDbContext>()
            .SignatureRecords
            .AsNoTracking()
            .Where(record => record.TenantId == TenantId && record.DocumentId == "document-1")
            .ToListAsync();

        Assert.Single(rows);
    }

    /// <summary>
    /// Writes a record of a signature and commits it.
    /// </summary>
    private static async Task WriteAsync(
        IntegrationTestHost host,
        string documentId,
        string hash,
        CorrespondenceClassification classification)
    {
        using var scope = host.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var repository = scope.ServiceProvider.GetRequiredService<ISignatureRecordRepository>();

        var record = SignatureRecord.Create(
            TenantId,
            documentId,
            SignatureMethod.Pin,
            SignatureStatus.Valid,
            null,
            null,
            hash,
            classification,
            Now,
            "officer-1",
            [0x30, 0x0d, 0x02, 0x01, 0x05],
            Now);

        await repository.AddAsync(record, CancellationToken.None);

        await unitOfWork.CommitAsync(CancellationToken.None);
    }
}
