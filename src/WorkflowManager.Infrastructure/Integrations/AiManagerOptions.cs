namespace WorkflowManager.Infrastructure.Integrations;

/// <summary>
/// How the platform talks to the AI Manager.
/// </summary>
/// <remarks>
/// The AI Manager is another service: the platform asks it for an evaluation over HTTP.
/// The address, the time it may take and the key it is called with come from the
/// configuration of the deployment - a secret never belongs in the code.
/// </remarks>
public sealed class AiManagerOptions
{
    /// <summary>The address of the AI Manager.</summary>
    public string BaseAddress { get; set; } = "http://localhost:5100";

    /// <summary>How long the platform waits for an answer, in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// The key the AI Manager is called with, when it wants one. It is sent in the header
    /// <c>X-Api-Key</c>.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// The token the AI Manager is called with, when it wants one. It is sent in the
    /// header <c>Authorization</c>.
    /// </summary>
    public string? BearerToken { get; set; }
}
