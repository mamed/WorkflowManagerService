using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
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
/// <para>
/// The scope of a connection lives as long as the connection, so the evaluation is
/// resolved from a scope opened for the invocation: the state that the evaluation
/// remembers — the verdict of the state of the caller — serves the invocation and is
/// gone with it, and the next invocation reads the row again.
/// </para>
/// </remarks>
[Authorize]
public sealed class WorkflowHub(ILogger<WorkflowHub> logger, IServiceScopeFactory scopeFactory) : Hub
{
    /// <summary>The prefix of the group that carries the events of one tenant.</summary>
    public const string TenantGroupPrefix = "tenant:";

    /// <summary>
    /// The group that carries the events of one user of one tenant.
    /// </summary>
    /// <remarks>
    /// The group carries the tenant as well, so two tenants that happen to call their
    /// user the same way do not hear each other's gates: the gate of the tenant B waits
    /// for the "user-1" of the tenant B and for nobody else.
    /// </remarks>
    public static string UserGroup(string tenantId, string userId) =>
        $"{TenantGroupPrefix}{tenantId}:user:{userId}";

    /// <summary>
    /// The name of the client method that receives the events.
    /// </summary>
    public const string ReceiveMethod = WorkflowHubContract.ReceiveMethod;

    /// <summary>
    /// Joins the groups of the caller: the events of its tenant and the events of its own
    /// user.
    /// </summary>
    public async Task SubscribeAsync() =>
        await ChangeGroupsAsync(
            (group, connectionId) => Groups.AddToGroupAsync(connectionId, group),
            authorize: true);

    /// <summary>
    /// Leaves the groups of the caller.
    /// </summary>
    /// <remarks>
    /// Leaving asks no permission: a caller whose permission was taken away must still
    /// be able to leave the groups it was in.
    /// </remarks>
    public async Task UnsubscribeAsync() =>
        await ChangeGroupsAsync(
            (group, connectionId) => Groups.RemoveFromGroupAsync(connectionId, group),
            authorize: false);

    /// <summary>
    /// Joins or leaves the groups of the caller, whichever the caller asked for.
    /// </summary>
    /// <param name="authorize">
    /// Whether the caller has to be allowed to hear the events before it joins a group.
    /// </param>
    private async Task ChangeGroupsAsync(Func<string, string, Task> change, bool authorize)
    {
        var tenantId = ActorClaims.TenantOf(Context.User);
        var userId = ActorClaims.UserOf(Context.User);

        if (string.IsNullOrWhiteSpace(tenantId) && string.IsNullOrWhiteSpace(userId))
        {
            // The token carries neither a tenant nor a user: the client would believe it
            // is listening and hear nothing at all.
            logger.LogWarning(
                "The caller of {ConnectionId} carries neither a tenant nor a user, so it joined no group.",
                Context.ConnectionId);

            return;
        }

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            // A caller without a tenant belongs to no group: the groups are named after
            // the tenant, so there is no group it could be a member of.
            logger.LogWarning(
                "The caller of {ConnectionId} carries no tenant, so it joined no group.",
                Context.ConnectionId);

            return;
        }

        if (!authorize)
        {
            await change(TenantGroupPrefix + tenantId, Context.ConnectionId);

            if (!string.IsNullOrWhiteSpace(userId))
            {
                await change(UserGroup(tenantId, userId), Context.ConnectionId);
            }

            return;
        }

        // The scope of a connection lives as long as the connection, so the evaluation
        // is resolved from a scope opened for this invocation: a verdict that the reader
        // of the caller state remembers serves the invocation and is gone with it.
        var hasUser = !string.IsNullOrWhiteSpace(userId);
        bool mayRead;
        var mayJoin = false;

        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var evaluator = scope.ServiceProvider.GetRequiredService<IAclEvaluator>();
            mayRead = await MayReadTheTenantAsync(evaluator, userId, tenantId);

            if (hasUser)
            {
                mayJoin = await MayJoinTheUserGroupAsync(evaluator, userId!, tenantId, mayRead);
            }
        }

        if (mayRead)
        {
            await change(TenantGroupPrefix + tenantId, Context.ConnectionId);
        }

        if (mayJoin)
        {
            await change(UserGroup(tenantId, userId!), Context.ConnectionId);
        }
    }

    /// <summary>
    /// Whether the caller may hear the events that are addressed to it: the gates that
    /// wait for it.
    /// </summary>
    /// <remarks>
    /// The gate of a workflow waits for one person, so the person needs the permission to
    /// decide it - and the permission to read the workflows of the tenant is enough for
    /// it as well. A caller with neither hears nothing.
    /// </remarks>
    private async Task<bool> MayJoinTheUserGroupAsync(
        IAclEvaluator evaluator,
        string userId,
        string tenantId,
        bool mayRead)
    {
        if (mayRead)
        {
            return true;
        }

        var decision = await evaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = userId,
                TenantId = tenantId,
                PermissionKey = PermissionKey.WorkflowApprovalDecide,
                Scope = ResourceScope.Tenant,
                ResourceType = "ApprovalTask",
                ResourceId = "gates",
            },
            Context.ConnectionAborted);

        if (!decision.IsAllowed)
        {
            logger.LogWarning(
                "The caller of {ConnectionId} may neither read the workflows of {TenantId} nor decide its gates, so it joined no user group.",
                Context.ConnectionId,
                tenantId);
        }

        return decision.IsAllowed;
    }

    /// <summary>
    /// Whether the caller may read the workflows of the tenant. The events of the tenant
    /// are the workflows of the tenant, so a caller without the permission to read them
    /// does not hear them.
    /// </summary>
    private async Task<bool> MayReadTheTenantAsync(
        IAclEvaluator evaluator,
        string? userId,
        string tenantId)
    {
        var decision = await evaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = userId ?? string.Empty,
                TenantId = tenantId,
                PermissionKey = PermissionKey.WorkflowInstanceRead,
                Scope = ResourceScope.Tenant,
                ResourceType = "WorkflowInstance",
                ResourceId = "instances",
            },
            Context.ConnectionAborted);

        if (!decision.IsAllowed)
        {
            logger.LogWarning(
                "The caller of {ConnectionId} may not read the workflows of {TenantId}, so it joined no tenant group.",
                Context.ConnectionId,
                tenantId);
        }

        return decision.IsAllowed;
    }
}
