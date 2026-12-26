namespace WorkflowManager.Core.Security;

/// <summary>
/// The scopes that open the doors of the administration.
/// </summary>
/// <remarks>
/// A scope opens a door and it is not a role: it is not grantable, and a user may not
/// hold one as a role. The scopes live in a class of their own, so a reader of the
/// vocabulary of the roles cannot mistake one for a role.
/// </remarks>
public static class AdminScope
{
    /// <summary>The scope that opens the administration of a tenant (D13).</summary>
    public const string Administration = "workflow.admin";

    /// <summary>The scope that opens the privilege of the deployment (D13).</summary>
    public const string Deployment = "workflow.platform.admin";

    /// <summary>The scopes the platform answers to.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Administration,
        Deployment,
    ];
}
