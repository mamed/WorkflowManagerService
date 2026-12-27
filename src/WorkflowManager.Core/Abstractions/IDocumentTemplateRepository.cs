using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the templates of the documents of the CMS (D17).
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the template and the record of its movement land
/// together.
/// </remarks>
public interface IDocumentTemplateRepository
{
    /// <summary>
    /// The template of an identity, or nothing when there is none.
    /// </summary>
    Task<DocumentTemplate?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// A page of the templates of the tenant.
    /// </summary>
    /// <param name="tenantId">The tenant the templates belong to.</param>
    /// <param name="levels">
    /// The levels of the templates that are part of the page, as the store writes them.
    /// </param>
    /// <param name="page">The page that is asked for.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<DocumentTemplatePage> ListAsync(
        string tenantId,
        IReadOnlyList<string> levels,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a template. The unit of work commits it.
    /// </summary>
    Task AddAsync(DocumentTemplate template, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a template that was changed. The unit of work commits it.
    /// </summary>
    Task SaveAsync(DocumentTemplate template, CancellationToken cancellationToken);
}

/// <summary>
/// One page of templates and the number of the templates behind it.
/// </summary>
/// <param name="Items">The templates of the page.</param>
/// <param name="Total">The number of the templates that match the question.</param>
public sealed record DocumentTemplatePage(IReadOnlyList<DocumentTemplate> Items, int Total);
