namespace WorkflowManager.Client.Contracts.Events;

/// <summary>
/// The real-time channel of the platform: its path and the names of its methods. The names
/// are part of the contract, so the service and the clients cannot drift apart.
/// </summary>
public static class WorkflowHubContract
{
    /// <summary>The path of the hub.</summary>
    public const string Path = "/hubs/workflow";

    /// <summary>The client method that receives the events.</summary>
    public const string ReceiveMethod = "ReceiveWorkflowEvent";

    /// <summary>The client method that joins the groups of the caller.</summary>
    public const string SubscribeMethod = "SubscribeAsync";
}
