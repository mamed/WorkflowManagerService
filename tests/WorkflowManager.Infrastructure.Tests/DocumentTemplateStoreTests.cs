using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The store of the studio of the templates, against the real database: the lock of a
/// document that is rendered is claimed by one officer only, and the number of a version
/// is given to one request at a time.
/// </summary>
public class DocumentTemplateStoreTests
{
    private const string TenantId = "tenant-1";

    private static readonly DateTimeOffset Now = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task Two_officers_never_both_hold_the_lock_of_a_document()
    {
        using var host = new IntegrationTestHost();

        // The two claims stand for two requests: they have their own scope and their own
        // connection, and they arrive at the same time.
        var gate = new TaskCompletionSource();
        var ready = 0;

        async Task<bool> ClaimAsync(string holder)
        {
            if (Interlocked.Increment(ref ready) == 2)
            {
                gate.SetResult();
            }

            await gate.Task;

            return await ClaimInScopeAsync(host, holder);
        }

        var claims = await Task.WhenAll(ClaimAsync("officer-1"), ClaimAsync("officer-2"));

        // The claim is one statement: exactly one officer holds the lock, and the other
        // one is told that the document is held (A-18).
        Assert.Single(claims, claimed => claimed);

        var held = await host.Context.RenderedDocumentLocks
            .AsNoTracking()
            .Where(row => row.TenantId == TenantId && row.DocumentId == "document-1")
            .SingleAsync();

        Assert.Contains(held.HolderUserId, new[] { "officer-1", "officer-2" });
    }

    [PostgresFact]
    public async Task A_claim_that_is_not_committed_leaves_no_lock()
    {
        using var host = new IntegrationTestHost();

        using (var scope = host.CreateScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var locks = scope.ServiceProvider.GetRequiredService<IDocumentRenderLockRepository>();

            await unitOfWork.FlushAsync(CancellationToken.None);

            var held = await locks.TryClaimAsync(
                new DocumentRenderLockClaim(
                    TenantId,
                    "document-1",
                    "officer-1",
                    Now,
                    Now.AddMinutes(15)),
                CancellationToken.None);

            Assert.NotNull(held);

            // The request does not go through: the scope ends, and the transaction is
            // rolled back.
        }

        var rows = await host.Context.RenderedDocumentLocks
            .AsNoTracking()
            .Where(row => row.TenantId == TenantId && row.DocumentId == "document-1")
            .ToListAsync();

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task Two_requests_get_two_different_numbers_of_a_version()
    {
        using var host = new IntegrationTestHost();

        var template = await CreateTemplateAsync(host);

        // The two requests stand for two officers that write a version of the same
        // template at the same time.
        var gate = new TaskCompletionSource();
        var ready = 0;

        async Task<int> WriteAsync(string author)
        {
            if (Interlocked.Increment(ref ready) == 2)
            {
                gate.SetResult();
            }

            await gate.Task;

            return await WriteVersionInScopeAsync(host, template.Id, author);
        }

        var numbers = await Task.WhenAll(WriteAsync("officer-1"), WriteAsync("officer-2"));

        // The number of a version is unique for a template: the two requests are given
        // two different numbers, and not one.
        Assert.Equal(2, numbers.Distinct().Count());
        Assert.Equal([1, 2], numbers.OrderBy(number => number).ToArray());

        var rows = await host.Context.DocumentTemplateVersions
            .AsNoTracking()
            .Where(version => version.TenantId == TenantId && version.TemplateId == template.Id)
            .OrderBy(version => version.VersionNumber)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal([1, 2], rows.Select(row => row.VersionNumber).ToArray());
    }

    /// <summary>
    /// Claims the lock of the document in a scope of its own, so two claims can run at
    /// the same time.
    /// </summary>
    private static async Task<bool> ClaimInScopeAsync(IntegrationTestHost host, string holder)
    {
        using var scope = host.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var locks = scope.ServiceProvider.GetRequiredService<IDocumentRenderLockRepository>();

        await unitOfWork.FlushAsync(CancellationToken.None);

        var held = await locks.TryClaimAsync(
            new DocumentRenderLockClaim(
                TenantId,
                "document-1",
                holder,
                Now,
                Now.AddMinutes(15)),
            CancellationToken.None);

        await unitOfWork.CommitAsync(CancellationToken.None);

        return held is not null;
    }

    /// <summary>Drafts a template and returns it.</summary>
    private static async Task<DocumentTemplate> CreateTemplateAsync(IntegrationTestHost host)
    {
        using var scope = host.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var repository = scope.ServiceProvider.GetRequiredService<IDocumentTemplateRepository>();

        var template = DocumentTemplate.Create(
            TenantId,
            "letter-1",
            "خطاب",
            "Letter",
            DocumentTemplateKind.Docx,
            CorrespondenceClassification.Normal,
            "officer-1",
            Now);

        await repository.AddAsync(template, CancellationToken.None);

        await unitOfWork.CommitAsync(CancellationToken.None);

        return template;
    }

    /// <summary>
    /// Writes the next version of the template in a scope of its own, so two versions can
    /// be written at the same time.
    /// </summary>
    private static async Task<int> WriteVersionInScopeAsync(
        IntegrationTestHost host,
        Guid templateId,
        string author)
    {
        using var scope = host.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var versions = scope.ServiceProvider.GetRequiredService<IDocumentTemplateVersionRepository>();

        // The transaction of the request is open before the number is taken: the lock of
        // the template is held until the transaction ends.
        await unitOfWork.FlushAsync(CancellationToken.None);

        var number = await versions.NextVersionNumberAsync(templateId, TenantId, CancellationToken.None);

        var version = DocumentTemplateVersion.Create(
            TenantId,
            templateId,
            number,
            $"av-clean/normal/letter/v{number}.docx",
            "abc123",
            ["subject"],
            CorrespondenceClassification.Normal,
            author,
            Now);

        await versions.AddAsync(version, CancellationToken.None);

        await unitOfWork.CommitAsync(CancellationToken.None);

        return number;
    }
}
