namespace WorkflowManager.Infrastructure.Persistence.Entities;

public sealed class AclEntity
{
    public Guid Id { get; set; }

    public string ResourceType { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The scope kind: Tenant, WorkflowDefinition, WorkflowInstance, Step, ApprovalTask or Domain.</summary>
    public string Scope { get; set; } = string.Empty;

    /// <summary>The inheritance mode: Explicit or Hierarchical.</summary>
    public string Inheritance { get; set; } = string.Empty;

    public Guid? ParentAclId { get; set; }

    public List<AceEntity> Entries { get; set; } = [];
}

public sealed class AceEntity
{
    public Guid Id { get; set; }

    public Guid AclId { get; set; }

    /// <summary>The subject kind: User, Group or SystemRole.</summary>
    public string SubjectType { get; set; } = string.Empty;

    public string SubjectId { get; set; } = string.Empty;

    public string PermissionKey { get; set; } = string.Empty;

    /// <summary>The effect: Allow or Deny.</summary>
    public string Effect { get; set; } = string.Empty;

    public int Precedence { get; set; }
}
