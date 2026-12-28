using WorkflowManager.Core.GraphSpecs;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the GraphSpec templates of the AI (D6).
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System that the platform
/// stores: the templates, their versions and the history of their approvals. The store
/// never commits: the unit of work commits the whole request in one transaction, so the
/// template and the version it carries land together.
/// </remarks>
public interface IGraphSpecTemplateRepository
{
    /// <summary>
    /// The template of an identity, or nothing when there is none.
    /// </summary>
    Task<GraphSpecTemplate?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// A page of the templates of the tenant.
    /// </summary>
    /// <param name="tenantId">The tenant the templates belong to.</param>
    /// <param name="page">The page that is asked for.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<GraphSpecTemplatePage> ListAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a template and the first version of it. The unit of work commits them.
    /// </summary>
    Task AddAsync(GraphSpecTemplate template, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a template that was changed, and the version the change created.
    /// </summary>
    Task SaveAsync(GraphSpecTemplate template, CancellationToken cancellationToken);
}

/// <summary>
/// One page of templates and the number of the templates behind it.
/// </summary>
/// <param name="Items">The templates of the page.</param>
/// <param name="Total">The number of the templates that match the question.</param>
public sealed record GraphSpecTemplatePage(IReadOnlyList<GraphSpecTemplate> Items, int Total);
