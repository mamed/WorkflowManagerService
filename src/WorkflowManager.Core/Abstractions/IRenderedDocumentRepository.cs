using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the records of the documents that were rendered (D36, A-18).
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the record of the rendering and the record of its
/// movement land together.
/// </remarks>
public interface IRenderedDocumentRepository
{
    /// <summary>
    /// The record of a rendered document, or nothing when the document was never
    /// rendered.
    /// </summary>
    /// <remarks>
    /// The record of the rendering is the platform's (D36), and it is what says the level
    /// of a document: the record of a signature inherits the level of the document it
    /// signs (§4.5), and the level of the document is the level of the template it was
    /// rendered from.
    /// </remarks>
    /// <param name="tenantId">The tenant the document belongs to.</param>
    /// <param name="documentId">The id of the document that was rendered.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<RenderedDocument?> FindByDocumentIdAsync(
        string tenantId,
        string documentId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a record of a rendered document. The unit of work commits it.
    /// </summary>
    Task AddAsync(RenderedDocument document, CancellationToken cancellationToken);
}
