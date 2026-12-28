using WorkflowManager.Core.GraphSpecs;

namespace WorkflowManager.Application.GraphSpecs;

/// <summary>
/// The template of a GraphSpec of the AI, as the administration of the CMS sees it.
/// </summary>
/// <param name="Id">The identity of the template.</param>
/// <param name="Name">The name of the template: it is the name of a graph of the catalogue.</param>
/// <param name="Version">The number of the version of the template.</param>
/// <param name="Status">The state of the current version of the template.</param>
/// <param name="Definition">The definition of the template, in the language of the GraphSpec.</param>
/// <param name="AuthorUserId">The author of the current version.</param>
/// <param name="ApproverUserId">The approver of the current version, when it was decided.</param>
/// <param name="ApprovedAtUtc">The moment the current version was approved, when it was.</param>
/// <param name="ContentSha256">The hash of the content: the version of the record.</param>
public sealed record GraphSpecTemplateView(
    Guid Id,
    string Name,
    int Version,
    string Status,
    string Definition,
    string AuthorUserId,
    string? ApproverUserId,
    DateTimeOffset? ApprovedAtUtc,
    string ContentSha256);

/// <summary>
/// The views of the group of the GraphSpec templates.
/// </summary>
public static class GraphSpecTemplateViews
{
    /// <summary>The template, as the administration of the CMS sees it.</summary>
    public static GraphSpecTemplateView Of(GraphSpecTemplate template) =>
        new(
            template.Id,
            template.Name,
            template.Version,
            template.Status.ToWire(),
            template.Definition,
            template.AuthorUserId,
            template.ApproverUserId,
            template.ApprovedAtUtc,
            template.ContentSha256);
}
