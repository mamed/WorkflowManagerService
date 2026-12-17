namespace WorkflowManager.Client.Contracts.Security;

/// <summary>
/// The kind of subject an access control entry applies to.
/// </summary>
public enum SubjectType
{
    User = 0,
    Group = 1,
    SystemRole = 2,
}

/// <summary>
/// The effect of an access control entry. A deny always overrides an allow.
/// </summary>
public enum AclEffect
{
    Allow = 0,
    Deny = 1,
}

/// <summary>
/// The scope a permission is evaluated in.
/// </summary>
public enum ResourceScope
{
    Tenant = 0,
    WorkflowDefinition = 1,
    WorkflowInstance = 2,
    Step = 3,
    ApprovalTask = 4,
    Domain = 5,
}

/// <summary>
/// A set of access control entries scoped to one resource.
/// </summary>
public sealed record AccessControlListDto
{
    public Guid Id { get; init; }

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public ResourceScope Scope { get; init; }

    /// <summary>Whether the entries of the parent scope apply to this list.</summary>
    public bool InheritFromParent { get; init; }

    public IReadOnlyList<AccessControlEntryDto> Entries { get; init; } = [];
}

/// <summary>
/// One rule inside an access control list.
/// </summary>
public sealed record AccessControlEntryDto
{
    public Guid Id { get; init; }

    public SubjectType SubjectType { get; init; }

    public string SubjectId { get; init; } = string.Empty;

    public string PermissionKey { get; init; } = string.Empty;

    public AclEffect Effect { get; init; }

    public int Precedence { get; init; }
}

/// <summary>
/// Whether a list inherits the entries of its parent scope.
/// </summary>
public enum InheritanceMode
{
    Explicit = 0,
    Hierarchical = 1,
}

/// <summary>
/// Publishes an access control list.
/// </summary>
public sealed record SaveAccessControlListRequest
{
    public Guid? Id { get; init; }

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public ResourceScope Scope { get; init; }

    public InheritanceMode Inheritance { get; init; } = InheritanceMode.Explicit;

    public Guid? ParentAclId { get; init; }

    public IReadOnlyList<AccessControlEntryRequest> Entries { get; init; } = [];
}

/// <summary>
/// The answer of a published list: the list that was written and how many entries it
/// holds.
/// </summary>
public sealed record SaveAccessControlListResponse(Guid AclId, int EntryCount);

/// <summary>
/// One entry of an access control list.
/// </summary>
public sealed record AccessControlEntryRequest
{
    public SubjectType SubjectType { get; init; }

    public string SubjectId { get; init; } = string.Empty;

    public string PermissionKey { get; init; } = string.Empty;

    public AclEffect Effect { get; init; } = AclEffect.Allow;

    public int Precedence { get; init; }
}

/// <summary>
/// A group of the tenant.
/// </summary>
public sealed record GroupDto
{
    public string GroupId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? ParentGroupId { get; init; }
}
