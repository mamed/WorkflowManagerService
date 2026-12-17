namespace WorkflowManager.Core.Security;

/// <summary>
/// The kind of subject an access control entry applies to.
/// </summary>
public enum SubjectType
{
    User = 0,
    Group = 1,
    SystemRole = 2,
}
