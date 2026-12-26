namespace WorkflowManager.Core.Security;

/// <summary>
/// One role of the platform, with the permissions it holds and with the names that
/// resolve to it.
/// </summary>
/// <param name="Name">The name of the role.</param>
/// <param name="Permissions">The permissions the role holds.</param>
/// <param name="System">Whether the role is one of the platform's own.</param>
public sealed record SystemRoleView(
    string Name,
    IReadOnlyList<string> Permissions,
    bool System);
