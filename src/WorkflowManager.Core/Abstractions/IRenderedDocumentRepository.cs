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
    /// Writes a record of a rendered document. The unit of work commits it.
    /// </summary>
    Task AddAsync(RenderedDocument document, CancellationToken cancellationToken);
}
