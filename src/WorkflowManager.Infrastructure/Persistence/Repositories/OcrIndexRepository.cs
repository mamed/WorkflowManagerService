using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the index of the clean text of the OCR of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction.
/// </remarks>
public sealed class OcrIndexRepository(WorkflowManagerDbContext context)
    : IOcrIndexRepository
{
    public async Task UpsertAsync(OcrIndexEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // The write is one statement: the row of the page is written, the searchable
        // vector is computed from the clean text, and the row of the same page is
        // replaced rather than duplicated. The statement is atomic, so a reader of the
        // index never sees the row without its vector.
        //
        // The folded text is **not** written: the database computes it with the same
        // function that folds the words of the query, so a write cannot set it to
        // something else.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $$"""
              INSERT INTO workflow_mgr.ocr_search_index
                ("Id", "TenantId", "CorrespondenceId", "AttachmentId", "PageNo", "Text", "Tsv", "Classification", "UpdatedAtUtc")
              VALUES
                ({{entry.Id}}, {{entry.TenantId}}, {{entry.CorrespondenceId}}, {{entry.AttachmentId}}, {{entry.PageNo}}, {{entry.Text}},
                 to_tsvector('simple', workflow_mgr.normalize_arabic({{entry.Text}})),
                 {{entry.Classification.ToWire()}}, {{entry.UpdatedAtUtc}})
              ON CONFLICT ("TenantId", "CorrespondenceId", "AttachmentId", "PageNo")
              DO UPDATE SET
                "Text" = EXCLUDED."Text",
                "Tsv" = EXCLUDED."Tsv",
                "Classification" = EXCLUDED."Classification",
                "UpdatedAtUtc" = EXCLUDED."UpdatedAtUtc"
              """,
            cancellationToken);
    }
}
