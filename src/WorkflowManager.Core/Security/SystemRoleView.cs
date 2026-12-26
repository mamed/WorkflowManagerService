namespace WorkflowManager.Core.Security;

/// <summary>
/// One role of the platform: its name, the names that resolve to it, and the permissions
/// it holds.
/// </summary>
/// <param name="Name">The name of the role.</param>
/// <param name="Aliases">
/// The names the identity provider may write instead of the name of the role (D13). They
/// resolve to the role, and they are not roles of their own: the catalogue holds two
/// roles, and not two names for each of them.
/// </param>
/// <param name="Permissions">The permissions the role holds.</param>
public sealed record SystemRoleView(
    string Name,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> Permissions)
{
    /// <summary>
    /// The names that resolve to the role: its own name and the aliases of it.
    /// </summary>
    public IReadOnlyList<string> Names => [Name, .. Aliases];
}
