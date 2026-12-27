using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the versions of the templates of the documents of the CMS (D17).
/// </summary>
/// <remarks>
/// The versions are **append-only**: a version that is approved is immutable, and a
/// change creates the next version. The store therefore writes a version once, and it
/// writes it again only when the approval of the version moves it.
/// </remarks>
public interface IDocumentTemplateVersionRepository
{
    /// <summary>
    /// The version of an identity, or nothing when there is none.
    /// </summary>
    Task<DocumentTemplateVersion?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The version of a number, or nothing when there is none.
    /// </summary>
    /// <remarks>
    /// The number of a version is unique for a template, and the render names the
    /// version it renders by its number.
    /// </remarks>
    Task<DocumentTemplateVersion?> FindByNumberAsync(
        Guid templateId,
        int version,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The versions of a template, the oldest first.
    /// </summary>
    /// <remarks>
    /// The read of a template carries the versions of it, and a template has few
    /// versions: they are all of them.
    /// </remarks>
    Task<IReadOnlyList<DocumentTemplateVersion>> ListForTemplateAsync(
        Guid templateId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// A page of the versions of a template, the oldest first.
    /// </summary>
    Task<DocumentTemplateVersionPage> PageForTemplateAsync(
        Guid templateId,
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// The number of the next version of a template.
    /// </summary>
    /// <remarks>
    /// The number of a version is unique for a template, and the store gives the number
    /// that is free: the first version of a template is the one, and every version after
    /// it is the one after the last.
    /// </remarks>
    Task<int> NextVersionNumberAsync(Guid templateId, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a version. The unit of work commits it.
    /// </summary>
    Task AddAsync(DocumentTemplateVersion version, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a version that was changed. The unit of work commits it.
    /// </summary>
    Task SaveAsync(DocumentTemplateVersion version, CancellationToken cancellationToken);
}

/// <summary>
/// One page of the versions of a template and the number of the versions behind it.
/// </summary>
/// <param name="Items">The versions of the page.</param>
/// <param name="Total">The number of the versions that match the question.</param>
public sealed record DocumentTemplateVersionPage(IReadOnlyList<DocumentTemplateVersion> Items, int Total);
