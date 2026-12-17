using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Implemented by an upper domain system to contribute access control entries for resources
/// the platform does not model, for example a "Project" scope that sits above a workflow
/// instance. The entries are merged into the scope chain before evaluation.
/// </summary>
public interface IAclExtensionProvider
{
    Task<IReadOnlyList<DomainAclEntry>> GetDomainEntriesAsync(
        DomainAclQuery query,
        CancellationToken cancellationToken);
}

/// <summary>
/// What the platform asks an extension provider about.
/// </summary>
public sealed record DomainAclQuery
{
    public string UserId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public PermissionKey PermissionKey { get; init; } = null!;

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    public ResourceScope Scope { get; init; }
}

/// <summary>
/// An access control entry contributed by an upper domain system.
/// </summary>
public sealed record DomainAclEntry
{
    public SubjectType SubjectType { get; init; }

    public string SubjectId { get; init; } = string.Empty;

    public PermissionKey PermissionKey { get; init; } = null!;

    public AclEffect Effect { get; init; }

    public int Precedence { get; init; }
}
