using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The templates of the documents of the CMS, in memory: what the platform wrote and
/// what a caller may read back.
/// </summary>
public sealed class FakeDocumentTemplateRepository : IDocumentTemplateRepository
{
    public Dictionary<Guid, DocumentTemplate> Templates { get; } = [];

    public Task<DocumentTemplate?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Templates.TryGetValue(id, out var template))
        {
            return Task.FromResult<DocumentTemplate?>(null);
        }

        // The template of another tenant is not this one.
        return Task.FromResult<DocumentTemplate?>(
            string.Equals(template.TenantId, tenantId, StringComparison.Ordinal)
                ? template
                : null);
    }

    public Task<DocumentTemplatePage> ListAsync(
        string tenantId,
        IReadOnlyList<string> levels,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The studio shows the templates of the levels the caller may see: a template of
        // a level the caller may not see is left out of the page, and it is not counted.
        var all = Templates.Values
            .Where(template =>
                string.Equals(template.TenantId, tenantId, StringComparison.Ordinal) &&
                levels.Contains(template.Classification.ToWire(), StringComparer.Ordinal))
            .OrderByDescending(template => template.UpdatedAtUtc)
            .ThenByDescending(template => template.Id)
            .ToArray();

        return Task.FromResult(new DocumentTemplatePage(
            all.Skip(page.Offset).Take(page.PageSize).ToArray(),
            all.Length));
    }

    public Task AddAsync(DocumentTemplate template, CancellationToken cancellationToken)
    {
        Templates[template.Id] = template;

        return Task.CompletedTask;
    }

    public Task SaveAsync(DocumentTemplate template, CancellationToken cancellationToken)
    {
        Templates[template.Id] = template;

        return Task.CompletedTask;
    }
}

/// <summary>
/// The versions of the templates of the documents of the CMS, in memory.
/// </summary>
public sealed class FakeDocumentTemplateVersionRepository : IDocumentTemplateVersionRepository
{
    public Dictionary<Guid, DocumentTemplateVersion> Versions { get; } = [];

    public Task<DocumentTemplateVersion?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Versions.TryGetValue(id, out var version))
        {
            return Task.FromResult<DocumentTemplateVersion?>(null);
        }

        return Task.FromResult<DocumentTemplateVersion?>(
            string.Equals(version.TenantId, tenantId, StringComparison.Ordinal)
                ? version
                : null);
    }

    public Task<DocumentTemplateVersion?> FindByNumberAsync(
        Guid templateId,
        int version,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var found = Versions.Values.FirstOrDefault(candidate =>
            candidate.TemplateId == templateId &&
            candidate.Version == version &&
            string.Equals(candidate.TenantId, tenantId, StringComparison.Ordinal));

        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<DocumentTemplateVersion>> ListForTemplateAsync(
        Guid templateId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DocumentTemplateVersion> versions = Versions.Values
            .Where(version =>
                version.TemplateId == templateId &&
                string.Equals(version.TenantId, tenantId, StringComparison.Ordinal))
            .OrderBy(version => version.Version)
            .ToArray();

        return Task.FromResult(versions);
    }

    public Task<DocumentTemplateVersionPage> PageForTemplateAsync(
        Guid templateId,
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var all = Versions.Values
            .Where(version =>
                version.TemplateId == templateId &&
                string.Equals(version.TenantId, tenantId, StringComparison.Ordinal))
            .OrderBy(version => version.Version)
            .ToArray();

        return Task.FromResult(new DocumentTemplateVersionPage(
            all.Skip(page.Offset).Take(page.PageSize).ToArray(),
            all.Length));
    }

    public Task<int> NextVersionNumberAsync(Guid templateId, string tenantId, CancellationToken cancellationToken)
    {
        var last = Versions.Values
            .Where(version =>
                version.TemplateId == templateId &&
                string.Equals(version.TenantId, tenantId, StringComparison.Ordinal))
            .Select(version => (int?)version.Version)
            .Max();

        return Task.FromResult((last ?? 0) + 1);
    }

    public Task AddAsync(DocumentTemplateVersion version, CancellationToken cancellationToken)
    {
        Versions[version.Id] = version;

        return Task.CompletedTask;
    }

    public Task SaveAsync(DocumentTemplateVersion version, CancellationToken cancellationToken)
    {
        Versions[version.Id] = version;

        return Task.CompletedTask;
    }
}

/// <summary>
/// The records of the documents that were rendered, in memory.
/// </summary>
public sealed class FakeRenderedDocumentRepository : IRenderedDocumentRepository
{
    public Dictionary<Guid, RenderedDocument> Documents { get; } = [];

    public Task<RenderedDocument?> FindLatestForDocumentAsync(
        string documentId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var found = Documents.Values
            .Where(document =>
                string.Equals(document.DocumentId, documentId, StringComparison.Ordinal) &&
                string.Equals(document.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(document => document.RenderedAtUtc)
            .ThenByDescending(document => document.Id)
            .FirstOrDefault();

        return Task.FromResult(found);
    }

    public Task AddAsync(RenderedDocument document, CancellationToken cancellationToken)
    {
        Documents[document.Id] = document;

        return Task.CompletedTask;
    }
}
