using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Hubs;

/// <summary>
/// The real-time channel of the platform. A client subscribes to the events of its own
/// tenant and of its own user; it cannot subscribe to anything else, because the groups it
/// joins are derived from the token, not from the arguments of the call.
/// </summary>
/// <remarks>
/// The hub reads the claims of its **connection**, not the actor of the request: a hub
/// invocation runs in the scope of the connection, and the actor of the request is filled
/// in the scope of the request. The two are not the same, so a hub that read the actor
/// would join no group at all, and the client would hear nothing.
/// </remarks>
[Authorize]
public sealed class WorkflowHub : Hub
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
        var tenantId = ActorClaims.TenantOf(Context.User);

        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TenantGroupPrefix + tenantId);
        }

        var userId = ActorClaims.UserOf(Context.User);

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
        var tenantId = ActorClaims.TenantOf(Context.User);

        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, TenantGroupPrefix + tenantId);
        }

        var userId = ActorClaims.UserOf(Context.User);

        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, UserGroupPrefix + userId);
        }
    }
}
