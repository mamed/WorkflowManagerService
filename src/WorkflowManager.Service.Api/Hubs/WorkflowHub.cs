using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Events;

namespace WorkflowManager.Service.Api.Hubs;

/// <summary>
/// The real-time channel of the platform. A client subscribes to the events of its own
/// tenant and of its own user; it cannot subscribe to anything else, because the groups it
/// joins are derived from the token, not from the arguments of the call.
/// </summary>
[Authorize]
public sealed class WorkflowHub(IActorContext actorContext) : Hub
{
    /// <summary>The prefix of the group that carries the events of one tenant.</summary>
    public const string TenantGroupPrefix = "tenant:";

    /// <summary>The prefix of the group that carries the events of one user.</summary>
    public const string UserGroupPrefix = "user:";

    /// <summary>
    /// The name of the client method that receives the events.
    /// </summary>
    public const string ReceiveMethod = WorkflowHubContract.ReceiveMethod;

    /// <summary>
    /// Joins the groups of the caller: the events of its tenant and the events of its own
    /// user.
    /// </summary>
    public async Task SubscribeAsync()
    {
        var tenantId = actorContext.TenantId;
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TenantGroupPrefix + tenantId);
        }

        var userId = actorContext.UserId;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroupPrefix + userId);
        }
    }

    /// <summary>
    /// Leaves the groups of the caller.
    /// </summary>
    public async Task UnsubscribeAsync()
    {
        var tenantId = actorContext.TenantId;
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, TenantGroupPrefix + tenantId);
        }

        var userId = actorContext.UserId;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, UserGroupPrefix + userId);
        }
    }
}
